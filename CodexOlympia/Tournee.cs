using System.Numerics;

namespace CodexOlympia;

/// <summary>Ce qu'une tournée cherche.</summary>
public enum Cible
{
    /// <summary>Tout ce qui manque dans les zones d'une extension.</summary>
    Extension,

    /// <summary>Ce qui manque au carnet d'un récolteur.</summary>
    Metier,

    /// <summary>Un succès qui compte les récoltes ou les pêches.</summary>
    Succes,

    /// <summary>Les matières d'une liste de courses.</summary>
    Courses,
}

/// <summary>Ce qu'on a demandé. <c>Extension</c> : zéro pour le jeu de base, un
/// par extension ensuite. <c>Numero</c> : le succès visé. <c>Zone</c> : la zone
/// où le faire.</summary>
public sealed record Visee(Cible Cible, int Extension = 0, string Cle = "", uint Numero = 0, uint Zone = 0);

/// <summary>Un endroit où aller, et ce qu'il reste à y prendre. <c>Attente</c> :
/// il ne s'ouvre pas à toute heure.</summary>
internal sealed record Candidat(Endroit Endroit, IReadOnlyList<Chose> Reste, bool Attente = false);

/// <summary>
/// Un arrêt de la tournée. <c>Ou</c> est sa place sur le plan de sa zone, et
/// <c>De</c> celle d'où l'on part pour s'y rendre : l'arrêt d'avant, ou une
/// éthérite. <c>Minutes</c> compte le trajet.
/// </summary>
public sealed record Arret(
    Endroit Endroit, uint Carte, string Zone, IReadOnlyList<Chose> Prises, Vector2 Ou, Vector2? De, bool DEtherite,
    int Minutes);

/// <summary>Une tournée prête, puis en route.</summary>
public sealed class Tournee(Visee pour, int duree, IReadOnlyList<Arret> arrets)
{
    public Visee Pour { get; } = pour;

    /// <summary>Le temps que le joueur a dit avoir, en minutes ; zéro quand la
    /// tournée n'en dépend pas.</summary>
    public int Duree { get; } = duree;

    public IReadOnlyList<Arret> Arrets { get; } = arrets;

    /// <summary>Combien de choses elle peut donner à toute heure.</summary>
    public int Total { get; } = arrets.Sum(a => a.Prises.Count(c => c.Sure));

    /// <summary>Combien de poissons de plus, s'ils veulent bien
    /// mordre.</summary>
    public int SousCondition { get; } = arrets.Sum(a => a.Prises.Count(c => !c.Sure));

    public int Minutes { get; } = arrets.Sum(a => a.Minutes);

    public int Zones { get; } = arrets.Select(a => a.Endroit.Territoire).Distinct().Count();

    // ------------------------------------------------------------- en route

    /// <summary>Le rang de l'arrêt en cours ; égal à leur nombre, elle est
    /// finie.</summary>
    public int Rang { get; internal set; }

    /// <summary>Le personnage qui la fait.</summary>
    public ulong Perso { get; internal set; }

    /// <summary>Quand l'arrêt en cours a commencé, sur l'horloge du
    /// plugin.</summary>
    public double DebutArret { get; internal set; }

    /// <summary>Quand on est entré dans la zone de l'arrêt en cours ; rien tant
    /// qu'on n'y est pas.</summary>
    public double? ArriveeZone { get; internal set; }

    /// <summary>Ce qui est déjà obtenu.</summary>
    public HashSet<Prise> Obtenues { get; } = [];

    /// <summary>Le joueur a fermé le petit panneau de celle-ci.</summary>
    public bool PanneauFerme { get; set; }

    public bool Finie => Rang >= Arrets.Count;

    public Arret? EnCours => Finie ? null : Arrets[Rang];

    public Arret? Ensuite => Rang + 1 < Arrets.Count ? Arrets[Rang + 1] : null;

