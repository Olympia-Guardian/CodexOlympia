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

/// <summary>Une entrée qu'il reste à prendre, prête à se montrer.
/// <c>Condition</c> : ce qu'il faut pour qu'un poisson morde.</summary>
public readonly record struct Chose(string Cle, uint Id, string Nom, uint Icone, Condition Condition = Condition.Aucune)
{
    /// <summary>Elle se prend à toute heure, sans rien attendre.</summary>
    public bool Sure => Condition == Condition.Aucune;
}

/// <summary>Un endroit où il reste quelque chose, vu d'où se tient le joueur.
/// <c>Metres</c> : rien quand le joueur est dans une autre zone.
/// <c>Bascule</c> : l'instant où il se ferme ou s'ouvre, zéro quand on ne sait
/// pas.</summary>
public sealed record Trouvaille(
    Endroit Endroit, IReadOnlyList<Chose> Reste, float? Metres, Moment Moment, double Bascule,
    IReadOnlyList<string> Ciels);

/// <summary>La place du joueur sur un plan, et où il regarde.</summary>
public readonly record struct Place(Vector2 Ou, float Cap);

/// <summary>Ce qu'il y a dans une zone, à un instant. <c>Moi</c> : rien quand le
/// joueur n'y est pas.</summary>
public sealed record Environs(
    Zone Zone, Place? Moi, IReadOnlyList<Trouvaille> Trouvailles, int[] Comptes,
    (string Nom, uint Icone)? Temps, int Endroits)
{
    public int Total => Comptes.Sum();
}

