namespace CodexOlympia;

/// <summary>
/// Le temps que le joueur met vraiment (PLG-R100).
///
/// Le jeu ne donne aucune durée : celles d'une première tournée sont estimées.
/// Ensuite, chaque arrêt où quelque chose a été pris dit la sienne. La médiane
/// des derniers compte, et non la moyenne : un arrêt où l'on a laissé le jeu
/// tourner ne fausse rien.
///
/// Ce sont des secondes et rien d'autre, gardées avec les réglages.
/// </summary>
public sealed class Rythme
{
    /// <summary>Combien d'arrêts on garde, et combien il en faut pour s'y
    /// fier.</summary>
    public const int Gardes = 9, Assez = 3;

    /// <summary>Au-delà, le joueur faisait autre chose.</summary>
    private const double TropLong = 3600;

    /// <summary>Les secondes passées à un endroit, par genre.</summary>
    public Dictionary<Genre, List<int>> Arrets { get; set; } = new();

    /// <summary>Les secondes pour arriver dans une autre zone.</summary>
    public List<int> Zones { get; set; } = [];

    /// <summary>Combien de minutes on passe à un endroit, selon ce qu'on y
    /// fait.</summary>
    public int SurPlace(Genre g) => Minutes(Arrets.GetValueOrDefault(g)) ?? Itineraire.SurPlace(g);

    /// <summary>Combien de minutes prend un changement de zone.</summary>
    public int ChangerDeZone() => Minutes(Zones) ?? Itineraire.ChangerDeZone;

    /// <summary>Retient un arrêt. Rend faux quand il n'apprend rien.</summary>
    public bool Noter(Genre g, double secondes)
    {
        if (secondes is <= 0 or > TropLong) return false;
        if (!Arrets.TryGetValue(g, out var l)) Arrets[g] = l = [];
        Ajouter(l, secondes);
        return true;
    }

    /// <summary>Retient un changement de zone.</summary>
    public bool NoterZone(double secondes)
    {
        if (secondes is <= 0 or > TropLong) return false;
        Ajouter(Zones, secondes);
        return true;
    }

    private static void Ajouter(List<int> l, double secondes)
    {
        l.Add((int)Math.Ceiling(secondes));
        if (l.Count > Gardes) l.RemoveRange(0, l.Count - Gardes);
    }

    private static int? Minutes(List<int>? l) =>
        l is { Count: >= Assez } ? Math.Max(1, (int)Math.Round(l.Order().ElementAt(l.Count / 2) / 60.0)) : null;
}