    public bool EstPrise(Chose c) => Obtenues.Contains(new Prise(c.Cle, c.Id));

    /// <summary>Ce qui reste à prendre à un arrêt : ce qui est sûr, ou ce qui est
    /// sous condition.</summary>
    public int Reste(Arret a, bool sur) => a.Prises.Count(c => c.Sure == sur && !EstPrise(c));

    /// <summary>Ce qui est pris en tout, de ce qui est sûr ou de ce qui est sous
    /// condition.</summary>
    public int Pris(bool sur) => Arrets.Sum(a => a.Prises.Count(c => c.Sure == sur && EstPrise(c)));

    /// <summary>Le temps qu'il reste, en secondes : l'arrêt en cours descend, les
    /// suivants attendent.</summary>
    public double SecondesRestantes(double maintenant)
    {
        if (Finie) return 0;
        var ici = Math.Max(60, Arrets[Rang].Minutes * 60 - (maintenant - DebutArret));
        return ici + Arrets.Skip(Rang + 1).Sum(a => a.Minutes * 60.0);
    }
}

/// <summary>
/// Le calcul d'une tournée (PLG-R96) : ce qu'on ramasse de plus dans le temps
/// donné, sans zigzaguer.
///
/// Un arrêt à la fois, le meilleur d'abord : celui qui ajoute le plus de choses
/// par minute, changement de zone compris. Ce qu'un arrêt précédent donne déjà ne
/// compte pas deux fois, et un poisson sous condition ne passe jamais devant ce qui
/// se prend à toute heure. Puis chaque zone se fait d'une traite, du plus proche au
/// plus proche.
/// </summary>
internal static class Itineraire
{
    /// <summary>Les durées proposées, en minutes.</summary>
    public static readonly IReadOnlyList<int> Durees = [30, 60, 120, 180];

    /// <summary>Changer de zone : la téléportation, et le chemin depuis
    /// l'éthérite. Une estimation, tant que le joueur n'a pas montré la sienne
    /// (<see cref="Rythme"/>).</summary>
    public const int ChangerDeZone = 3;

    /// <summary>Ce qui a une heure peut se faire attendre : il compte pour
    /// moitié, et passe après ce qui est toujours là.</summary>
    private const float PoidsDeLAttente = 0.5f;

    /// <summary>Un poisson sous condition ne mordra peut-être pas : il départage
    /// deux arrêts, et rien de plus. Le lieu le plus riche en a treize, et le plus
    /// long des arrêts prend deux heures, zone comprise : même là, ils pèsent
    /// moins qu'une seule chose sûre.</summary>
    private const float PoidsSousCondition = 0.0005f;

    /// <summary>Se téléporter coûte un peu plus que marcher à distance
    /// égale, sur un plan de côté un.</summary>
    private const float Teleportation = 0.04f;

    /// <summary>Combien de minutes on passe à un endroit, selon ce qu'on y fait :
    /// une estimation, tant que le joueur n'a pas montré la sienne.</summary>
    public static int SurPlace(Genre g) => g switch
    {
        Genre.Peche => 10,
        Genre.Carte => 8,
        Genre.Recolte => 4,
        Genre.Vue => 3,
        _ => 2,
    };

    private static float Poids(Chose c) => c.Sure ? 1f : PoidsSousCondition;

