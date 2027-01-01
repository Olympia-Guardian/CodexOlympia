using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;

namespace CodexOlympia;

/// <summary>Une matière d'une recette. <c>Prix</c> : ce qu'en demande un
/// marchand, quand il y en a un. <c>Recolte</c> : la ligne du carnet de récolte,
/// zéro quand elle ne se récolte pas.</summary>
public sealed record Matiere(uint Id, string Nom, uint Icone, uint Prix, bool Cristal, uint Recolte);

/// <summary>Une recette du carnet. <c>Libre</c> : elle se refait sans livre, sans
/// spécialisation et sans règles d'expert. <c>Rapide</c> : elle accepte la
/// synthèse rapide.</summary>
public sealed record Recette(
    uint Id, string Cle, uint Objet, string Nom, uint Icone, int Niveau, int Rendu, bool Libre, bool Rapide,
    IReadOnlyList<(uint Objet, int Nombre)> Matieres);

/// <summary>D'où vient une matière.</summary>
public enum Provenance
{
    Marchand,
    Comptoir,
    Recolte,
    Cristal,

    /// <summary>Fabriquée en chemin, avec des matières du marchand.</summary>
    Fabrique,
}

/// <summary>Un article d'une liste de courses, et combien il en faut en
/// tout.</summary>
public sealed record Article(Matiere Matiere, int Nombre);

/// <summary>Ce qui se prend au même endroit : chez un marchand, ou d'une même
/// façon.</summary>
public sealed record Rayon(Provenance Source, Lieux.Marchand? Chez, IReadOnlyList<Article> Articles);

/// <summary>Une liste de courses, et le nombre de recettes qu'elle sert.</summary>
public sealed record Courses(int Recettes, IReadOnlyList<Rayon> Rayons)
{
    public int Articles(Provenance s) => Rayons.Where(r => r.Source == s).Sum(r => r.Articles.Count);
}

/// <summary>Une matière d'une recette conseillée, pour une synthèse.</summary>
public sealed record Ingredient(Matiere Matiere, int Nombre, Provenance Source);

/// <summary>La recette à refaire : ce qu'une synthèse coûte chez les marchands,
/// ce qu'il faut récolter, et ce qui ne se trouve qu'au comptoir.</summary>
public sealed record Conseil(
    Recette Recette, Provenance Voie, double Gils, int ARecolter, int AuComptoir, int Marchands, string Chez,
    IReadOnlyList<Ingredient> Ingredients);

/// <summary>
/// Les recettes du jeu, et ce qu'elles demandent : la liste de courses
/// (PLG-R98) et la recette la moins chère à refaire (PLG-R99).
///
/// Tout vient des tables du client. L'index se bâtit une fois, hors du fil du
/// jeu. Le comptoir de vente n'a pas de prix dans le client : il se dit, il ne se
/// chiffre pas.
/// </summary>
public sealed class Atelier(IDataManager donnees, Lieux lieux, IPluginLog journal)
{
    /// <summary>Les huit métiers, dans l'ordre du jeu.</summary>
    public static readonly IReadOnlyList<string> Metiers =
        ["carpenter", "blacksmith", "armorer", "goldsmith", "leatherworker", "weaver", "alchemist", "culinarian"];

    /// <summary>Au-delà, ce n'est plus un objet qu'on range dans ses
    /// sacs.</summary>
    private const uint PremierHorsSac = 1_000_000;

    private volatile Index? index;
    private bool lance;

    private sealed record Index(
        Dictionary<uint, Recette> Recettes, Dictionary<uint, Recette> ParObjet,
        Dictionary<(string Cle, uint Objet), Recette> ParMetier, Dictionary<uint, Matiere> Matieres,
        Dictionary<uint, int> Profondeurs);

    public bool Pret => index is not null && lieux.Pret;

    /// <summary>Vrai quand une quête est faite. Remplaçable pour rejouer une
    /// liste hors du jeu.</summary>
    internal Func<uint, bool> QueteFaite { get; set; } = Faite;

    private static bool Faite(uint quete)
    {
        try
        {
            return FFXIVClientStructs.FFXIV.Client.Game.QuestManager.IsQuestComplete(quete);
        }
        catch (InvalidOperationException)
        {
            // L'adresse a bougé avec un patch du jeu.
            return true;
        }
    }

    /// <summary>Lit les recettes si ce n'est pas encore fait. <paramref
    /// name="carnet"/> : le numéro de celles que le carnet connaît, par
    /// métier.</summary>
    public void Assurer(Func<IReadOnlyDictionary<string, HashSet<uint>>> carnet)
    {
        lieux.Assurer();
        if (lance) return;
        lance = true;
        var connues = carnet();
        _ = Task.Run(() =>
        {
            try
            {
                index = Batir(connues);
            }
            catch (Exception e)
            {
                journal.Warning("recettes illisibles : {0}", e.Message);
                index = new Index([], [], [], [], []);
            }
        });
    }

