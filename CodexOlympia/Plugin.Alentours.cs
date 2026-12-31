using System.Numerics;

namespace CodexOlympia;

/// <summary>Quand une chose se prend.</summary>
public enum Moment
{
    /// <summary>En ce moment, et plus pour longtemps.</summary>
    Bref,
    /// <summary>À toute heure.</summary>
    Toujours,
    /// <summary>Pas maintenant.</summary>
    PlusTard,
}

/// <summary>Une entrée qu'il reste à prendre, prête à se montrer.</summary>
public readonly record struct Chose(string Cle, uint Id, string Nom, uint Icone);

/// <summary>Un endroit où il reste quelque chose, vu d'où se tient le joueur.
/// <c>Bascule</c> : l'instant où il se ferme ou s'ouvre, zéro quand on ne sait
/// pas.</summary>
public sealed record Trouvaille(
    Endroit Endroit, IReadOnlyList<Chose> Reste, float Metres, Moment Moment, double Bascule,
    IReadOnlyList<string> Ciels);

/// <summary>Ce qu'il y a autour du joueur, à un instant.</summary>
public sealed record Environs(
    Zone Zone, Vector2 Moi, float Cap, IReadOnlyList<Trouvaille> Trouvailles, int[] Comptes,
    (string Nom, uint Icone)? Temps, int Endroits)
{
    public int Total => Comptes.Sum();
}

/// <summary>
/// Autour de moi (PLG-R83, PLG-R84) : ce qui manque au joueur dans la zone où il
/// se trouve, ce qui ne va pas durer d'abord, puis le plus près.
///
/// Rien ne s'écrit et rien ne part : la position, l'heure et le temps se lisent
/// dans le client, et la possession se demande comme pour la galerie.
/// </summary>
public sealed partial class Plugin
{
    /// <summary>Ce que le jeu sait placer dans le monde.</summary>
    public Alentours Alentours { get; }

    private Environs? environs;
    private double environsA = double.MinValue;

    /// <summary>Entre deux regards autour du joueur, en secondes : la liste suit
    /// ses pas sans se refaire à chaque image.</summary>
    private const double RegardAutour = 0.5;

    /// <summary>L'heure du serveur en secondes : l'horloge de l'ordinateur peut
    /// avancer, celle du jeu fait foi.</summary>
    public double Maintenant => Horloge();

    /// <summary>D'où viennent l'heure et le temps qu'il fait. Remplaçables pour
    /// rejouer une zone hors du jeu.</summary>
    internal Func<double> Horloge { get; set; } = HeureDuServeur;
    internal Func<uint> CielDuJeu { get; set; } = CielCourant;

    private static double HeureDuServeur()
    {
        var t = FFXIVClientStructs.FFXIV.Client.System.Framework.Framework.GetServerTime();
        return t > 0 ? t : DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    }

    private static unsafe uint CielCourant()
    {
        var ciel = FFXIVClientStructs.FFXIV.Client.Game.WeatherManager.Instance();
        return ciel is null ? 0u : ciel->GetCurrentWeather();
    }

    /// <summary>Ce qui entoure le joueur, ou rien : pas de personnage, une zone
    /// sans plan, ou le catalogue pas encore là. Se demande depuis le fil du
    /// jeu.</summary>
    public Environs? Environs()
    {
        var instant = chrono.Elapsed.TotalSeconds;
        if (instant - environsA < RegardAutour) return environs;
        environsA = instant;
        try
        {
            environs = RegarderAutour();
        }
        catch (Exception e)
        {
            environs = null;
            journal.Warning("alentours illisibles : {0}", e.Message);
        }
        return environs;
    }

    /// <summary>Refait le regard à la prochaine demande : une lecture vient de
    /// changer ce que le joueur possède.</summary>
    private void OublierEnvirons() => environsA = double.MinValue;

