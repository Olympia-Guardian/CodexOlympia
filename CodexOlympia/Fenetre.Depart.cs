using System.Numerics;
using System.Text.RegularExpressions;
using CodexOlympia.Ui;
using Dalamud.Bindings.ImGui;

namespace CodexOlympia;

/// <summary>
/// La première ouverture (PLG-R85) : relier un personnage en trois gestes. Le
/// site s'ouvre sur la bonne page, le jeton se colle d'un clic, et la lecture
/// montre tout avant que rien ne parte.
/// </summary>
public sealed partial class Fenetre
{
    /// <summary>La forme d'un jeton : le serveur n'en crée pas d'autre. Ce qui
    /// n'y ressemble pas ne quitte pas le presse-papiers.</summary>
    [GeneratedRegex("^syn-[0-9a-f]{32}$", RegexOptions.IgnoreCase)]
    private static partial Regex Jeton();

    /// <summary>Le personnage qu'on est en train de relier, et ce qui est
    /// fait.</summary>
    private ulong departPour;
    private bool departSite;
    private bool departColle;

    /// <summary>Le joueur a préféré regarder d'abord, pour cette session et pour
    /// ce personnage.</summary>
    private ulong departPlusTard;

    private string departErreur = string.Empty;

    /// <summary>Vrai tant que ce personnage n'est pas relié, ou qu'il change de
    /// jeton : la première ouverture prend alors toute la fenêtre.</summary>
    private bool AuDepart
    {
        get
        {
            var id = plugin.ContentId;
            if (id == 0) return false;
            if (departPour == id) return true;
            if (plugin.Jeton.Length > 0 || departPlusTard == id) return false;
            Relier();
            return true;
        }
    }

    private int EtapeDuDepart => departColle ? 3 : departSite ? 2 : 1;

    /// <summary>Reprend les trois gestes au début.</summary>
    private void Relier()
    {
        departPour = plugin.ContentId;
        departPlusTard = 0;
        departSite = false;
        departColle = false;
        departErreur = string.Empty;
    }

    private void FinirLeDepart(Page suite)
    {
        departPour = 0;
        page = suite;
    }

    private void PageDepart(Vector2 min, Vector2 max)
    {
        var dl = ImGui.GetWindowDrawList();
        var rond = (Teintes.RondFenetre - 1f) * E;
        FondDeZone(dl, plugin.Ici, min, max, new Vector2(0.5f, 0.5f), rond, ImDrawFlags.RoundCornersBottom);
        Peinture.VoileHaut(dl, min, max - new Vector2(0f, rond), Teintes.Voile, (0f, 0.9f), (0.48f, 0.35f), (1f, 0.8f));

        var x = min.X + 40f * E;
        var large = max.X - min.X - 80f * E;
        var y = min.Y + 44f * E;
        Texte.TitreCourt(Mots.RelieNom(plugin.Personnage.Nom), new Vector2(x, y), large, Teintes.Encre, 52);
        y += Texte.Hauteur(Police.Titre(52)) + 4f * E;
        Texte.Replie(Mots.UneSeuleFois, new Vector2(x, y), large, Teintes.Encre, Police.Normal(18));

        // On peut toujours repartir : garder son jeton, ou regarder d'abord.
        var garde = plugin.Jeton.Length > 0 && !departColle;
        if (garde || plugin.Jeton.Length == 0)
        {
            var mot = garde ? Mots.GarderMonJeton : Mots.PlusTardLien;
            var p = Police.Demi(13);
            if (Pieces.Lien("##plus-tard", mot,
                    new Vector2(max.X - 18f * E - Texte.Mesurer(mot, p).X, min.Y + 16f * E), p))
            {
                if (!garde) departPlusTard = plugin.ContentId;
                FinirLeDepart(garde ? Page.Reglages : Page.Autour);
            }
        }

        var ecart = 14f * E;
        var l = (large - ecart * 2f) / 3f;
        var h = MathF.Max(236f, HauteurDesEtapes(l) / E) * E;
        var haut = max.Y - 40f * E - h;
        if (Etape(dl, 1, Images.Jeton, Mots.Etape1, Mots.Etape1Aide, Mots.Etape1Geste, new Vector2(x, haut), l, h))
        {
            Dalamud.Utility.Util.OpenLink(PageDeCompte);
            departSite = true;
        }
        if (Etape(dl, 2, Images.Coller, Mots.Etape2, departErreur.Length > 0 ? departErreur : Mots.Etape2Aide, Mots.Etape2Geste,
                new Vector2(x + l + ecart, haut), l, h, departErreur.Length > 0))
            Coller();
        if (Etape(dl, 3, Images.Lire, Mots.Etape3, Mots.Etape3Aide, Mots.Etape3Geste,
                new Vector2(x + 2f * (l + ecart), haut), l, h))
        {
            plugin.RegarderAJour();
            FinirLeDepart(Page.Accueil);
        }
    }

    /// <summary>Prend le jeton dans le presse-papiers. Rien d'autre n'y est
    /// retenu, ni montré.</summary>
    private void Coller()
    {
        var colle = ImGui.GetClipboardText()?.Trim() ?? string.Empty;
        if (!Jeton().IsMatch(colle))
        {
            departErreur = Mots.PasUnJeton;
            return;
        }
        departErreur = string.Empty;
        plugin.PoserJeton(colle);
        departSite = true;
        departColle = true;
    }

    private static float HauteurDesEtapes(float large)
    {
        var dedans = large - 40f * E;
        var p = Police.Normal(14);
        var texte = new[] { Mots.Etape1Aide, Mots.Etape2Aide, Mots.Etape3Aide, Mots.PasUnJeton }
            .Max(t => Texte.HauteurRepliee(t, dedans, p));
        return (20f + 52f + 12f + 9f + 12f + 42f + 20f) * E + Texte.Hauteur(Police.Titre(24)) + texte;
    }

    /// <summary>Une étape : celle du moment a son bouton plein, celles qui sont
    /// faites leur coche. On peut toutes les refaire.</summary>
    private bool Etape(ImDrawListPtr dl, int n, uint icone, string titre, string texte, string geste,
        Vector2 ou, float large, float haut, bool erreur = false)
    {
        var fin = ou + new Vector2(large, haut);
        var courante = n == EtapeDuDepart;
        var faite = n < EtapeDuDepart;
        Peinture.Carte(dl, ou, fin, 6f * E, Teintes.Alpha(Teintes.Puits, 0.93f), courante ? Teintes.BronzeHaut : Teintes.Filet);
        var x = ou.X + 20f * E;
        var dedans = large - 40f * E;
        var y = ou.Y + 20f * E;
        Images.Poser(dl, icone, new Vector2(x, y), 52f * E, 1f, 8f);
        if (faite) Peinture.RondFait(dl, new Vector2(fin.X - 33f * E, y + 13f * E), 26f * E);
        y += 64f * E;
        Texte.TitreCourt(titre, new Vector2(x, y), dedans, Teintes.Encre, 24);
        y += Texte.Hauteur(Police.Titre(24)) + 9f * E;
        Texte.Replie(texte, new Vector2(x, y), dedans, erreur ? Teintes.Alerte : Teintes.Encre2, Police.Normal(14));
        var bouton = new Vector2(x, fin.Y - 62f * E);
        var taille = new Vector2(dedans, 42f * E);
        // Lire sans jeton ne servirait qu'à moitié : l'étape attend la
        // deuxième.
        return courante
            ? Pieces.BoutonOr($"##etape{n}", geste, bouton, taille)
            : Pieces.BoutonFantome($"##etape{n}", geste, bouton, taille, 14, n < 3);
    }
}
