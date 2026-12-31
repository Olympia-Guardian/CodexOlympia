namespace CodexOlympia;

/// <summary>Un créneau de la journée d'Éorzéa, en minutes : quand il commence,
/// combien il dure. Il peut passer minuit.</summary>
public readonly record struct Creneau(int Debut, int Duree)
{
    public const int Journee = 24 * 60;

    public int Fin => (Debut + Duree) % Journee;

    /// <summary>Un créneau écrit comme le jeu l'écrit, heures et minutes
    /// collées : 1600 pour seize heures.</summary>
    public static Creneau Entre(int de, int a)
    {
        var debut = Minutes(de);
        var fin = Minutes(a);
        return new Creneau(debut % Journee, fin > debut ? fin - debut : fin - debut + Journee);
    }

    /// <summary>Les minutes montent parfois à soixante : 160 vaut deux
    /// heures.</summary>
    public static int Minutes(int colle) => colle / 100 * 60 + colle % 100;
}

/// <summary>
/// L'horloge et le ciel d'Éorzéa.
///
/// Une journée du jeu dure soixante-dix minutes, et le temps qu'il fait change
/// trois fois par journée. Le ciel se tire d'un nombre que l'heure décide : le
/// même pour tout le monde, et connu d'avance.
/// </summary>
public static class Eorzea
{
    /// <summary>Une heure, une période de temps et une journée d'Éorzéa, en
    /// secondes de chez nous.</summary>
    public const double Heure = 175, Periode = 1400, Journee = 4200;

    private const double Minute = Heure / 60;

    /// <summary>L'heure qu'il est, en minutes depuis minuit.</summary>
    public static double Minutes(double unix) => unix % Journee / Minute;

    /// <summary>Le nombre de 0 à 99 qui décide du ciel à cet instant.</summary>
    public static int Tirage(double unix)
    {
        var t = (long)unix;
        var cloche = t / 175;
        var periode = (uint)((cloche + 8 - cloche % 8) % 24);
        var jours = (uint)(t / 4200);
        var graine = jours * 100 + periode;
        var pas = (graine << 11) ^ graine;
        return (int)(((pas >> 8) ^ pas) % 100);
    }

    /// <summary>
    /// Quand cela s'ouvre ou se ferme : ouvert en ce moment, et l'instant du
    /// prochain changement, en secondes. Un instant nul : rien ne change, ou on
    /// ne sait pas quand.
    ///
    /// <paramref name="beau"/> dit si le ciel convient à un instant donné ;
    /// absent, il convient toujours.
    /// </summary>
    public static (bool Ouvert, double Bascule) Etat(
        IReadOnlyList<Creneau> heures, Func<double, bool>? beau, double unix)
    {
        if (heures.Count == 0 && beau is null) return (true, 0);

        // Les moments où l'heure et le ciel conviennent ensemble, dans l'ordre,
        // période après période. On s'arrête au premier qui n'est pas passé,
        // une journée plus loin pour savoir s'il se prolonge. Au-delà de cent
        // journées du jeu, cinq jours chez nous, on ne promet plus rien.
        const int Horizon = 300;
        double debut = 0, fin = 0;
        var premiere = Math.Floor(unix / Periode) * Periode;
        for (var i = 0; i < Horizon; i++)
        {
            var p = premiere + i * Periode;
            if (beau is not null && !beau(p + 1)) continue;
            foreach (var (a, b) in Moments(heures, p))
            {
                if (b <= unix) continue;
                if (fin > 0 && a > fin + 1) return Conclure(debut, fin, unix);
                if (fin <= 0) debut = a;
                fin = Math.Max(fin, b);
                if (fin - unix > Journee * 2) return (true, 0);
            }
        }
        return fin > 0 ? Conclure(debut, fin, unix) : (false, 0);
    }

    private static (bool, double) Conclure(double debut, double fin, double unix) =>
        debut <= unix ? (true, fin) : (false, debut);

    /// <summary>Les morceaux d'une période que les créneaux couvrent.</summary>
    private static IEnumerable<(double De, double A)> Moments(IReadOnlyList<Creneau> heures, double periode)
    {
        var bout = periode + Periode;
        if (heures.Count == 0)
        {
            yield return (periode, bout);
            yield break;
        }
        var minuit = Math.Floor(periode / Journee) * Journee;
        var trouves = new List<(double De, double A)>();
        // Un créneau de la veille peut passer minuit et finir ici.
        for (var veille = -1; veille <= 0; veille++)
            foreach (var c in heures)
            {
                var a = minuit + veille * Journee + c.Debut * Minute;
                var b = a + c.Duree * Minute;
                a = Math.Max(a, periode);
                b = Math.Min(b, bout);
                if (b > a) trouves.Add((a, b));
            }
        trouves.Sort();
        foreach (var x in trouves) yield return x;
    }
}
