using System.Numerics;
using CodexOlympia.Ui;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace CodexOlympia;

/// <summary>
/// La liste des cartes (PLG-R92) : toutes les zones où il y a quelque chose à
/// chercher, avec ce qu'il y reste. En choisir une la montre dans « Autour de
/// moi » à la place de celle où l'on est.
/// </summary>
public sealed partial class Fenetre
{
    private const string DialogCartes = "###choix-de-carte";

    private string cartesRecherche = string.Empty;

    /// <summary>La dialog est ouverte : le reste de la fenêtre se voile.</summary>
    private bool cartesOuvertes;

    /// <summary>La liste vient de s'ouvrir : elle défile jusqu'à la zone
    /// regardée.</summary>
    private bool cartesViser;

    private void OuvrirLesCartes()
    {
        cartesRecherche = string.Empty;
        cartesViser = true;
        plugin.ComptesParZone(true);
        ImGui.OpenPopup(DialogCartes);
    }

    private void DialogDesCartes(Vector2 page)
    {
        var taille = Vector2.Min(new Vector2(640f, 560f) * E, page - new Vector2(24f * E));
        using var marge = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(20f, 18f) * E);
        cartesOuvertes = CadreDeDialog(DialogCartes, Mots.ChoisirUneCarte, taille);
        if (!cartesOuvertes) return;
        var coin = ImGui.GetWindowPos();
        var fin = coin + ImGui.GetWindowSize();
        var y = coin.Y + 60f * E;
        Recherche("##cherche-carte", Mots.ChercherUneCarte, ref cartesRecherche,
            new Vector2(coin.X + 20f * E, y), fin.X - coin.X - 40f * E);
        y += 30f * E + 10f * E;

        // La liste va jusqu'au bord : sa barre de défilement ne mange pas les
        // noms.
        ImGui.SetCursorScreenPos(new Vector2(coin.X + 20f * E, y));
        var large = fin.X - coin.X - 28f * E;
        using (ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Vector2.Zero))
        using (var liste = ImRaii.Child("##liste-cartes", new Vector2(large, fin.Y - y - 18f * E)))
            if (liste) ListeDesCartes(large - 14f * E);
        ImGui.EndPopup();
    }

    /// <summary>Les zones, l'extension la plus récente d'abord, chacune dans
    /// l'ordre où la carte du jeu les range.</summary>
    private void ListeDesCartes(float large)
    {
        const float H = 34f, Ecart = 5f;
        var dl = ImGui.GetWindowDrawList();
        var ou = ImGui.GetCursorScreenPos();
        var y = ou.Y;
        var cherche = Plat(cartesRecherche.Trim());
        var regardee = autourAilleurs != 0 ? autourAilleurs : plugin.Territoire;
        var comptes = plugin.ComptesParZone(false);
        var colonnes = large >= 500f * E ? 2 : 1;
        var lCase = (large - (colonnes - 1) * Ecart * E) / colonnes;
        foreach (var (majeur, nom) in Garde.Extensions)
        {
            var zones = plugin.Alentours.Destinations
                .Where(z => z.Extension == majeur - 2 && (cherche.Length == 0 || Plat(z.Nom).Contains(cherche)))
                .ToList();
            if (zones.Count == 0) continue;
            Texte.Titre(nom, new Vector2(ou.X, y + 4f * E), Teintes.BronzeHaut, 18);
            y += Texte.Hauteur(Police.Titre(18)) + 10f * E;
            for (var i = 0; i < zones.Count; i++)
            {
                var a = new Vector2(ou.X + i % colonnes * (lCase + Ecart * E), y + i / colonnes * (H + Ecart) * E);
                if (Carte(dl, zones[i], comptes.GetValueOrDefault(zones[i].Territoire), a, new Vector2(lCase, H * E),
                        zones[i].Territoire == regardee))
                    Regarder(zones[i].Territoire);
            }
            y += (zones.Count + colonnes - 1) / colonnes * (H + Ecart) * E + 8f * E;
        }
        if (y == ou.Y)
        {
            Texte.Replie(Mots.AucuneCarte, ou + new Vector2(0f, 8f * E), large, Teintes.Encre2, Police.Normal(14));
            return;
        }
        Pieces.Reserver(new Vector2(ou.X, y), new Vector2(ou.X + large, y + 1f));
        cartesViser = false;
    }

    /// <summary>Une zone dans la liste : son nom, et ce qu'il y reste à prendre.
    /// Vrai quand on vient de la choisir.</summary>
    private bool Carte(ImDrawListPtr dl, Destination zone, int[]? reste, Vector2 ou, Vector2 taille, bool regardee)
    {
        var fin = ou + taille;
        var id = $"##carte-{zone.Territoire}";
        var g = Pieces.Zone(id, ou, taille);
        if (regardee && cartesViser) ImGui.SetScrollHereY(0.4f);
        var ici = zone.Territoire == plugin.Territoire;
        Pieces.Infobulle(Detail(zone, reste, ici));
        var chaud = Mouvement.Survol(id + "#survol", g.Dessus);
        Peinture.Plein(dl, ou, fin, regardee ? Teintes.Onglet : Teintes.Alpha(Teintes.Onglet, chaud * 0.5f), Teintes.RondTuile * E);
        Peinture.Contour(dl, ou, fin, regardee ? Teintes.Bronze : Teintes.Filet, Teintes.RondTuile * E);

        var milieu = (ou.Y + fin.Y) * 0.5f;
        var x = ou.X + 11f * E;
        if (ici)
        {
            Images.Poser(dl, Images.Joueur, new Vector2(x - 3f * E, milieu - 11f * E), 22f * E);
            x += 23f * E;
        }
        var bout = fin.X - 11f * E;
        var total = reste?.Sum() ?? 0;
        if (reste is not null && total == 0)
        {
            Peinture.Coche(dl, new Vector2(bout - 6f * E, milieu), 13f * E, Teintes.Bien);
            bout -= 13f * E;
        }
        else if (total > 0)
        {
            var pn = Police.Gras(13);
            bout -= Texte.ADroite(Mots.Nb(total), new Vector2(bout, milieu - Texte.Hauteur(pn) * 0.5f), Teintes.BronzeHaut, pn);
        }
        var p = regardee ? Police.Demi(13) : Police.Normal(13);
        Texte.Court(zone.Nom, new Vector2(x, milieu - Texte.Hauteur(p) * 0.5f), bout - 8f * E - x,
            regardee ? Teintes.SurOnglet : Teintes.Encre2, p);
        return g.Clic;
    }

    /// <summary>Le nom entier, et ce qui reste genre par genre.</summary>
    private static string Detail(Destination zone, int[]? reste, bool ici)
    {
        var lignes = new List<string> { zone.Nom };
        if (ici) lignes.Add(Mots.TuEsIci);
        if (reste is not null && reste.Sum() == 0) lignes.Add(Mots.RienIci);
        else if (reste is not null)
            foreach (var g in Enum.GetValues<Genre>())
                if (reste[(int)g] > 0) lignes.Add($"{Mots.NomGenre(g)} : {Mots.Nb(reste[(int)g])}");
        return string.Join("\n", lignes);
    }

    private void Regarder(uint territoire)
    {
        autourAilleurs = territoire == plugin.Territoire ? 0 : territoire;
        ImGui.CloseCurrentPopup();
    }
}
