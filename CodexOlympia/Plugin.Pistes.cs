using Lumina.Excel.Sheets;

namespace CodexOlympia;

/// <summary>Un endroit où une entrée s'obtient, vu d'où se tient le joueur.
/// <c>Metres</c> : rien quand il est dans une autre zone. <c>Bascule</c> et
/// <c>Ciels</c> : comme pour une trouvaille.</summary>
public sealed record Piste(
    Endroit Endroit, uint Carte, string Zone, float? Metres, Moment Moment, double Bascule,
    IReadOnlyList<string> Ciels);

/// <summary>
/// Où aller pour une entrée de la galerie (PLG-R50) : là où le jeu la place, et
/// chez les marchands qui la donnent. Ce qui se fait maintenant d'abord, puis la
/// zone du joueur, puis le plus près.
/// </summary>
public sealed partial class Plugin
{
    private (string Cle, uint Numero, uint Objet) pistesPour;
    private IReadOnlyList<Piste> pistes = [];
    private double pistesA = double.MinValue;

    /// <summary>Les endroits où s'obtient une entrée, gardés entre deux regards.
    /// <paramref name="objet"/> est l'objet qui la déverrouille, zéro quand elle
    /// n'en a pas.</summary>
    public IReadOnlyList<Piste> Pistes(string cle, uint numero, uint objet)
    {
        var instant = chrono.Elapsed.TotalSeconds;
        var pour = (cle, numero, objet);
        if (pistesPour == pour && instant - pistesA < RegardAutour) return pistes;
        (pistesPour, pistesA) = (pour, instant);
        try
        {
            return pistes = Chercher(cle, numero, objet);
        }
        catch (Exception e)
        {
            journal.Warning("endroits de {0} {1} illisibles : {2}", cle, numero, e.Message);
            return pistes = [];
        }
    }

    /// <summary>Vrai quand acheter l'objet suffit. Un poisson, une récolte ou une
    /// recette ne se coche qu'en le faisant : chez le marchand, il n'y a rien à
    /// gagner.</summary>
    private static bool SAchete(string cle) =>
        cle != "fish" && !CodexOlympia.Tables.CarnetDeRecolte(cle) && !CodexOlympia.Tables.CarnetDArtisanat(cle);

    private List<Piste> Chercher(string cle, uint numero, uint objet)
    {
        Alentours.Assurer();
        Lieux.Assurer();
        var ici = ContentId == 0 ? 0 : Territoire;
        var sortie = new List<Piste>();
        foreach (var e in Alentours.Ou(new Prise(cle, numero)))
            if (Alentours.ZoneDe(e.Territoire, 0) is { } zone)
                sortie.Add(Situer(e, zone));
        if (SAchete(cle))
        {
            // Ce qui ne vient que d'une fête ou de la boutique en ligne ne se
            // trouve chez personne le reste de l'année : le marchand qui le
            // propose encore reprend de vieux matériaux de fête.
            var passe = Catalogue?.Detail(cle, numero)?.Sources is { Count: > 0 } s && s.All(x => x.Genre is "Event" or "Premium");
            // Un marchand par zone suffit : le plus près dans celle du joueur, le
            // premier ailleurs.
            foreach (var parZone in Lieux.Chez(objet).Where(m => m.DeFete || !passe).GroupBy(m => m.Endroit.Territoire))
            {
                var m = parZone.FirstOrDefault(x => Trajet.Vers(x.Endroit)) ?? parZone.MinBy(x => DistanceDe(x.Endroit) ?? 0f)!;
                sortie.Add(new Piste(m.Endroit, m.Carte, Alentours.ZoneDe(m.Endroit.Territoire, m.Carte)?.Nom ?? string.Empty,
                    DistanceDe(m.Endroit), Moment.Toujours, 0, []));
            }
        }
        // Un même lieu-dit a parfois plusieurs points : le premier dans l'ordre le
        // représente, ou celui où l'on va déjà.
        return [.. sortie
            .OrderBy(p => p.Moment == Moment.PlusTard)
            .ThenBy(p => p.Metres is null)
            .ThenBy(p => p.Metres is null && AEntreeReservee(p.Endroit.Territoire))
            .ThenBy(p => p.Metres ?? 0f)
            .ThenBy(p => p.Moment == Moment.PlusTard ? p.Bascule > 0 ? p.Bascule : double.MaxValue : 0)
            .GroupBy(p => (p.Endroit.Territoire, p.Endroit.Genre, p.Endroit.Nom.Length > 0 ? p.Endroit.Nom : p.Endroit.Id))
            .Select(g => g.FirstOrDefault(p => Trajet.Vers(p.Endroit)) ?? g.First())];

        Piste Situer(Endroit e, Zone zone)
        {
            var noms = e.Genre == Genre.Vue && Catalogue is { } cat && cat.Ciels.TryGetValue(numero, out var c) ? c : [];
            var (ciel, previsible) = e.Territoire == ici
                ? (CielDuJeu(), PrevisionJuste())
                : PrevisionJuste() ? (Alentours.Ciel(zone.Ciel, Maintenant), true) : (0u, false);
            var (moment, bascule) = Quand(e, noms, zone, Maintenant, ciel, previsible && ciel != 0);
            return new Piste(e, zone.Carte, zone.Nom, DistanceDe(e), moment, bascule, Alentours.Traduire(noms));
        }
    }

    /// <summary>Une zone où l'on n'entre pas en marchant : un quartier, une
    /// opération, une île à part. On la propose après les autres.</summary>
    private bool AEntreeReservee(uint territoire)
    {
        const uint Ville = 0, MondeOuvert = 1, GoldSaucer = 23;
        return donnees.GetExcelSheet<TerritoryType>().GetRowOrDefault(territoire)?.TerritoryIntendedUse.RowId
            is not (Ville or MondeOuvert or GoldSaucer);
    }

    /// <summary>Vrai quand on peut se faire mener à un endroit (PLG-R94) : il
    /// faut l'autre plugin, et une zone où l'on va à pied. Dans une opération ou
    /// un quartier, seulement une fois dedans.</summary>
    public bool PeutMener(Endroit e) =>
        Trajet.Present && (Trajet.Vers(e) || e.Territoire == Territoire || !AEntreeReservee(e.Territoire));

    /// <summary>Ce que le joueur possède parmi quelques entrées : la question ne
    /// se pose que pour elles. Une collection que le jeu refuse de lire n'empêche
    /// pas les autres de répondre.</summary>
    public HashSet<uint> Miens(string cle, List<Entree> parmi)
    {
        if (vues.TryGetValue(cle, out var vue)) return vue.Mien;
        if (galerie.GetValueOrDefault(cle) is { } deja) return deja;
        try
        {
            return Photo.Possedes(cle, parmi, Catalogue, donnees, deblocages) ?? Vue(cle).Mien;
        }
        catch (Exception e)
        {
            journal.Debug("possession de {0} illisible : {1}", cle, e.Message);
            return [];
        }
    }
}
