using System.Text.RegularExpressions;
using Dalamud.Game;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;

namespace CodexOlympia;

/// <summary>Un succès qui compte des synthèses, des récoltes ou des pêches entre
/// deux niveaux. <c>Cle</c> : le métier. <c>Region</c> : la région qu'il impose,
/// telle que la table la nomme en français, vide quand il n'en impose
/// pas.</summary>
public sealed record Compteur(uint Id, string Nom, uint Icone, string Cle, int But, int De, int A, string Region)
{
    public bool Artisan => CodexOlympia.Tables.CarnetDArtisanat(Cle);

    /// <summary>Vrai quand cet endroit le fait avancer.</summary>
    public bool Compte(Endroit e, string region) =>
        e.Niveau >= De && e.Niveau <= A && (Region.Length == 0 || region.Contains(Region)) && Cle == CleDe(e);

    /// <summary>Le métier d'un endroit, vide quand ce n'est pas une récolte. Le
    /// harpon ne compte pas pour la ligne.</summary>
    internal static string CleDe(Endroit e) => e.Genre switch
    {
        Genre.Peche when !e.Autrement => "fish",
        Genre.Recolte => e.Marque == Ui.Images.Mineur ? "mining" : "botany",
        _ => string.Empty,
    };
}

/// <summary>Où en est un succès, et quand le jeu l'a dit.</summary>
public readonly record struct Avancement(uint Fait, uint But, double A)
{
    public bool Plein => But > 0 && Fait >= But;
}

/// <summary>
/// Les succès à compteur des métiers (PLG-R99), et où en est chacun.
///
/// Le jeu ne tient l'avancement que d'un succès à la fois, et le demande à son
/// serveur : c'est ce qu'il fait quand on ouvre le détail d'un succès. Le plugin
/// pose la même question, une à la fois, et seulement pour ceux qu'on regarde.
/// </summary>
public sealed partial class Compteurs(IDataManager donnees, IPluginLog journal)
{
    /// <summary>Entre deux questions au serveur, en secondes.</summary>
    private const double Pas = 1;

    /// <summary>Une question restée sans réponse ne bloque pas les
    /// suivantes.</summary>
    private const double Patience = 10;

    private volatile IReadOnlyList<Compteur>? tous;
    private Dictionary<uint, string> regions = [];
    private bool lance;

    public bool Pret => tous is not null;

    public IReadOnlyList<Compteur> Tous => tous ?? [];

    public void Assurer()
    {
        if (lance) return;
        lance = true;
        _ = Task.Run(() =>
        {
            try
            {
                Batir();
            }
            catch (Exception e)
            {
                journal.Warning("succès à compteur illisibles : {0}", e.Message);
                tous = [];
            }
        });
    }

    /// <summary>La région d'une zone, nommée en français.</summary>
    public string RegionDe(uint territoire) => regions.GetValueOrDefault(territoire, string.Empty);

    // Le compte et les niveaux ne sont écrits nulle part ailleurs que dans la
    // phrase du succès. Elle se lit en français quelle que soit la langue du
    // client, parce que c'est cette phrase-là qu'on sait lire.
    [GeneratedRegex(@"niveaux?\s(\d+)\sà\s(\d+)")]
    private static partial Regex Niveaux();

    private static readonly Dictionary<string, string> Metiers = new()
    {
        ["Menuisier"] = "carpenter", ["Forgeron"] = "blacksmith", ["Armurier"] = "armorer", ["Orfèvre"] = "goldsmith",
        ["Tanneur"] = "leatherworker", ["Couturier"] = "weaver", ["Alchimiste"] = "alchemist", ["Cuisinier"] = "culinarian",
        ["Mineur"] = "mining", ["Botaniste"] = "botany", ["Pêcheur"] = "fish",
    };

    private static readonly string[] Regions = ["Noscea", "Sombrelinceul", "Thanalan"];

    private void Batir()
    {
        const byte Compte = 1;
        var parZone = new Dictionary<uint, string>();
        foreach (var t in donnees.GetExcelSheet<TerritoryType>(ClientLanguage.French))
            if (t.PlaceNameRegion.ValueNullable?.Name.ExtractText() is { Length: > 0 } nom)
                parZone[t.RowId] = nom;
        regions = parZone;

        var noms = donnees.GetExcelSheet<Lumina.Excel.Sheets.Achievement>();
        var sortie = new List<Compteur>();
        foreach (var s in donnees.GetExcelSheet<Lumina.Excel.Sheets.Achievement>(ClientLanguage.French))
        {
            if (s.Type != Compte || s.Data.Count == 0 || s.Data[0].RowId < 2) continue;
            if (s.AchievementCategory.ValueNullable is not { HideCategory: false } rayon
                || !Metiers.TryGetValue(rayon.Name.ExtractText(), out var cle)) continue;
            var phrase = s.Description.ExtractText();
            var q = Niveaux().Match(phrase);
            if (!q.Success) continue;
            sortie.Add(new Compteur(
                s.RowId, noms.GetRowOrDefault(s.RowId)?.Name.ExtractText() ?? s.Name.ExtractText(), s.Icon, cle,
                (int)s.Data[0].RowId, int.Parse(q.Groups[1].Value), int.Parse(q.Groups[2].Value),
                Regions.FirstOrDefault(phrase.Contains) ?? string.Empty));
        }
        tous = [.. sortie.OrderBy(c => c.De).ThenBy(c => Array.IndexOf(Regions, c.Region)).ThenBy(c => c.Id)];
    }

