using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace CodexOlympia.Ui;

/// <summary>
/// Écrire à une position choisie, plutôt que là où le curseur d'ImGui se
/// trouve : une carte place ses textes, le curseur ne sert qu'à réserver la
/// place à la fin. Chaque appel dit sa police ; sans elle, c'est celle du
/// moment.
/// </summary>
internal static class Texte
{
    public static Vector2 Mesurer(string t) => ImGui.CalcTextSize(t);

    public static Vector2 Mesurer(string t, Police p)
    {
        using var pose = Polices.Avec(p);
        return ImGui.CalcTextSize(t);
    }

    public static void A(string t, Vector2 ou, Vector4 c)
        => ImGui.GetWindowDrawList().AddText(Rond(ou), Peinture.Col(c), t);

    public static void A(string t, Vector2 ou, Vector4 c, Police p)
    {
        using var pose = Polices.Avec(p);
        A(t, ou, c);
    }

    /// <summary>Écrit et rend la largeur, pour poser la suite derrière.</summary>
    public static float Ligne(string t, Vector2 ou, Vector4 c, Police p)
    {
        using var pose = Polices.Avec(p);
        A(t, ou, c);
        return Mesurer(t).X;
    }

    /// <summary>Un texte qui ne dépasse pas : réduit et suivi de trois points
    /// quand il est trop long.</summary>
    public static void Court(string t, Vector2 ou, float largeur, Vector4 c, Police p)
    {
        using var pose = Polices.Avec(p);
        A(Tronquer(t, largeur), ou, c);
    }

    public static void Milieu(string t, Vector2 min, Vector2 max, Vector4 c, Police p)
    {
        using var pose = Polices.Avec(p);
        var s = Mesurer(t);
        A(t, new Vector2((min.X + max.X - s.X) * 0.5f, (min.Y + max.Y - s.Y) * 0.5f), c);
    }

    /// <summary>Calé à droite de <paramref name="droite"/>. Rend la largeur
    /// prise.</summary>
    public static float ADroite(string t, Vector2 droite, Vector4 c, Police p)
    {
        using var pose = Polices.Avec(p);
        var l = Mesurer(t).X;
        A(t, new Vector2(droite.X - l, droite.Y), c);
        return l;
    }

    /// <summary>Un titre : la police étroite, en capitales.</summary>
    public static float Titre(string t, Vector2 ou, Vector4 c, int px)
        => Ligne(t.ToUpper(), ou, c, Police.Titre(px));

    public static float LargeurTitre(string t, int px) => Mesurer(t.ToUpper(), Police.Titre(px)).X;

    public static void TitreCourt(string t, Vector2 ou, float largeur, Vector4 c, int px)
        => Court(t.ToUpper(), ou, largeur, c, Police.Titre(px));

    /// <summary>La hauteur d'une ligne dans une police, à l'échelle du
    /// moment.</summary>
    public static float Hauteur(Police p)
    {
        using var pose = Polices.Avec(p);
        return ImGui.GetTextLineHeight();
    }

    /// <summary>Un texte replié sur une largeur. Rend la hauteur prise.</summary>
    public static float Replie(string t, Vector2 ou, float largeur, Vector4 c, Police p)
    {
        using var pose = Polices.Avec(p);
        ImGui.GetWindowDrawList().AddText(
            ImGui.GetFont(), ImGui.GetFontSize(), Rond(ou), Peinture.Col(c), t, largeur);
        return HauteurRepliee(t, largeur);
    }

    public static float HauteurRepliee(string t, float largeur, Police p)
    {
        using var pose = Polices.Avec(p);
        return HauteurRepliee(t, largeur);
    }

    private static float HauteurRepliee(string t, float largeur) => ImGui.CalcTextSize(t, false, largeur).Y;

    /// <summary>Le texte réduit à ce qui tient, suivi de trois points. Par
    /// dichotomie : la liste se redessine à chaque image.</summary>
    public static string Tronquer(string t, float largeur)
    {
        if (largeur <= 0f) return string.Empty;
        if (Mesurer(t).X <= largeur) return t;
        var points = Mesurer("…").X;
        var bas = 0;
        var haut = t.Length;
        while (bas < haut)
        {
            var milieu = (bas + haut + 1) / 2;
            if (Mesurer(t[..milieu]).X + points <= largeur) bas = milieu;
            else haut = milieu - 1;
        }
        return bas <= 0 ? "…" : t[..bas].TrimEnd() + "…";
    }

    /// <summary>Une lettre posée entre deux pixels est floue.</summary>
    private static Vector2 Rond(Vector2 v) => new(MathF.Round(v.X), MathF.Round(v.Y));
}
