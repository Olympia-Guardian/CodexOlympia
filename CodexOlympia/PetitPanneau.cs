using System.Numerics;
using CodexOlympia.Ui;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace CodexOlympia;

/// <summary>
/// Le petit panneau (PLG-R88) : les trois choses les plus proches qui se font
/// maintenant, sans ouvrir la fenêtre. Un clic pose le drapeau, et un bouton y
/// mène quand le plugin qui sait le faire est là (PLG-R94). Le trajet en cours
/// passe en tête, pour s'arrêter d'ici. Il s'efface en combat, en instance, et
/// quand il n'a rien à dire.
/// </summary>
public sealed class PetitPanneau : Window
{
    private const float LargeSeul = 308f, LargeAvecAller = 384f, HTitre = 36f, HRangee = 44f;
    private const int Combien = 3;

    private readonly Plugin plugin;
    private IDisposable? theme;
    private List<Trouvaille> proches = [];
    private Environs? env;
    private Trajet.Demande? route;

    /// <summary>Plus large quand chaque ligne porte son bouton.</summary>
    private float Large => plugin.Trajet.Present ? LargeAvecAller : LargeSeul;

    private static float E => Peinture.Echelle;

    public PetitPanneau(Plugin plugin) : base(
        "Autour de moi###codex-olympia-panneau",
        ImGuiWindowFlags.NoTitleBar
        | ImGuiWindowFlags.NoScrollbar
        | ImGuiWindowFlags.NoScrollWithMouse
        | ImGuiWindowFlags.NoCollapse
        | ImGuiWindowFlags.NoResize
        | ImGuiWindowFlags.NoFocusOnAppearing
        | ImGuiWindowFlags.NoNavFocus)
    {
        this.plugin = plugin;
        IsOpen = true;
        // La touche Échap ferme les menus du jeu, pas ce panneau.
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        AllowPinning = false;
        AllowClickthrough = false;
        SizeCondition = ImGuiCond.Always;
    }

    public override bool DrawConditions()
    {
        if (!plugin.PanneauVisible) return false;
        env = plugin.Environs();
        route = plugin.Trajet.EnRoute;
        var r = plugin.Reglages;
        proches = env is null ? [] : [.. env.Trouvailles
            .Where(t => t.Moment != Moment.PlusTard && !r.AutourSans.Contains(t.Endroit.Genre) && !plugin.Trajet.Vers(t.Endroit))
            .Take(route is null ? Combien : Combien - 1)];
        var lignes = proches.Count + (route is null ? 0 : 1);
        Size = new Vector2(Large, HTitre + 14f + lignes * HRangee + (lignes - 1) * 2f);
        return lignes > 0;
    }

    public override void PreDraw() => theme = Theme.Pousser(new Vector2(Large, HTitre));

    public override void PostDraw()
    {
        theme?.Dispose();
        theme = null;
    }

    public override void Draw()
    {
        var dl = ImGui.GetWindowDrawList();
        var pos = ImGui.GetWindowPos();
        var fin = pos + ImGui.GetWindowSize();
        var bord = new Vector2(MathF.Max(1f, MathF.Floor(E)));
        var min = pos + bord;
        var max = fin - bord;
        using var corps = Polices.Avec(Police.Corps);

        var h = HTitre * E;
        Peinture.Plein(dl, min, new Vector2(max.X, min.Y + h), Teintes.Bandeau, (Teintes.RondFenetre - 1f) * E,
            ImDrawFlags.RoundCornersTop);
        Peinture.FiletBas(dl, min.X, max.X, min.Y + h - 1f);
        ImGui.SetCursorScreenPos(min);
        ImGui.InvisibleButton("##deplacer", new Vector2(MathF.Max(1f, max.X - min.X - 38f * E), h));
        if (ImGui.IsItemActive())
        {
            var delta = ImGui.GetIO().MouseDelta;
            if (delta != Vector2.Zero) ImGui.SetWindowPos(ImGui.GetWindowPos() + delta, ImGuiCond.Always);
        }
        if (ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left)) plugin.OuvrirAutour();
        Texte.Titre(Mots.PageAutour, new Vector2(min.X + 11f * E, min.Y + (h - Texte.Hauteur(Police.Titre(20))) * 0.5f),
            Teintes.Encre, 20);
        if (Pieces.Signe("##fermer", new Vector2(max.X - 33f * E, min.Y + (h - 28f * E) * 0.5f), 28f * E, Mots.Fermer,
                (l, centre, c) => Peinture.Croix(l, centre, 13f * E, c)))
        {
            plugin.Reglages.PetitPanneau = false;
            plugin.Enregistrer();
        }

