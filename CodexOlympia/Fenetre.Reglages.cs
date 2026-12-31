using System.Numerics;
using CodexOlympia.Ui;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace CodexOlympia;

/// <summary>Les réglages : le personnage et son jeton, ce que le plugin fait en
/// jeu, la langue, et où nous trouver.</summary>
public sealed partial class Fenetre
{
    private const string LeSite = "https://codex-olympia.com/";

    /// <summary>La page du compte, où le jeton se crée.</summary>
    private const string PageDeCompte = "https://codex-olympia.com/account";

    /// <summary>Le Discord de l'appli, où l'on pose ses questions.</summary>
    private const string Discord = "https://discord.gg/vG4sMjjHFy";

    /// <summary>Le forum des bugs, sur ce Discord : un post par bug.</summary>
    private const string Bugs = "https://discord.com/channels/1542459890524749864/1542472939427864706";

    /// <summary>Le pot à café de l'auteur de l'application.</summary>
    private const string Cafe = "https://buymeacoffee.com/derp4kiin";

    private void PageReglages(Vector2 min, Vector2 max)
    {
        ImGui.SetCursorScreenPos(min);
        using var page = ImRaii.Child("##reglages", max - min);
        if (!page) return;
        var dl = ImGui.GetWindowDrawList();
        var debut = ImGui.GetCursorScreenPos() + new Vector2(18f, 16f) * E;
        var large = max.X - min.X - 36f * E;
        var r = plugin.Reglages;
        const float Ecart = 14f;

        var y = TonPersonnage(dl, debut, large) + Ecart * E;

        // ---- en jeu
        const float HLigne = 62f;
        (uint Icone, string Nom, string Aide, bool Oui, Action<bool> Poser)[] choix =
        [
            (Images.Synchro, Mots.EnvoyerSeul, Mots.EnvoyerSeulAide, r.SyncAuto, v => r.SyncAuto = v),
            (Images.Horloge, Mots.LigneInfos, Mots.LigneInfosAide, r.LigneInfos, v => r.LigneInfos = v),
            (Images.Autour, Mots.PetitPanneau, Mots.PetitPanneauAide, r.PetitPanneau, v => r.PetitPanneau = v),
            (Images.Tenue, Mots.PrevenirPieces, Mots.PrevenirPiecesAide, r.AvisEnJeu, v => r.AvisEnJeu = v),
        ];
        var dedans = Bloc(dl, new Vector2(debut.X, y), large, choix.Length * HLigne * E, Mots.EnJeu);
        for (var i = 0; i < choix.Length; i++)
        {
            var c = choix[i];
            var a = new Vector2(debut.X, dedans + i * HLigne * E);
            if (i > 0) Peinture.FiletBas(dl, a.X + 14f * E, a.X + large - 14f * E, a.Y);
            if (!Reglage(dl, $"##reglage{i}", c.Icone, c.Nom, c.Aide, c.Oui, a, large, HLigne * E)) continue;
            c.Poser(!c.Oui);
            plugin.Enregistrer();
        }
        y = dedans + choix.Length * HLigne * E + Ecart * E;

        // ---- la langue, et où nous trouver
        var moitie = (large - Ecart * E) * 0.5f;
        string[] langues = [Mots.LangueAuto, "Français", "English"];
        var haut = Bloc(dl, new Vector2(debut.X, y), moitie, 60f * E, Mots.Langue_);
        var langue = Pieces.Segment("##langue", new Vector2(debut.X + 14f * E, haut + 13f * E), langues, (int)r.Langue, 34f, 14f, 4f);
        if (langue >= 0) plugin.ChoisirLangue((Langue)langue);

        var x = debut.X + moitie + Ecart * E;
        Bloc(dl, new Vector2(x, y), moitie, 60f * E, "Codex Olympia");
        (string Mot, string Adresse, string Aide)[] liens =
        [
            (Mots.LeSite, LeSite, string.Empty),
            (Mots.Discord, Discord, string.Empty),
            (Mots.UnBug, Bugs, Mots.Bugs),
            (Mots.UnCafe, Cafe, Mots.SoutienAide),
        ];
        var marge = MathF.Min(14f, (moitie - 28f * E - 24f * E - liens.Sum(l => Texte.Mesurer(l.Mot, Police.Demi(13)).X))
                                   / (2f * liens.Length * E));
        var ax = x + 14f * E;
        for (var i = 0; i < liens.Length; i++)
        {
            var l = Pieces.LargeurBouton(liens[i].Mot, MathF.Max(5f, marge), 13);
            if (Pieces.BoutonFantome($"##lien{i}", liens[i].Mot, new Vector2(ax, haut + 13f * E), new Vector2(l, 34f * E), 13))
                Dalamud.Utility.Util.OpenLink(liens[i].Adresse);
            Pieces.Infobulle(liens[i].Aide);
            ax += l + 8f * E;
        }
        y = haut + 60f * E + Ecart * E;

        // La version, tout en bas, discrète : ce qu'on demande quand on
        // signale un bug.
        var petit = Police.Normal(12);
        var hPetit = Texte.Hauteur(petit);
        y = MathF.Max(y, debut.Y + max.Y - min.Y - 32f * E - hPetit);
        if (typeof(Fenetre).Assembly.GetName().Version is { } v)
            Texte.A(Mots.VersionN($"{v.Major}.{v.Minor}.{v.Build}"), new Vector2(debut.X, y), Teintes.Discret, petit);
        Pieces.Reserver(debut, new Vector2(debut.X + large, y + hPetit));
    }

