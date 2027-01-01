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
        Plugin plugin, string id, Endroit e, uint carte, string nom, Vector2 ou, Vector2 taille, int px = 14,
        bool discret = false)
    {
        if (plugin.Trajet.Vers(e))
        {
            if (Bouton($"{id}-arret", Mots.SArreter, true)) plugin.Trajet.Arreter();
            return false;
        }
        var empeche = !plugin.PeutPartir ? Mots.YAllerOccupe : !plugin.Trajet.Pret ? Mots.YAllerPasPret : null;
        var clic = Bouton($"{id}-aller", Mots.YAller, empeche is null);
        Pieces.Infobulle(empeche ?? Mots.YAllerAide);
        if (clic) plugin.Trajet.Partir(e, carte, nom);
        return clic;

        // En retrait quand un autre bouton porte le geste du moment.
        bool Bouton(string cle, string mot, bool actif) => discret
            ? Pieces.BoutonFantome(cle, mot, ou, taille, px, actif)
            : Pieces.BoutonOr(cle, mot, ou, taille, px, actif);
    }

    /// <summary>Où l'on va, dans la barre de titre, avec sa croix : un trajet
    /// s'arrête de n'importe quelle page. Rend faux quand rien n'est en
    /// route.</summary>
    private bool EnRoute(Vector2 ou, float droite, float haut)
    {
        // La tournée d'abord : elle sait à quel arrêt mène le trajet.
        var t = plugin.EnTournee;
        if (t is null && plugin.Trajet.EnRoute is null) return false;
        var cote = 24f * E;
        var place = droite - ou.X - cote - 4f * E - 34f * E;
        string mot;
        using (Polices.Avec(Police.Demi(12)))
            mot = Texte.Tronquer(t is null ? Mots.EnRouteVers(plugin.Trajet.EnRoute!.Nom)
                : t.Finie ? Mots.TourneeFinie : Mots.ArretN(t.Rang + 1, t.Arrets.Count), place);
        var milieu = ou.Y + haut * 0.5f;
        var l = Pieces.Pastille(mot, new Vector2(ou.X, milieu - 12f * E), Teintes.BronzeHaut, plugin.Trajet.EnRoute is not null);
        if (t is not null && page != Page.Tournee
            && Pieces.Zone("##vers-la-tournee", new Vector2(ou.X, milieu - 12f * E), new Vector2(l, 24f * E)).Clic)
            page = Page.Tournee;
        if (!Pieces.Signe("##arret-trajet", new Vector2(ou.X + l + 4f * E, milieu - cote * 0.5f), cote,
                t is null ? Mots.SArreter : Mots.ArreterLaTournee, (dl, centre, c) => Peinture.Croix(dl, centre, 11f * E, c)))
            return true;
        if (t is null) plugin.Trajet.Arreter();
        else plugin.FinirTournee();
        return true;
    }
}
