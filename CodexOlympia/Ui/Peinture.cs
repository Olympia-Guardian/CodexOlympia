using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility;

namespace CodexOlympia.Ui;

/// <summary>
/// Le dessin à la main, dans la liste de tracé de la fenêtre.
///
/// ImGui ne sait pas dessiner une carte : on la dessine soi-même, puis on
/// avance le curseur de la même hauteur pour que la mise en page suive.
/// </summary>
internal static class Peinture
{
    public static float Echelle => ImGuiHelpers.GlobalScale;

    public static uint Col(Vector4 c) => ImGui.ColorConvertFloat4ToU32(c);

    public static void Plein(ImDrawListPtr dl, Vector2 min, Vector2 max, Vector4 c, float rond = 0f,
        ImDrawFlags coins = ImDrawFlags.RoundCornersAll)
        => dl.AddRectFilled(min, max, Col(c), rond, coins);

    /// <summary>Un contour tracé dans la boîte, comme l'ombre intérieure d'une
    /// page web : deux boîtes voisines ne se touchent pas.</summary>
    public static void Contour(ImDrawListPtr dl, Vector2 min, Vector2 max, Vector4 c, float rond = 0f,
        float epaisseur = 1f, ImDrawFlags coins = ImDrawFlags.RoundCornersAll)
        => dl.AddRect(min, max, Col(c), rond, coins, epaisseur);

    public static void Trait(ImDrawListPtr dl, Vector2 a, Vector2 b, Vector4 c, float epaisseur = 1f)
        => dl.AddLine(a, b, Col(c), epaisseur);

    /// <summary>Une séparation d'un pixel, posée droit sur sa ligne.</summary>
    public static void FiletBas(ImDrawListPtr dl, float x0, float x1, float y)
        => dl.AddRectFilled(new Vector2(x0, y), new Vector2(x1, y + 1f), Col(Teintes.Filet));

    public static void FiletDroit(ImDrawListPtr dl, float x, float y0, float y1)
        => dl.AddRectFilled(new Vector2(x, y0), new Vector2(x + 1f, y1), Col(Teintes.Filet));

    /// <summary>La carte de l'interface : un creux et son filet.</summary>
    public static void Carte(ImDrawListPtr dl, Vector2 min, Vector2 max, float rond,
        Vector4? fond = null, Vector4? bord = null)
    {
        Plein(dl, min, max, fond ?? Teintes.Puits, rond);
        Contour(dl, min, max, bord ?? Teintes.Filet, rond);
    }

    /// <summary>
    /// Le cadre de bronze de la fenêtre, clair en haut et sombre en bas.
    ///
    /// ImGui ne trace qu'une couleur à la fois : on trace en blanc, puis on
    /// recolore les sommets écrits, chacun selon sa hauteur.
    /// </summary>
    public static unsafe void Cadre(ImDrawListPtr dl, Vector2 min, Vector2 max, float rond, float epaisseur = 1f)
    {
        var debut = dl.VtxBuffer.Size;
        dl.AddRect(min, max, 0xFFFFFFFF, rond, ImDrawFlags.RoundCornersAll, epaisseur);
        var fin = dl.VtxBuffer.Size;
        var hauteur = MathF.Max(1f, max.Y - min.Y);
        var sommets = dl.VtxBuffer.Data;
        for (var i = debut; i < fin; i++)
        {
            var part = Math.Clamp((sommets[i].Pos.Y - min.Y) / hauteur, 0f, 1f);
            sommets[i].Col = (Col(Bronze(part)) & 0x00FFFFFF) | (sommets[i].Col & 0xFF000000);
        }
    }

    private static Vector4 Bronze(float part) =>
        part < 0.2f ? Vector4.Lerp(Teintes.BronzeHaut, Teintes.Bronze, part / 0.2f)
        : part < 0.65f ? Vector4.Lerp(Teintes.Bronze, Teintes.BronzeBas, (part - 0.2f) / 0.45f)
        : Vector4.Lerp(Teintes.BronzeBas, Teintes.Bronze, (part - 0.65f) / 0.35f);

    /// <summary>Un voile qui change d'épaisseur de gauche à droite, pour lire
    /// sur une image sans l'effacer.</summary>
    public static void VoileLarge(ImDrawListPtr dl, Vector2 min, Vector2 max, params ReadOnlySpan<(float Ou, float Force)> pas)
    {
        var l = max.X - min.X;
        for (var i = 0; i + 1 < pas.Length; i++)
        {
            var a = Col(Teintes.Alpha(Teintes.Voile, pas[i].Force));
            var b = Col(Teintes.Alpha(Teintes.Voile, pas[i + 1].Force));
            dl.AddRectFilledMultiColor(
                new Vector2(MathF.Round(min.X + l * pas[i].Ou), min.Y),
                new Vector2(MathF.Round(min.X + l * pas[i + 1].Ou), max.Y), a, b, b, a);
        }
    }

