using System.Numerics;
using CodexOlympia.Ui;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace CodexOlympia;

/// <summary>
/// Le petit panneau (PLG-R88) : les trois choses les plus proches qui se font
/// maintenant, sans ouvrir la fenêtre. Un clic pose le drapeau. Il s'efface en
/// combat, en instance, et quand il n'a rien à dire.
/// </summary>
public sealed class PetitPanneau : Window
{
    private const float Large = 308f, HTitre = 36f, HRangee = 44f;
    private const int Combien = 3;

    private readonly Plugin plugin;
    private IDisposable? theme;
    private List<Trouvaille> proches = [];
    private Environs? env;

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
        if (env is null) return false;
        var r = plugin.Reglages;
        proches = [.. env.Trouvailles
            .Where(t => t.Moment != Moment.PlusTard && !r.AutourSans.Contains(t.Endroit.Genre))
            .Take(Combien)];
        Size = new Vector2(Large, HTitre + 14f + proches.Count * HRangee + (proches.Count - 1) * 2f);
        return proches.Count > 0;
    }

    public override void PreDraw() => theme = Theme.Pousser(new Vector2(Large, HTitre));

    public override void PostDraw()
    {
        theme?.Dispose();
        theme = null;
    }

    public override void Draw()
    {
        if (env is null) return;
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
        foreach (var t in proches)
        {
            var a = new Vector2(min.X + 6f * E, y);
            var b = new Vector2(max.X - 6f * E, y + HRangee * E);
            var g = Pieces.Zone($"##proche-{t.Endroit.Id}", a, b - a);
            Pieces.Infobulle(Mots.PoserLeDrapeau);
            var chaud = Mouvement.Survol($"##proche-{t.Endroit.Id}#survol", g.Dessus);
            if (chaud > 0f) Peinture.Plein(dl, a, b, Teintes.Alpha(Teintes.Onglet, chaud * 0.6f), Teintes.RondTuile * E);
            Fenetre.EnTete(dl, t, a + new Vector2(5f * E), b.X - 8f * E, HRangee - 10f, true);
            if (g.Clic) Lieux.PoserDrapeau(t.Endroit.Territoire, env.Zone.Carte, t.Endroit.X, t.Endroit.Z);
            y = b.Y + 2f * E;
        }
        Peinture.Cadre(dl, pos, fin, Teintes.RondFenetre * E, bord.X);
    }
}