    /// <summary>Un bloc et son bandeau. Rend la hauteur où son contenu
    /// commence.</summary>
    private static float Bloc(ImDrawListPtr dl, Vector2 ou, float large, float hauteur, string titre)
    {
        var hTete = Texte.Hauteur(Police.Titre(20)) + 18f * E;
        var fin = ou + new Vector2(large, hTete + hauteur);
        var rond = Teintes.RondBloc * E;
        Peinture.Plein(dl, ou, fin, Teintes.Puits, rond);
        Peinture.Plein(dl, ou, new Vector2(fin.X, ou.Y + hTete), Teintes.Bandeau, rond, ImDrawFlags.RoundCornersTop);
        Peinture.FiletBas(dl, ou.X, fin.X, ou.Y + hTete - 1f);
        Peinture.Contour(dl, ou, fin, Teintes.Filet, rond);
        Texte.Titre(titre, ou + new Vector2(14f, 9f) * E, Teintes.Encre, 20);
        return ou.Y + hTete;
    }

    private float TonPersonnage(ImDrawListPtr dl, Vector2 ou, float large)
    {
        const float H = 62f;
        var haut = Bloc(dl, ou, large, H * E, Mots.TonPersonnage);
        var milieu = haut + H * 0.5f * E;
        var x = ou.X + 14f * E;
        var bout = ou.X + large - 14f * E;
        if (plugin.ContentId == 0)
        {
            Texte.A(Mots.PasDePerso, new Vector2(x, milieu - Texte.Hauteur(Police.Normal(14)) * 0.5f), Teintes.Encre2, Police.Normal(14));
            return haut + H * E;
        }

        var relie = plugin.Jeton.Length > 0;
        var autre = relie ? plugin.JetonDUnAutre : null;
        if (relie && autre is null) Peinture.RondFait(dl, new Vector2(x + 18f * E, milieu), 36f * E);
        else Images.Poser(dl, Images.Jeton, new Vector2(x, milieu - 18f * E), 36f * E, 1f, 6f);

        var mot = relie ? Mots.ChangerDeJeton : Mots.Relier;
        var l = Pieces.LargeurBouton(mot, 14f, 13, !relie);
        var coin = new Vector2(bout - l, milieu - 17f * E);
        var clic = relie
            ? Pieces.BoutonFantome("##jeton", mot, coin, new Vector2(l, 34f * E), 13)
            : Pieces.BoutonOr("##jeton", mot, coin, new Vector2(l, 34f * E), 13);
        if (clic) Relier();

        var tx = x + 49f * E;
        var lt = coin.X - 12f * E - tx;
        DeuxLignes(plugin.Personnage.Nom,
            !relie ? Mots.PasDeJeton
            : autre is not null ? Mots.JetonDUnAutre(autre)
            : Mots.Relie(plugin.Visage.Qui?.Derniere),
            tx, milieu, lt, autre is null ? Teintes.Discret : Teintes.Alerte);
        return haut + H * E;
    }

    /// <summary>Une ligne qui s'allume ou s'éteint. Toute la ligne se clique.</summary>
    private static bool Reglage(ImDrawListPtr dl, string id, uint icone, string nom, string aide, bool oui,
        Vector2 ou, float large, float haut)
    {
        var g = Pieces.Zone(id, ou, new Vector2(large, haut));
        var chaud = Mouvement.Survol(id + "#survol", g.Dessus);
        if (chaud > 0f)
            Peinture.Plein(dl, ou + new Vector2(1f), ou + new Vector2(large - 1f, haut), Teintes.Alpha(Teintes.Onglet, chaud * 0.3f));
        var milieu = ou.Y + haut * 0.5f;
        var x = ou.X + 14f * E;
        Images.Poser(dl, icone, new Vector2(x, milieu - 18f * E), 36f * E, 1f, 6f);
        var taille = new Vector2(44f, 24f) * E;
        var bout = ou.X + large - 14f * E - taille.X;
        Pieces.DessinerInterrupteur(id, new Vector2(bout, milieu - taille.Y * 0.5f), taille, oui);
        DeuxLignes(nom, aide, x + 49f * E, milieu, bout - 14f * E - x - 49f * E, Teintes.Discret);
        return g.Clic;
    }

    private static void DeuxLignes(string nom, string aide, float x, float milieu, float large, Vector4 teinte)
    {
        var h1 = Texte.Hauteur(Police.Demi(15));
        var h2 = Texte.Hauteur(Police.Normal(13));
        var y = milieu - (h1 + h2 - 2f * E) * 0.5f;
        Texte.Court(nom, new Vector2(x, y), large, Teintes.Encre, Police.Demi(15));
        Texte.Court(aide, new Vector2(x, y + h1 - 2f * E), large, teinte, Police.Normal(13));
    }
}