    // ------------------------------------------------------ où ils en sont

    private readonly Dictionary<uint, Avancement> connus = new();
    private readonly Dictionary<uint, (double Demande, double Age, long Rang)> voulus = new();
    private long rang;
    private uint enCours;
    private double posee = double.MinValue;

    /// <summary>Ce que le jeu en a dit pour la dernière fois, ou rien.</summary>
    public Avancement? De(uint succes) => connus.TryGetValue(succes, out var a) ? a : null;

    /// <summary>Dit qu'on regarde ce succès : son avancement se demandera s'il a
    /// plus de <paramref name="age"/> secondes.</summary>
    public void Regarder(uint succes, double maintenant, double age)
    {
        voulus[succes] = (maintenant, age, rang++);
    }

    public void Oublier()
    {
        connus.Clear();
        voulus.Clear();
        enCours = 0;
    }

    /// <summary>D'où viennent les réponses. Remplaçable pour rejouer la page hors
    /// du jeu.</summary>
    internal Func<uint, bool> Demander { get; set; } = DemanderAuJeu;
    internal Func<(uint Succes, uint Fait, uint But)?> Reponse { get; set; } = ReponseDuJeu;

    /// <summary>Une question à la fois, et rien quand personne ne
    /// regarde.</summary>
    public void Suivre(double maintenant)
    {
        if (enCours != 0)
        {
            if (Reponse() is { } r && r.Succes == enCours)
            {
                connus[enCours] = new Avancement(r.Fait, r.But, maintenant);
                enCours = 0;
            }
            else if (maintenant - posee > Patience)
            {
                // Sans réponse : il repassera après les autres.
                connus.TryAdd(enCours, default);
                connus[enCours] = connus[enCours] with { A = maintenant };
                enCours = 0;
            }
            return;
        }
        if (voulus.Count == 0 || maintenant - posee < Pas) return;
        var vus = voulus.Where(v => maintenant - v.Value.Demande < 1).ToList();
        if (vus.Count < voulus.Count)
            foreach (var v in voulus.Keys.Except(vus.Select(v => v.Key)).ToList()) voulus.Remove(v);
        var suivant = vus.Where(v => !connus.TryGetValue(v.Key, out var a) || maintenant - a.A > v.Value.Age)
            // Jamais lu d'abord, et le succès choisi avant le reste de la liste,
            // qui se remplit de haut en bas.
            .OrderBy(v => connus.ContainsKey(v.Key)).ThenBy(v => v.Value.Age).ThenBy(v => v.Value.Rang).Select(v => v.Key).FirstOrDefault();
        if (suivant == 0) return;
        posee = maintenant;
        if (Demander(suivant)) enCours = suivant;
    }

    private static long occupeDepuis;

    private static unsafe bool DemanderAuJeu(uint succes)
    {
        try
        {
            var jeu = FFXIVClientStructs.FFXIV.Client.Game.UI.Achievement.Instance();
            var joueur = PlayerState.Instance();
            if (jeu is null || joueur is null || !joueur->IsLoaded) return false;
            // Le joueur en regarde un dans la fenêtre du jeu : sa question passe
            // devant. Une question sans réponse ne bloque pas les nôtres pour
            // autant.
            if (jeu->ProgressRequestState == FFXIVClientStructs.FFXIV.Client.Game.UI.Achievement.AchievementState.Requested)
            {
                var ici = Environment.TickCount64;
                if (occupeDepuis == 0) occupeDepuis = ici;
                if (ici - occupeDepuis < Patience * 1000) return false;
            }
            occupeDepuis = 0;
            jeu->RequestAchievementProgress(succes);
            return true;
        }
        catch (InvalidOperationException)
        {
            // L'adresse a bougé avec un patch du jeu.
            return false;
        }
    }

    private static unsafe (uint, uint, uint)? ReponseDuJeu()
    {
        var jeu = FFXIVClientStructs.FFXIV.Client.Game.UI.Achievement.Instance();
        if (jeu is null || jeu->ProgressRequestState != FFXIVClientStructs.FFXIV.Client.Game.UI.Achievement.AchievementState.Loaded) return null;
        return (jeu->ProgressAchievementId, jeu->ProgressCurrent, jeu->ProgressMax);
    }
}