    private Index Batir(IReadOnlyDictionary<string, HashSet<uint>> carnet)
    {
        const uint Cristaux = 59;
        var recolte = new Dictionary<uint, uint>();
        foreach (var r in donnees.GetExcelSheet<GatheringItem>())
            if (r.Item.RowId is > 0 and < PremierHorsSac) recolte.TryAdd(r.Item.RowId, r.RowId);

        var recettes = new Dictionary<uint, Recette>();
        var parObjet = new Dictionary<uint, Recette>();
        var parMetier = new Dictionary<(string, uint), Recette>();
        foreach (var r in donnees.GetExcelSheet<Recipe>())
        {
            if (r.ItemResult.RowId == 0 || r.CraftType.RowId >= Metiers.Count) continue;
            var cle = Metiers[(int)r.CraftType.RowId];
            // Les recettes d'une quête ou d'un événement ne sont pas au carnet.
            if (!carnet.TryGetValue(cle, out var connues) || !connues.Contains(r.RowId)) continue;
            var matieres = new List<(uint, int)>();
            for (var i = 0; i < r.Ingredient.Count; i++)
                if (r.Ingredient[i].RowId is > 0 and < PremierHorsSac && r.AmountIngredient[i] > 0)
                    matieres.Add((r.Ingredient[i].RowId, r.AmountIngredient[i]));
            var objet = r.ItemResult.Value;
            var niveau = r.RecipeLevelTable.ValueNullable?.ClassJobLevel ?? 0;
            var recette = new Recette(
                r.RowId, cle, objet.RowId, objet.Name.ExtractText(), objet.Icon, niveau, Math.Max((byte)1, r.AmountResult),
                r.SecretRecipeBook.RowId == 0 && !r.IsExpert && !r.IsSpecializationRequired && niveau > 0,
                r.CanQuickSynth, matieres);
            recettes[r.RowId] = recette;
            parObjet.TryAdd(objet.RowId, recette);
            if (recette.Libre) parMetier.TryAdd((cle, objet.RowId), recette);
        }

        var objets = donnees.GetExcelSheet<Item>();
        var toutes = new Dictionary<uint, Matiere>();
        foreach (var id in recettes.Values.SelectMany(r => r.Matieres).Select(m => m.Objet).Distinct())
            if (objets.GetRowOrDefault(id) is { } o)
                toutes[id] = new Matiere(id, o.Name.ExtractText(), o.Icon, o.PriceMid, o.ItemUICategory.RowId == Cristaux,
                    recolte.GetValueOrDefault(id));

        var profondeurs = new Dictionary<uint, int>();
        foreach (var id in toutes.Keys) Profondeur(id, parObjet, profondeurs);
        return new Index(recettes, parObjet, parMetier, toutes, profondeurs);
    }

    /// <summary>Combien d'étapes séparent un objet de ses matières brutes. Une
    /// recette qui se mordrait la queue compte pour une matière brute.</summary>
    private static int Profondeur(uint objet, Dictionary<uint, Recette> parObjet, Dictionary<uint, int> connues)
    {
        if (connues.TryGetValue(objet, out var deja)) return deja;
        connues[objet] = 0;
        if (!parObjet.TryGetValue(objet, out var recette)) return 0;
        var p = 0;
        foreach (var (m, _) in recette.Matieres) p = Math.Max(p, Profondeur(m, parObjet, connues));
        return connues[objet] = p + 1;
    }

    public Recette? RecetteDe(uint numero) => index?.Recettes.GetValueOrDefault(numero);

    // ---------------------------------------------------------- les courses

    /// <summary>
    /// Tout ce qu'il faut pour faire des recettes, chacune autant de fois que
    /// dit.
    ///
    /// <paramref name="fabriquer"/> dit quels composants se font aussi : la liste
    /// descend alors jusqu'à leurs matières. Les besoins s'additionnent avant
    /// de descendre : une fonte qui rend trois lingots sert trois recettes. Ce
    /// que les sacs contiennent déjà d'un composant ne se refait pas.
    /// </summary>
    public Courses Faire(IReadOnlyDictionary<uint, int> demandes, Func<uint, bool> fabriquer, IReadOnlyDictionary<uint, int> sacs)
    {
        if (index is not { } i) return new Courses(0, []);
        var besoins = new Dictionary<uint, int>();
        var recettes = 0;
        foreach (var (n, combien) in demandes)
        {
            if (!i.Recettes.TryGetValue(n, out var r)) continue;
            recettes++;
            foreach (var (m, nb) in r.Matieres) besoins[m] = besoins.GetValueOrDefault(m) + nb * combien;
        }
        for (var p = besoins.Keys.Select(k => i.Profondeurs.GetValueOrDefault(k)).DefaultIfEmpty().Max(); p > 0; p--)
            foreach (var (objet, nb) in besoins.Where(b => i.Profondeurs.GetValueOrDefault(b.Key) == p && fabriquer(b.Key)).ToList())
            {
                besoins.Remove(objet);
                var recette = i.ParObjet[objet];
                var manque = nb - sacs.GetValueOrDefault(objet);
                if (manque <= 0) continue;
                var fois = (manque + recette.Rendu - 1) / recette.Rendu;
                foreach (var (m, chaque) in recette.Matieres) besoins[m] = besoins.GetValueOrDefault(m) + chaque * fois;
            }
        return new Courses(recettes, Ranger(i, besoins));
    }