    /// <summary>Le même, de haut en bas.</summary>
    public static void VoileHaut(ImDrawListPtr dl, Vector2 min, Vector2 max, Vector4 teinte,
        params ReadOnlySpan<(float Ou, float Force)> pas)
    {
        var h = max.Y - min.Y;
        for (var i = 0; i + 1 < pas.Length; i++)
        {
            var a = Col(Teintes.Alpha(teinte, pas[i].Force));
            var b = Col(Teintes.Alpha(teinte, pas[i + 1].Force));
            dl.AddRectFilledMultiColor(
                new Vector2(min.X, MathF.Round(min.Y + h * pas[i].Ou)),
                new Vector2(max.X, MathF.Round(min.Y + h * pas[i + 1].Ou)), a, a, b, b);
        }
    }

    /// <summary>L'ombre rentrante du bord d'une image.</summary>
    public static void Vignette(ImDrawListPtr dl, Vector2 min, Vector2 max, float large, float force)
    {
        var plein = Col(Teintes.Alpha(Teintes.Voile, force));
        var rien = Col(Teintes.Alpha(Teintes.Voile, 0f));
        dl.AddRectFilledMultiColor(min, new Vector2(max.X, min.Y + large), plein, plein, rien, rien);
        dl.AddRectFilledMultiColor(new Vector2(min.X, max.Y - large), max, rien, rien, plein, plein);
        dl.AddRectFilledMultiColor(min, new Vector2(min.X + large, max.Y), plein, rien, rien, plein);
        dl.AddRectFilledMultiColor(new Vector2(max.X - large, min.Y), max, rien, plein, plein, rien);
    }

    /// <summary>La lueur autour de ce qui est choisi, en quelques contours de
    /// plus en plus larges et de plus en plus légers.</summary>
    public static void Lueur(ImDrawListPtr dl, Vector2 min, Vector2 max, float rond, Vector4 c, float force, float large)
    {
        const int Couches = 5;
        for (var i = 1; i <= Couches; i++)
        {
            var d = new Vector2(large * i / Couches);
            var a = force * (1f - (i - 1f) / Couches);
            Contour(dl, min - d, max + d, Teintes.Alpha(c, a), rond + d.X, large / Couches);
        }
    }

    /// <summary>Une image qui remplit sa boîte sans se déformer : on rogne ce
    /// qui dépasse, autour du point à garder (0 à 1 dans chaque sens).</summary>
    public static void ImageCouvrante(ImDrawListPtr dl, IDalamudTextureWrap image, Vector2 min, Vector2 max,
        Vector2 foyer, float rond = 0f, ImDrawFlags coins = ImDrawFlags.RoundCornersAll)
    {
        var boite = (max.X - min.X) / MathF.Max(1f, max.Y - min.Y);
        var source = image.Width / MathF.Max(1f, image.Height);
        var u0 = Vector2.Zero;
        var u1 = Vector2.One;
        if (source > boite)
        {
            var part = boite / source;
            u0.X = (1f - part) * foyer.X;
            u1.X = u0.X + part;
        }
        else if (source < boite)
        {
            var part = source / boite;
            u0.Y = (1f - part) * foyer.Y;
            u1.Y = u0.Y + part;
        }
        Image(dl, image, min, max, u0, u1, Vector4.One, rond, coins);
    }

    public static void Image(ImDrawListPtr dl, IDalamudTextureWrap image, Vector2 min, Vector2 max,
        Vector2 u0, Vector2 u1, Vector4 teinte, float rond = 0f, ImDrawFlags coins = ImDrawFlags.RoundCornersAll)
    {
        if (rond <= 0f) dl.AddImage(image.Handle, min, max, u0, u1, Col(teinte));
        else dl.AddImageRounded(image.Handle, min, max, u0, u1, Col(teinte), rond, coins);
    }

    /// <summary>Une image carrée tournée : son haut regarde vers
    /// <paramref name="sens"/>.</summary>
    public static void ImageTournee(ImDrawListPtr dl, IDalamudTextureWrap image, Vector2 centre, float cote, Vector2 sens)
    {
        var haut = Vector2.Normalize(sens) * cote * 0.5f;
        var droite = new Vector2(-haut.Y, haut.X);
        dl.AddImageQuad(image.Handle, centre + haut - droite, centre + haut + droite, centre - haut + droite,
            centre - haut - droite, Vector2.Zero, new Vector2(1f, 0f), Vector2.One, new Vector2(0f, 1f), 0xFFFFFFFF);
    }