    private Environs? RegarderAutour()
    {
        Alentours.Assurer();
        if (ContentId == 0 || Catalogue is not { Pret: true } cat || !Alentours.Pret) return null;
        if (objets.LocalPlayer is not { } joueur) return null;
        if (Alentours.ZoneDe(etat.TerritoryType, etat.MapId) is not { } zone) return null;

        var endroits = Alentours.Dans(zone.Territoire);
        var manquent = Manquent(cat, endroits);
        var maintenant = Maintenant;
        var ciel = CielDuJeu();
        // Le ciel se prédit. Mais seulement si la prédiction de cet instant est
        // la bonne : sinon on dit ce qu'il faut attendre, pas quand.
        var previsible = ciel != 0 && Alentours.Ciel(zone.Ciel, maintenant) == ciel;

        var trouvailles = new List<Trouvaille>();
        var comptees = new HashSet<Prise>();
        var comptes = new int[Enum.GetValues<Genre>().Length];
        foreach (var e in endroits)
        {
            var reste = new List<Chose>();
            foreach (var p in e.Prises)
            {
                if (!manquent.TryGetValue(p, out var chose)) continue;
                reste.Add(chose);
                if (comptees.Add(p)) comptes[(int)e.Genre]++;
            }
            if (reste.Count == 0) continue;

            var noms = e.Genre == Genre.Vue && cat.Ciels.TryGetValue(e.Prises[0].Id, out var c) ? c : [];
            var (moment, bascule) = Quand(e, noms, zone, maintenant, ciel, previsible);
            var ecart = new Vector2(e.X - joueur.Position.X, e.Z - joueur.Position.Z);
            trouvailles.Add(new Trouvaille(e, reste, ecart.Length(), moment, bascule, Alentours.Traduire(noms)));
        }

        trouvailles.Sort((a, b) =>
        {
            if (a.Moment != b.Moment) return a.Moment.CompareTo(b.Moment);
            if (a.Moment == Moment.Toujours) return a.Metres.CompareTo(b.Metres);
            // Ce dont on ne sait pas l'heure passe après.
            var x = a.Bascule > 0 ? a.Bascule : double.MaxValue;
            var y = b.Bascule > 0 ? b.Bascule : double.MaxValue;
            return x != y ? x.CompareTo(y) : a.Metres.CompareTo(b.Metres);
        });
        return new Environs(zone, zone.Placer(joueur.Position.X, joueur.Position.Z), joueur.Rotation,
            trouvailles, comptes, Alentours.Temps(ciel), endroits.Count);
    }

    private (Moment, double) Quand(
        Endroit e, IReadOnlyList<string> noms, Zone zone, double maintenant, uint ciel, bool previsible)
    {
        if (e.Heures.Count == 0 && noms.Count == 0) return (Moment.Toujours, 0);
        if (noms.Count == 0)
        {
            var (ouvert, bascule) = Eorzea.Etat(e.Heures, null, maintenant);
            return (ouvert ? bascule > 0 ? Moment.Bref : Moment.Toujours : Moment.PlusTard, bascule);
        }
        var voulus = Alentours.CielsNommes(noms);
        if (!previsible)
        {
            var (alHeure, _) = Eorzea.Etat(e.Heures, null, maintenant);
            return (alHeure && voulus.Contains(ciel) ? Moment.Bref : Moment.PlusTard, 0);
        }
        var (oui, quand) = Eorzea.Etat(e.Heures, t => voulus.Contains(Alentours.Ciel(zone.Ciel, t)), maintenant);
        return (oui ? Moment.Bref : Moment.PlusTard, quand);
    }

    /// <summary>Ce que le joueur n'a pas, parmi ce qui se trouve ici : les
    /// entrées que l'application connaît, qui s'obtiennent encore, et que le jeu
    /// ne lui compte pas.</summary>
    private Dictionary<Prise, Chose> Manquent(Catalogue cat, IReadOnlyList<Endroit> endroits)
    {
        var parCle = new Dictionary<string, HashSet<uint>>();
        foreach (var e in endroits)
            foreach (var p in e.Prises)
            {
                if (!parCle.TryGetValue(p.Cle, out var l)) parCle[p.Cle] = l = [];
                l.Add(p.Id);
            }

        var sortie = new Dictionary<Prise, Chose>();
        foreach (var (cle, ids) in parCle)
        {
            if (!cat.Ids.TryGetValue(cle, out var connus)) continue;
            ids.IntersectWith(connus);
            // Les entrées de la zone seulement : la question au jeu se pose
            // deux fois par seconde.
            var ici = Tables.TryGetValue(cle, out var toutes) ? toutes.Where(x => ids.Contains(x.Id)).ToList() : [];
            var mien = Photo.Possedes(cle, ici, cat, donnees, deblocages) ?? Vue(cle).Mien;
            foreach (var x in ici)
            {
                if (mien.Contains(x.Id) || cat.Inobtenable(cle, x.Id)) continue;
                sortie[new Prise(cle, x.Id)] = new Chose(cle, x.Id, NomIci(cat, cle, x), x.Icone);
            }
        }
        return sortie;
    }

    /// <summary>Un vent éthéré porte son numéro au catalogue, et le nom de sa
    /// zone dans les tables : ici, la zone est déjà dite.</summary>
    private static string NomIci(Catalogue cat, string cle, Entree x) =>
        cle == "exploration" && x.Id >= Photo.IdCourants && cat.Noms.TryGetValue(cle, out var noms) && noms.ContainsKey(x.Id)
            ? cat.Nom(cle, x.Id)
            : x.Nom;
}
