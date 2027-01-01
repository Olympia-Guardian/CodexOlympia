using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace CodexOlympia.Ui;

/// <summary>Ce que la souris fait sur un plan. <c>Clic</c> : relâchée sans avoir
/// déplacé le plan.</summary>
internal readonly record struct Main(bool Dessus, bool Tenue, bool Clic);

/// <summary>
/// La vue d'un plan de zone : son côté à l'écran et le point du plan qui en
/// occupe le milieu. Elle se cadre seule sur ce qu'il y a à voir, jusqu'à ce que
/// le joueur agrandisse à la molette ou déplace ; un double clic la recadre.
/// </summary>
internal sealed class Planche
{
    private static float E => Peinture.Echelle;

    private bool libre;
    private bool tiree;
    private Vector2 coin;
    private Vector2 vue;

    /// <summary>Le côté du plan entier à l'écran.</summary>
    public float Cote { get; private set; }

    /// <summary>Le point du plan, de zéro à un, au milieu de la vue.</summary>
    public Vector2 Centre { get; private set; }

    /// <summary>Recadre à la prochaine image : on regarde autre chose.</summary>
    public void Recadrer() => libre = false;

    /// <summary>Où tombe un point du plan à l'écran.</summary>
    public Vector2 Sur(Vector2 part) => coin + vue * 0.5f + (part - Centre) * Cote;

    /// <summary>Pose la zone sensible et tient la vue. <paramref name="points"/>
    /// n'est demandé que pour cadrer.</summary>
    public Main Tenir(string id, Vector2 min, Vector2 max, Func<IEnumerable<Vector2>> points)
    {
        coin = min;
        vue = max - min;
        ImGui.SetCursorScreenPos(min);
        ImGui.InvisibleButton(id, vue);
        var dessus = ImGui.IsItemHovered();
        var tenue = ImGui.IsItemActive();
        var relachee = ImGui.IsItemDeactivated();
        if (!libre || Cote <= 0f) Cadrer(points());
        if (dessus) Manier(ImGui.GetIO().MousePos);
        if (tenue && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 4f * E))
        {
            libre = true;
            tiree = true;
            Centre -= ImGui.GetIO().MouseDelta / Cote;
        }
        Borner();
        var clic = relachee && !tiree;
        if (relachee) tiree = false;
        return new Main(dessus, tenue, clic);
    }

    private float Plancher => MathF.Max(vue.X, vue.Y);

    private void Cadrer(IEnumerable<Vector2> points)
    {
        var bas = Vector2.One;
        var haut = Vector2.Zero;
        var vide = true;
        foreach (var p in points)
        {
            vide = false;
            bas = Vector2.Min(bas, p);
            haut = Vector2.Max(haut, p);
        }
        if (vide)
        {
            Cote = Plancher;
            Centre = new Vector2(0.5f);
            return;
        }
        var etendue = Vector2.Max(haut - bas, new Vector2(0.05f));
        var place = (vue - new Vector2(80f * E)) / etendue;
        Cote = Math.Clamp(MathF.Min(place.X, place.Y), Plancher, Plancher * 2.2f);
        Centre = (bas + haut) * 0.5f;
    }

    private void Manier(Vector2 souris)
    {
        if (ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
        {
            libre = false;
            return;
        }
        var molette = ImGui.GetIO().MouseWheel;
        if (molette == 0f) return;
        libre = true;
        var neuf = Math.Clamp(Cote * MathF.Pow(1.18f, molette), Plancher, Plancher * 6f);
        // Le point sous le curseur ne bouge pas.
        var ecart = souris - coin - vue * 0.5f;
        Centre += ecart / Cote - ecart / neuf;
        Cote = neuf;
    }

    /// <summary>Le bord du plan ne rentre jamais dans la vue.</summary>
    private void Borner()
    {
        Cote = MathF.Max(Cote, Plancher);
        var demi = vue * 0.5f / Cote;
        Centre = Vector2.Clamp(Centre, demi, Vector2.One - demi);
    }
}