    /// <summary>Les endroits qui tiennent dans le temps donné, les plus rentables
    /// d'abord.</summary>
    public static List<Candidat> Choisir(IReadOnlyList<Candidat> parmi, int minutes, Rythme rythme)
    {
        var reste = parmi.Where(c => c.Reste.Count > 0).ToList();
        var pris = new HashSet<Prise>();
        var zones = new HashSet<uint>();
        var sortie = new List<Candidat>();
        var temps = 0;
        while (true)
        {
            Candidat? meilleur = null;
            var gagne = 0f;
            var cout = 0;
            for (var i = reste.Count - 1; i >= 0; i--)
            {
                var c = reste[i];
                var neuves = 0f;
                foreach (var x in c.Reste)
                    if (!pris.Contains(new Prise(x.Cle, x.Id))) neuves += Poids(x);
                if (neuves == 0f)
                {
                    reste.RemoveAt(i);
                    continue;
                }
                var t = rythme.SurPlace(c.Endroit.Genre) + (zones.Contains(c.Endroit.Territoire) ? 0 : rythme.ChangerDeZone());
                if (temps + t > minutes) continue;
                var par = neuves * (c.Attente ? PoidsDeLAttente : 1f) / t;
                // À égalité, le premier de la liste : elle suit l'ordre de la
                // carte du jeu, et le résultat ne change pas d'une fois à l'autre.
                if (meilleur is not null && par < gagne) continue;
                (meilleur, gagne, cout) = (c, par, t);
            }
            if (meilleur is null) return sortie;
            temps += cout;
            zones.Add(meilleur.Endroit.Territoire);
            foreach (var x in meilleur.Reste) pris.Add(new Prise(x.Cle, x.Id));
            sortie.Add(meilleur);
            reste.Remove(meilleur);
        }
    }

    /// <summary>
    /// Met les arrêts dans l'ordre : la zone où l'on est d'abord, puis celles qui
    /// rapportent le plus, et dans chacune du plus proche au plus proche, en
    /// repartant d'une éthérite quand elle est plus près.
    /// </summary>
    public static List<Arret> Ranger(IReadOnlyList<Candidat> choisis, Alentours alentours, uint ici, Rythme rythme)
    {
        var sortie = new List<Arret>();
        var pris = new HashSet<Prise>();
        var parZone = choisis.GroupBy(c => c.Endroit.Territoire)
            .OrderByDescending(g => g.Key == ici)
            .ThenByDescending(g => g.SelectMany(c => c.Reste).DistinctBy(x => new Prise(x.Cle, x.Id)).Sum(Poids)
                                   / (rythme.ChangerDeZone() + g.Sum(c => rythme.SurPlace(c.Endroit.Genre))));
        foreach (var groupe in parZone)
        {
            if (alentours.ZoneDe(groupe.Key, 0) is not { } zone) continue;
            var etherites = alentours.Etherites(groupe.Key);
            var reste = groupe.Select(c => (Candidat: c, Ou: zone.Placer(c.Endroit.X, c.Endroit.Z))).ToList();
            Vector2? avant = null;
            while (reste.Count > 0)
            {
                var rang = 0;
                Vector2? de = null;
                var dEtherite = false;
                var meilleur = float.MaxValue;
                for (var i = 0; i < reste.Count; i++)
                {
                    if (avant is { } a && Vector2.Distance(a, reste[i].Ou) is var marche && marche < meilleur)
                        (meilleur, rang, de, dEtherite) = (marche, i, a, false);
                    foreach (var e in etherites)
                        if (Vector2.Distance(e, reste[i].Ou) + Teleportation is var vol && vol < meilleur)
                            (meilleur, rang, de, dEtherite) = (vol, i, e, true);
                }
                var (candidat, ou) = reste[rang];
                reste.RemoveAt(rang);
                // Le même poisson nage parfois à deux arrêts : il se compte au
                // premier. Ce qui est sûr se montre avant ce qui ne l'est pas.
                var neuves = candidat.Reste.Where(x => pris.Add(new Prise(x.Cle, x.Id))).OrderBy(x => !x.Sure).ToList();
                if (neuves.Count == 0 && candidat.Reste.Count > 0) continue;
                sortie.Add(new Arret(candidat.Endroit, zone.Carte, zone.Nom, neuves, ou, de, dEtherite,
                    rythme.SurPlace(candidat.Endroit.Genre) + (avant is null ? rythme.ChangerDeZone() : 0)));
                avant = ou;
            }
        }
        return sortie;
    }
}
