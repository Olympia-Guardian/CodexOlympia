using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace CodexOlympia.Ui;

/// <summary>
/// Le thème poussé dans ImGui avant de dessiner, retiré après.
///
/// La marge de fenêtre est à zéro : la barre de titre et le rail touchent les
/// bords, et chaque page remet la sienne. Le bord aussi : le cadre de bronze se
/// dessine à la main.
/// </summary>
internal static class Theme
{
    /// <summary><paramref name="tailleMin"/> remplace la taille minimale de la
    /// fenêtre : une fenêtre réduite à sa barre descend sous celle du thème.</summary>
    public static IDisposable Pousser(Vector2? tailleMin = null)
    {
        var e = Peinture.Echelle;
        var styles = ImRaii.PushStyle(ImGuiStyleVar.WindowRounding, Teintes.RondFenetre * e)
            .Push(ImGuiStyleVar.WindowBorderSize, 0f)
            .Push(ImGuiStyleVar.WindowPadding, Vector2.Zero)
            .Push(ImGuiStyleVar.ChildRounding, 0f)
            .Push(ImGuiStyleVar.ChildBorderSize, 0f)
            .Push(ImGuiStyleVar.FrameRounding, Teintes.RondTuile * e)
            .Push(ImGuiStyleVar.FrameBorderSize, 1f)
            .Push(ImGuiStyleVar.FramePadding, new Vector2(12f, 5f) * e)
            .Push(ImGuiStyleVar.ItemSpacing, new Vector2(8f, 8f) * e)
            .Push(ImGuiStyleVar.ItemInnerSpacing, new Vector2(7f, 5f) * e)
            .Push(ImGuiStyleVar.ScrollbarSize, 8f * e)
            .Push(ImGuiStyleVar.ScrollbarRounding, 4f * e)
            .Push(ImGuiStyleVar.PopupRounding, Teintes.RondBloc * e)
            .Push(ImGuiStyleVar.WindowMinSize, (tailleMin ?? new Vector2(420f, 320f)) * e);

        var couleurs = ImRaii.PushColor(ImGuiCol.WindowBg, Teintes.Fond)
            .Push(ImGuiCol.ChildBg, Vector4.Zero)
            .Push(ImGuiCol.PopupBg, Teintes.Fond)
            .Push(ImGuiCol.Border, Teintes.Filet)
            .Push(ImGuiCol.Text, Teintes.Encre)
            .Push(ImGuiCol.TextDisabled, Teintes.Discret)
            .Push(ImGuiCol.TextSelectedBg, Teintes.Alpha(Teintes.Bronze, 0.55f))
            .Push(ImGuiCol.FrameBg, Teintes.Puits)
            .Push(ImGuiCol.FrameBgHovered, Teintes.Puits)
            .Push(ImGuiCol.FrameBgActive, Teintes.Puits)
            .Push(ImGuiCol.ScrollbarBg, Vector4.Zero)
            .Push(ImGuiCol.ScrollbarGrab, Teintes.BronzeBas)
            .Push(ImGuiCol.ScrollbarGrabHovered, Teintes.Bronze)
            .Push(ImGuiCol.ScrollbarGrabActive, Teintes.BronzeHaut)
            .Push(ImGuiCol.ResizeGrip, Vector4.Zero)
            .Push(ImGuiCol.ResizeGripHovered, Teintes.Alpha(Teintes.Bronze, 0.5f))
            .Push(ImGuiCol.ResizeGripActive, Teintes.Alpha(Teintes.BronzeHaut, 0.7f))
            .Push(ImGuiCol.ModalWindowDimBg, Teintes.Alpha(Teintes.Voile, 0.7f))
            .Push(ImGuiCol.CheckMark, Teintes.BronzeHaut)
            .Push(ImGuiCol.Button, Teintes.Onglet)
            .Push(ImGuiCol.ButtonHovered, Teintes.Bronze)
            .Push(ImGuiCol.ButtonActive, Teintes.Bronze)
            .Push(ImGuiCol.Header, Teintes.Onglet)
            .Push(ImGuiCol.HeaderHovered, Teintes.Alpha(Teintes.Bronze, 0.6f))
            .Push(ImGuiCol.HeaderActive, Teintes.Bronze);

        return new Portee(styles, couleurs);
    }

    /// <summary>Les deux piles se rendent dans l'ordre inverse : couleurs
    /// d'abord, styles ensuite.</summary>
    private sealed class Portee(IDisposable styles, IDisposable couleurs) : IDisposable
    {
        public void Dispose()
        {
            couleurs.Dispose();
            styles.Dispose();
        }
    }
}
