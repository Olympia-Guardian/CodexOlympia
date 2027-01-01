using System.Numerics;
using CodexOlympia.Ui;

namespace CodexOlympia;

/// <summary>
/// Le bouton qui mène quelque part (PLG-R94), le même partout : sur la carte,
/// dans une fiche et dans le petit panneau. Il n'existe qu'avec le plugin qui
/// sait le faire, et il arrête le trajet qu'il a lancé.
/// </summary>
public sealed partial class Fenetre
{
    /// <summary>Rend vrai à l'instant où le trajet part.</summary>
    internal static bool BoutonAller(
        Plugin plugin, string id, Endroit e, uint carte, string nom, Vector2 ou, Vector2 taille, int px = 14)
    {
        if (plugin.Trajet.Vers(e))
        {
            if (Pieces.BoutonOr($"{id}-arret", Mots.SArreter, ou, taille, px)) plugin.Trajet.Arreter();
            return false;
        }
        var empeche = !plugin.PeutPartir ? Mots.YAllerOccupe : !plugin.Trajet.Pret ? Mots.YAllerPasPret : null;
        var clic = Pieces.BoutonOr($"{id}-aller", Mots.YAller, ou, taille, px, actif: empeche is null);
        Pieces.Infobulle(empeche ?? Mots.YAllerAide);
        if (clic) plugin.Trajet.Partir(e, carte, nom);
        return clic;
    }

    /// <summary>Où l'on va, dans la barre de titre, avec sa croix : un trajet
    /// s'arrête de n'importe quelle page. Rend faux quand rien n'est en
    /// route.</summary>
    private bool EnRoute(Vector2 ou, float droite, float haut)
    {
        if (plugin.Trajet.EnRoute is not { } d) return false;
        var cote = 24f * E;
        var place = droite - ou.X - cote - 4f * E - 34f * E;
        string mot;
        using (Polices.Avec(Police.Demi(12))) mot = Texte.Tronquer(Mots.EnRouteVers(d.Nom), place);
        var milieu = ou.Y + haut * 0.5f;
        var l = Pieces.Pastille(mot, new Vector2(ou.X, milieu - 12f * E), Teintes.BronzeHaut, true);
        if (Pieces.Signe("##arret-trajet", new Vector2(ou.X + l + 4f * E, milieu - cote * 0.5f), cote, Mots.SArreter,
                (dl, centre, c) => Peinture.Croix(dl, centre, 11f * E, c)))
            plugin.Trajet.Arreter();
        return true;
    }
}