    private List<Rayon> Ranger(Index i, Dictionary<uint, int> besoins)
    {
        var articles = besoins.Where(b => i.Matieres.ContainsKey(b.Key))
            .Select(b => new Article(i.Matieres[b.Key], b.Value)).ToList();
        var rayons = Tournants(articles);
        var chez = rayons.SelectMany(r => r.Articles).Select(a => a.Matiere.Id).ToHashSet();
        foreach (var g in articles.Where(a => !chez.Contains(a.Matiere.Id))
                     .GroupBy(a => a.Matiere.Cristal ? Provenance.Cristal : a.Matiere.Recolte != 0 ? Provenance.Recolte : Provenance.Comptoir)
                     .OrderBy(g => g.Key))
            rayons.Add(new Rayon(g.Key, null, [.. g.OrderByDescending(a => a.Nombre).ThenBy(a => a.Matiere.Id)]));
        return rayons;
    }

    /// <summary>Le moins de marchands possible : celui qui vend le plus de ce qui
    /// reste, jusqu'à ce que tout soit trouvé. Une ville passe devant à égalité,
    /// et qui demande une quête pas encore faite ne vend rien.</summary>
    private List<Rayon> Tournants(List<Article> articles)
    {
        var etals = new Dictionary<uint, HashSet<uint>>();
        var faites = new Dictionary<uint, bool>();
        foreach (var a in articles)
        {
            if (a.Matiere.Cristal || a.Matiere.Prix == 0) continue;
            foreach (var (vendeur, quetes) in lieux.ContreGils(a.Matiere.Id))
            {
                if (!quetes.All(Ouverte)) continue;
                if (!etals.TryGetValue(vendeur, out var etal)) etals[vendeur] = etal = [];
                etal.Add(a.Matiere.Id);
            }
        }

        var parId = articles.ToDictionary(a => a.Matiere.Id);
        var sortie = new List<Rayon>();
        while (etals.Count > 0)
        {
            var (vendeur, etal) = etals.OrderByDescending(e => e.Value.Count)
                .ThenBy(e => EnVille(lieux.ZoneDe(e.Key)) ? 0 : 1).ThenBy(e => lieux.ZoneDe(e.Key)).ThenBy(e => e.Key).First();
            etals.Remove(vendeur);
            if (lieux.Situer(vendeur) is not { } marchand) continue;
            var pris = etal.ToList();
            sortie.Add(new Rayon(Provenance.Marchand, marchand,
                [.. pris.Select(id => parId[id]).OrderByDescending(a => (long)a.Matiere.Prix * a.Nombre).ThenBy(a => a.Matiere.Id)]));
            foreach (var (autre, reste) in etals.ToList())
            {
                reste.ExceptWith(pris);
                if (reste.Count == 0) etals.Remove(autre);
            }
        }
        return sortie;

        bool Ouverte(uint quete)
        {
            if (!faites.TryGetValue(quete, out var oui)) faites[quete] = oui = QueteFaite(quete);
            return oui;
        }
    }

    private bool EnVille(uint territoire) =>
        donnees.GetExcelSheet<TerritoryType>().GetRowOrDefault(territoire)?.TerritoryIntendedUse.RowId == 0;

    // ---------------------------------------------------------- le conseil