    /// <summary>Une jauge : la piste, et ce qui est fait dessus. Dès qu'il y a
    /// quelque chose, il se voit.</summary>
    public static void Jauge(ImDrawListPtr dl, Vector2 min, float large, float haut, float part, Vector4 c)
    {
        var rond = haut * 0.5f;
        Plein(dl, min, min + new Vector2(large, haut), Teintes.Piste, rond);
        part = Math.Clamp(part, 0f, 1f);
        if (part <= 0f) return;
        Plein(dl, min, min + new Vector2(MathF.Max(haut, large * part), haut), c, rond);
    }

    /// <summary>La coche, dans une boîte de douze : aucune des polices ne l'a,
    /// et un signe tracé reste net à toutes les tailles.</summary>
    public static void Coche(ImDrawListPtr dl, Vector2 centre, float cote, Vector4 c)
    {
        var u = cote / 12f;
        var o = centre - new Vector2(cote * 0.5f);
        dl.PathLineTo(o + new Vector2(2f, 6.4f) * u);
        dl.PathLineTo(o + new Vector2(4.7f, 9.1f) * u);
        dl.PathLineTo(o + new Vector2(10f, 3.4f) * u);
        dl.PathStroke(Col(c), ImDrawFlags.None, 2f * u);
    }

    /// <summary>« C'est fait » : la coche sombre dans un rond vert.</summary>
    public static void RondFait(ImDrawListPtr dl, Vector2 centre, float cote)
    {
        dl.AddCircleFilled(centre, cote * 0.5f, Col(Teintes.Bien), 32);
        Coche(dl, centre, cote * 0.6f, Teintes.SurBronze);
    }

    public static void Croix(ImDrawListPtr dl, Vector2 centre, float cote, Vector4 c)
    {
        var d = cote / 3f;
        var e = 1.6f * Echelle;
        dl.AddLine(centre - new Vector2(d), centre + new Vector2(d), Col(c), e);
        dl.AddLine(centre + new Vector2(d, -d), centre + new Vector2(-d, d), Col(c), e);
    }

    /// <summary>Réduire : un trait en bas. Déplier : un chevron.</summary>
    public static void Moins(ImDrawListPtr dl, Vector2 centre, float cote, Vector4 c, bool deplier)
    {
        var d = cote / 3f;
        var e = 1.6f * Echelle;
        if (!deplier)
        {
            dl.AddLine(centre + new Vector2(-d, d * 0.75f), centre + new Vector2(d, d * 0.75f), Col(c), e);
            return;
        }
        dl.PathLineTo(centre + new Vector2(-d, -d * 0.45f));
        dl.PathLineTo(centre + new Vector2(0f, d * 0.55f));
        dl.PathLineTo(centre + new Vector2(d, -d * 0.45f));
        dl.PathStroke(Col(c), ImDrawFlags.None, e);
    }

    /// <summary>Un chemin en points ronds, du joueur à ce qu'il a
    /// choisi.</summary>
    public static void Pointilles(ImDrawListPtr dl, Vector2 a, Vector2 b, Vector4 c, float pas, float rayon)
    {
        var d = b - a;
        var l = d.Length();
        if (l < pas) return;
        var sens = d / l;
        for (var x = 0f; x <= l; x += pas) dl.AddCircleFilled(a + sens * x, rayon, Col(c), 8);
    }

    /// <summary>Une comète qui tourne : quelque chose se fait.</summary>
    public static void Comete(ImDrawListPtr dl, Vector2 centre, float rayon, float epaisseur, Vector4 c,
        double periodeMs = 1400)
    {
        var tete = Mouvement.Phase(periodeMs) * MathF.PI * 2f;
        var queue = tete - MathF.PI * 1.2f;
        const int Pas = 18;
        var precedent = centre + Sens(queue) * rayon;
        for (var i = 1; i <= Pas; i++)
        {
            var t = i / (float)Pas;
            var courant = centre + Sens(queue + (tete - queue) * t) * rayon;
            dl.AddLine(precedent, courant, Col(Teintes.Alpha(c, t * t)), epaisseur);
            precedent = courant;
        }
    }

    private static Vector2 Sens(float angle) => new(MathF.Cos(angle), MathF.Sin(angle));
}