        var y = min.Y + h + 6f * E;
        if (route is { } d)
        {
            var a = new Vector2(min.X + 6f * E, y);
            var b = new Vector2(max.X - 6f * E, y + HRangee * E);
            Peinture.Plein(dl, a, b, Teintes.Alpha(Teintes.Onglet, 0.6f), Teintes.RondTuile * E);
            LigneDeRoute(dl, d, a + new Vector2(5f * E), Aller(d.Endroit, d.Carte, d.Nom, a, b) - 8f * E);
            y = b.Y + 2f * E;
        }
        foreach (var t in proches)
        {
            var a = new Vector2(min.X + 6f * E, y);
            var b = new Vector2(max.X - 6f * E, y + HRangee * E);
            // Le bouton d'abord : posé sur la ligne, il garde son clic.
            var bout = Aller(t.Endroit, env!.Zone.Carte, Fenetre.TitreDe(t), a, b);
            var g = Pieces.Zone($"##proche-{t.Endroit.Id}", a, new Vector2(bout - a.X, b.Y - a.Y));
            Pieces.Infobulle(Mots.PoserLeDrapeau);
            var chaud = Mouvement.Survol($"##proche-{t.Endroit.Id}#survol", g.Dessus);
            if (chaud > 0f) Peinture.Plein(dl, a, new Vector2(bout, b.Y), Teintes.Alpha(Teintes.Onglet, chaud * 0.6f), Teintes.RondTuile * E);
            Fenetre.EnTete(dl, t, a + new Vector2(5f * E), bout - 8f * E, HRangee - 10f, true);
            if (g.Clic) Lieux.PoserDrapeau(t.Endroit.Territoire, env.Zone.Carte, t.Endroit.X, t.Endroit.Z);
            y = b.Y + 2f * E;
        }
        Peinture.Cadre(dl, pos, fin, Teintes.RondFenetre * E, bord.X);
    }

    /// <summary>Le bouton au bout d'une ligne. Rend la place où le reste doit
    /// finir : le bord de la ligne, sans l'autre plugin.</summary>
    private float Aller(Endroit e, uint carte, string nom, Vector2 a, Vector2 b)
    {
        if (!plugin.Trajet.Present) return b.X;
        var taille = new Vector2(68f, 28f) * E;
        var ou = new Vector2(b.X - taille.X - 6f * E, (a.Y + b.Y - taille.Y) * 0.5f);
        Fenetre.BoutonAller(plugin, $"##panneau-{e.Territoire}-{e.Id}", e, carte, nom, ou, taille, 12);
        return ou.X;
    }

    /// <summary>Où l'on va : le nom, et la distance qui reste une fois dans la
    /// zone.</summary>
    private void LigneDeRoute(ImDrawListPtr dl, Trajet.Demande d, Vector2 ou, float droite)
    {
        var haut = (HRangee - 10f) * E;
        var cote = 34f * E;
        Images.Poser(dl, d.Endroit.Marque, new Vector2(ou.X, ou.Y + (haut - cote) * 0.5f), cote);
        var x = ou.X + cote + 10f * E;
        var p1 = Police.Demi(14);
        var p2 = Police.Normal(12);
        var h1 = Texte.Hauteur(p1);
        var y = ou.Y + (haut - h1 - Texte.Hauteur(p2) + 3f * E) * 0.5f;
        var loin = plugin.DistanceDe(d.Endroit) is { } m ? Fenetre.Metres(m) : string.Empty;
        var lLoin = Texte.ADroite(loin, new Vector2(droite, ou.Y + (haut - Texte.Hauteur(Police.Gras(13))) * 0.5f), Teintes.Encre, Police.Gras(13));
        Texte.Court(d.Nom, new Vector2(x, y), droite - x - lLoin - 10f * E, Teintes.Encre, p1);
        Texte.Court(Mots.EnRoute, new Vector2(x, y + h1 - 3f * E), droite - x - lLoin - 10f * E, Teintes.BronzeHaut, p2);
    }
}