    /// <summary>
    /// Les recettes d'un métier les moins chères à refaire, entre deux niveaux :
    /// au plus deux, celle qui s'achète toute chez les marchands et celle qui
    /// coûte nettement moins en récoltant. À défaut, celle qui demande le moins
    /// au comptoir.
    /// </summary>
    public IReadOnlyList<Conseil> Conseiller(string cle, int de, int a, Func<uint, bool> manque)
    {
        // Récolter soi-même ne vaut la peine que si l'on économise vraiment.
        const double EconomieQuiCompte = 50, MemePrix = 50;
        if (index is not { } i || !Pret) return [];
        var toutes = i.Recettes.Values
            .Where(r => r.Cle == cle && r.Libre && r.Niveau >= de && r.Niveau <= a)
            .Select(r => Chiffrer(i, r, a)).ToList();
        var achat = toutes.Where(c => c.AuComptoir == 0 && c.ARecolter == 0)
            .OrderBy(c => !c.Recette.Rapide).ThenBy(c => c.Ingredients.Any(x => x.Source == Provenance.Fabrique))
            .ThenBy(c => c.Gils).ThenBy(c => c.Ingredients.Count).ThenBy(c => !manque(c.Recette.Id)).ThenBy(c => c.Recette.Id)
            .FirstOrDefault();
        var recolte = toutes.Where(c => c.AuComptoir == 0 && c.ARecolter > 0)
            .OrderBy(c => !c.Recette.Rapide).ThenBy(c => Math.Floor(c.Gils / MemePrix)).ThenBy(c => c.ARecolter)
            .ThenBy(c => c.Gils).ThenBy(c => c.Ingredients.Count).ThenBy(c => !manque(c.Recette.Id)).ThenBy(c => c.Recette.Id)
            .FirstOrDefault();
        if (achat is not null && recolte is not null && achat.Gils - recolte.Gils < EconomieQuiCompte) recolte = null;
        var sortie = new List<Conseil>();
        if (achat is not null) sortie.Add(Situer(achat, Provenance.Marchand));
        if (recolte is not null) sortie.Add(Situer(recolte, Provenance.Recolte));
        if (sortie.Count > 0) return sortie;
        return toutes.OrderBy(c => c.AuComptoir).ThenBy(c => c.ARecolter).ThenBy(c => c.Gils)
            .ThenBy(c => c.Ingredients.Count).ThenBy(c => c.Recette.Niveau).ThenBy(c => c.Recette.Id)
            .Take(1).Select(c => Situer(c, Provenance.Comptoir)).ToList();
    }

    private Conseil Chiffrer(Index i, Recette r, int niveau)
    {
        var ingredients = new List<Ingredient>();
        var gils = 0d;
        foreach (var (objet, nb) in r.Matieres)
        {
            if (!i.Matieres.TryGetValue(objet, out var m)) continue;
            var (source, prix) = Origine(i, r.Cle, m, niveau, 0);
            ingredients.Add(new Ingredient(m, nb, source));
            gils += prix * nb;
        }
        ingredients = [.. ingredients.OrderBy(x => x.Source == Provenance.Cristal).ThenByDescending(x => x.Nombre)];
        return new Conseil(r, Provenance.Marchand, gils,
            ingredients.Where(x => x.Source == Provenance.Recolte).Sum(x => x.Nombre),
            ingredients.Where(x => x.Source == Provenance.Comptoir).Sum(x => x.Nombre),
            0, string.Empty, ingredients);
    }

    /// <summary>Dit chez qui s'achète une recette retenue.</summary>
    private Conseil Situer(Conseil c, Provenance voie)
    {
        var rayons = Tournants([.. c.Ingredients.Where(x => x.Source == Provenance.Marchand)
            .Select(x => new Article(x.Matiere, x.Nombre))]);
        return c with { Voie = voie, Marchands = rayons.Count, Chez = rayons.Count > 0 ? rayons[0].Chez!.Endroit.Nom : string.Empty };
    }

    /// <summary>Vrai quand un métier fait lui-même ce composant avec des achats,
    /// à ce niveau.</summary>
    public bool SeFabrique(string cle, uint objet, int niveau) =>
        index is { } i && i.Matieres.TryGetValue(objet, out var m) && Origine(i, cle, m, niveau, 0).Source == Provenance.Fabrique;

    /// <summary>D'où vient une matière, et ce que la pièce coûte. Un composant que
    /// le même métier sait faire avec des achats se fait.</summary>
    private (Provenance Source, double Prix) Origine(Index i, string cle, Matiere m, int niveau, int profondeur)
    {
        const int ProfondeurMax = 3;
        if (m.Cristal) return (Provenance.Cristal, 0);
        if (m.Prix > 0 && lieux.ContreGils(m.Id).Any(v => v.Value.All(QueteFaite))) return (Provenance.Marchand, m.Prix);
        if (profondeur < ProfondeurMax && i.ParMetier.TryGetValue((cle, m.Id), out var s) && s.Niveau <= niveau)
        {
            var somme = 0d;
            var tout = true;
            foreach (var (objet, nb) in s.Matieres)
            {
                if (!i.Matieres.TryGetValue(objet, out var n)) continue;
                var (source, prix) = Origine(i, cle, n, niveau, profondeur + 1);
                if (source is Provenance.Comptoir or Provenance.Recolte) tout = false;
                somme += prix * nb;
            }
            if (tout) return (Provenance.Fabrique, somme / s.Rendu);
        }
        return m.Recolte != 0 ? (Provenance.Recolte, 0) : (Provenance.Comptoir, 0);
    }
}
