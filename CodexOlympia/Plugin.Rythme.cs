namespace CodexOlympia;

/// <summary>Ce que chaque arrêt apprend des durées (PLG-R100).</summary>
public sealed partial class Plugin
{
    /// <summary>Retient le temps d'un arrêt qui s'achève : celui pour changer de
    /// zone, puis celui passé dedans. Un arrêt où rien n'a été pris n'apprend
    /// rien. Un succès et des courses non plus : on y reste autant qu'il
    /// faut.</summary>
    private void RetenirLeTemps(Tournee t, Arret a)
    {
        if (t.Pour.Cible is not (Cible.Extension or Cible.Metier)) return;
        if (t.ArriveeZone is not { } arrivee || !a.Prises.Any(t.EstPrise)) return;
        var neuf = Reglages.Rythme.Noter(a.Endroit.Genre, Instant - arrivee);
        if (arrivee > t.DebutArret) neuf |= Reglages.Rythme.NoterZone(arrivee - t.DebutArret);
        if (neuf) Enregistrer();
    }
}