/// <summary>
/// Autour de moi (PLG-R83, PLG-R84) : ce qui manque au joueur dans la zone où il
/// se trouve, ce qui ne va pas durer d'abord, puis le plus près. Ou dans une
/// autre zone, qu'il regarde d'ici (PLG-R92).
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

    /// <summary>La zone où le jeu dit que se trouve le joueur, qu'elle ait un
    /// plan ou non.</summary>
    public uint Territoire => etat.TerritoryType;

    /// <summary>Ce qui entoure le joueur, ou rien : pas de personnage, une zone
    /// sans plan, ou le catalogue pas encore là. Se demande depuis le fil du
    /// jeu.</summary>
    public Environs? Environs()
    {
        var instant = chrono.Elapsed.TotalSeconds;
        if (instant - environsA < RegardAutour) return environs;
        environsA = instant;
        return environs = Essayer(RegarderAutour);
    }

    private Environs? ailleurs;
    private double ailleursA = double.MinValue;
    private uint ailleursOu;

    /// <summary>Ce qu'il y a à prendre dans une autre zone (PLG-R92).</summary>
    public Environs? EnvironsDe(uint territoire)
    {
        var instant = chrono.Elapsed.TotalSeconds;
        if (ailleursOu == territoire && instant - ailleursA < RegardAutour) return ailleurs;
        (ailleursOu, ailleursA) = (territoire, instant);
        return ailleurs = Essayer(() => RegarderAilleurs(territoire));
    }

    private Environs? Essayer(Func<Environs?> regarder)
    {
        try
        {
            return regarder();
        }
        catch (Exception e)
        {
            journal.Warning("alentours illisibles : {0}", e.Message);
            return null;
        }
    }

    /// <summary>Refait le regard à la prochaine demande : une lecture vient de
    /// changer ce que le joueur possède.</summary>
    private void OublierEnvirons()
    {
        environsA = ailleursA = double.MinValue;
        comptesParZone = null;
        manquesA = double.MinValue;
    }

    /// <summary>
    /// La place du joueur à cet instant. La liste peut attendre une demi-seconde,
    /// pas la flèche : elle se relit à chaque image, sinon elle avance par bonds.
    /// </summary>
    public Place? PlaceSur(Zone zone) =>
        objets.LocalPlayer is { } j ? new Place(zone.Placer(j.Position.X, j.Position.Z), j.Rotation) : null;

    /// <summary>À quelle distance du joueur est un endroit, ou rien quand il est
    /// dans une autre zone.</summary>
    public float? DistanceDe(Endroit e) =>
        ContentId != 0 && e.Territoire == Territoire && objets.LocalPlayer is { } j
            ? new Vector2(e.X - j.Position.X, e.Z - j.Position.Z).Length()
            : null;

    private Environs? RegarderAutour()
    {
        Alentours.Assurer();
        if (Catalogue is not { Pret: true } cat || !Alentours.Pret) return null;
        if (objets.LocalPlayer is not { } joueur || Ici is not { } zone) return null;
        var ciel = CielDuJeu();
        // Le ciel se prédit. Mais seulement si la prédiction de cet instant est
        // la bonne : sinon on dit ce qu'il faut attendre, pas quand.
        var previsible = ciel != 0 && Alentours.Ciel(zone.Ciel, Maintenant) == ciel;
        return Regarder(cat, zone, ciel, previsible, joueur.Position);
    }

    private Environs? RegarderAilleurs(uint territoire)
    {
        Alentours.Assurer();
        if (ContentId == 0 || Catalogue is not { Pret: true } cat || !Alentours.Pret) return null;
        if (Alentours.ZoneDe(territoire, 0) is not { } zone) return null;
        // Le ciel d'une autre zone ne se lit pas : il se prédit, si la
        // prédiction est juste là où l'on est.
        var ciel = PrevisionJuste() ? Alentours.Ciel(zone.Ciel, Maintenant) : 0;
        return Regarder(cat, zone, ciel, ciel != 0, null);
    }

    private bool previsionJuste;

    /// <summary>Vrai quand la prédiction retrouve le temps qu'il fait autour du
    /// joueur. Là où rien ne permet de la vérifier, le dernier constat
    /// vaut.</summary>
    private bool PrevisionJuste()
    {
        var ciel = CielDuJeu();
        if (ciel != 0 && Ici is { Ciel: > 0 } zone) previsionJuste = Alentours.Ciel(zone.Ciel, Maintenant) == ciel;
        return previsionJuste;
    }

    private Environs Regarder(Catalogue cat, Zone zone, uint ciel, bool previsible, Vector3? joueur)
    {
        var endroits = Alentours.Dans(zone.Territoire);
        var manquent = Manquent(cat, endroits);
        var maintenant = Maintenant;
        var trouvailles = new List<Trouvaille>();
        foreach (var e in endroits)
        {
            var reste = new List<Chose>();
            foreach (var p in e.Prises)
                if (manquent.TryGetValue(p, out var chose)) reste.Add(chose);
            if (reste.Count == 0) continue;

            var noms = e.Genre == Genre.Vue && cat.Ciels.TryGetValue(e.Prises[0].Id, out var c) ? c : [];
            var (moment, bascule) = Quand(e, noms, zone, maintenant, ciel, previsible);
            float? metres = joueur is { } j ? new Vector2(e.X - j.X, e.Z - j.Z).Length() : null;
            trouvailles.Add(new Trouvaille(e, reste, metres, moment, bascule, Alentours.Traduire(noms)));
        }
        trouvailles.Sort(Comparer);
        return new Environs(zone, joueur is null ? null : PlaceSur(zone), trouvailles, Compter(endroits, manquent),
            Alentours.Temps(ciel), endroits.Count);
    }

    /// <summary>Ce qui ne dure pas d'abord, puis le plus près. D'une autre zone,
    /// rien n'est près : les genres se suivent, chacun par nom.</summary>
    private static int Comparer(Trouvaille a, Trouvaille b)
    {
        if (a.Moment != b.Moment) return a.Moment.CompareTo(b.Moment);
        if (a.Moment != Moment.Toujours)
        {
            // Ce dont on ne sait pas l'heure passe après.
            var x = a.Bascule > 0 ? a.Bascule : double.MaxValue;
            var y = b.Bascule > 0 ? b.Bascule : double.MaxValue;
            if (x != y) return x.CompareTo(y);
        }
        if (a.Metres is { } ma && b.Metres is { } mb && ma != mb) return ma.CompareTo(mb);
        if (a.Metres is null && a.Endroit.Genre != b.Endroit.Genre) return a.Endroit.Genre.CompareTo(b.Endroit.Genre);
        var noms = string.Compare(a.Endroit.Nom, b.Endroit.Nom, StringComparison.CurrentCultureIgnoreCase);
        return noms != 0 ? noms : string.CompareOrdinal(a.Endroit.Id, b.Endroit.Id);
    }

    /// <summary>Combien de choses de chaque genre : la même à deux endroits ne
    /// compte qu'une fois.</summary>
    private static int[] Compter(IReadOnlyList<Endroit> endroits, Dictionary<Prise, Chose> manquent)
    {
        var comptees = new HashSet<Prise>();
        var comptes = new int[Enum.GetValues<Genre>().Length];
        foreach (var e in endroits)
            foreach (var p in e.Prises)
                if (manquent.ContainsKey(p) && comptees.Add(p)) comptes[(int)e.Genre]++;
        return comptes;
    }

    private Dictionary<uint, int[]>? comptesParZone;

    /// <summary>Ce qui reste à prendre dans chaque zone, genre par genre. Tout se
    /// compte d'un coup, quand la liste des cartes s'ouvre.</summary>
    public IReadOnlyDictionary<uint, int[]> ComptesParZone(bool refaire)
    {
        if (comptesParZone is { } deja && !refaire) return deja;
        if (Catalogue is not { Pret: true } cat || !Alentours.Pret) return new Dictionary<uint, int[]>();
        var zones = Alentours.Destinations.Select(d => (d.Territoire, Endroits: Alentours.Dans(d.Territoire))).ToList();
        var manquent = Manquent(cat, [.. zones.SelectMany(z => z.Endroits)]);
        return comptesParZone = zones.ToDictionary(z => z.Territoire, z => Compter(z.Endroits, manquent));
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
                var prise = new Prise(cle, x.Id);
                sortie[prise] = new Chose(cle, x.Id, NomIci(cat, cle, x), x.Icone, Alentours.ConditionDe(prise));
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
