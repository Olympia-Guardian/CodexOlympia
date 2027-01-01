using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace CodexOlympia.Ui;

/// <summary>Ce qu'une zone a reçu : le clic gauche, le clic droit, et si le
/// curseur est dessus.</summary>
internal readonly record struct Geste(bool Clic, bool Dessus, bool Droit = false);

/// <summary>
/// Les pièces de la fenêtre, toutes bâties pareil : un bouton invisible à la
/// place dite prend le clic, puis on dessine par-dessus. Aucune ne retient rien
/// entre deux images.
/// </summary>
internal static class Pieces
{
    private static float E => Peinture.Echelle;

    /// <summary>Une zone cliquable à la place dite.</summary>
    public static Geste Zone(string id, Vector2 ou, Vector2 taille, bool actif = true)
    {
        ImGui.SetCursorScreenPos(ou);
        taille = new Vector2(MathF.Max(1f, taille.X), MathF.Max(1f, taille.Y));
        if (!actif)
        {
            ImGui.Dummy(taille);
            return new Geste(false, ImGui.IsItemHovered());
        }
        var clic = ImGui.InvisibleButton(id, taille);
        var dessus = ImGui.IsItemHovered();
        if (dessus) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        var droit = dessus && ImGui.IsMouseClicked(ImGuiMouseButton.Right);
        return new Geste(clic, dessus, droit);
    }

    /// <summary>Réserve la place de ce qui a été dessiné à la main, pour que la
    /// page sache où elle finit.</summary>
    public static void Reserver(Vector2 min, Vector2 max)
    {
        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(Vector2.Max(max - min, Vector2.One));
    }

    /// <summary>L'infobulle du dernier élément posé.</summary>
    public static void Infobulle(string texte)
    {
        if (texte.Length == 0 || !ImGui.IsItemHovered()) return;
        Bulle(texte);
    }

    public static void Bulle(string texte)
    {
        using var marge = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(11f, 8f) * E)
            .Push(ImGuiStyleVar.WindowMinSize, Vector2.One);
        using var bord = ImRaii.PushColor(ImGuiCol.PopupBg, Teintes.Puits);
        using var police = Polices.Avec(Police.Normal(13));
        ImGui.BeginTooltip();
        ImGui.PushTextWrapPos(300f * E);
        ImGui.TextUnformatted(texte);
        ImGui.PopTextWrapPos();
        ImGui.EndTooltip();
    }

    /// <summary>Le bouton principal, en bronze plein : un seul par écran, celui
    /// du geste du moment.</summary>
    public static bool BoutonOr(string id, string texte, Vector2 ou, Vector2 taille, int px = 14, bool actif = true)
    {
        var g = Zone(id, ou, taille, actif);
        var dl = ImGui.GetWindowDrawList();
        var fin = ou + taille;
        var chaud = Mouvement.Survol(id + "#survol", g.Dessus && actif);
        var fond = actif ? Teintes.Eclaircir(Teintes.Bronze, chaud * 0.14f) : Teintes.Alpha(Teintes.Bronze, 0.4f);
        Peinture.Plein(dl, ou, fin, fond, Teintes.RondTuile * E);
        Texte.Milieu(texte, ou, fin, Teintes.SurBronze, Police.Gras(px));
        return actif && g.Clic;
    }

    /// <summary>Le bouton secondaire : un contour de bronze.</summary>
    /// <remarks><paramref name="efface"/> : un geste qu'on ne met pas en
    /// avant, à côté d'un autre.</remarks>
    public static bool BoutonFantome(string id, string texte, Vector2 ou, Vector2 taille, int px = 14, bool actif = true,
        bool efface = false)
    {
        var g = Zone(id, ou, taille, actif);
        var dl = ImGui.GetWindowDrawList();
        var fin = ou + taille;
        var chaud = Mouvement.Survol(id + "#survol", g.Dessus && actif);
        if (chaud > 0f) Peinture.Plein(dl, ou, fin, Teintes.Alpha(Teintes.Bronze, chaud * 0.28f), Teintes.RondTuile * E);
        Peinture.Contour(dl, ou, fin, actif && !efface ? Teintes.Bronze : Teintes.Filet, Teintes.RondTuile * E);
        Texte.Milieu(texte, ou, fin, !actif ? Teintes.Discret : efface ? Teintes.Encre2 : Teintes.Encre, Police.Demi(px));
        return actif && g.Clic;
    }

    /// <summary>La largeur d'un bouton autour de son texte.</summary>
    public static float LargeurBouton(string texte, float marge, int px, bool gras = false)
        => Texte.Mesurer(texte, gras ? Police.Gras(px) : Police.Demi(px)).X + marge * 2f * E;

    /// <summary>Un lien : du texte en bronze clair, souligné sous le
    /// curseur.</summary>
    public static bool Lien(string id, string texte, Vector2 ou, Police p)
    {
        var t = Texte.Mesurer(texte, p);
        var g = Zone(id, ou, t);
        Texte.A(texte, ou, g.Dessus ? Teintes.Encre : Teintes.BronzeHaut, p);
        if (g.Dessus)
            Peinture.Trait(ImGui.GetWindowDrawList(), ou + new Vector2(0f, t.Y - 1f), ou + new Vector2(t.X, t.Y - 1f),
                Teintes.Encre);
        return g.Clic;
    }

    /// <summary>L'état en deux mots, dans la barre de titre (PLG-R41). Le point
    /// bat tant que quelque chose se fait. Rend la largeur prise.</summary>
    public static float Pastille(string texte, Vector2 ou, Vector4 teinte, bool bat = false)
    {
        var dl = ImGui.GetWindowDrawList();
        var p = Police.Demi(12);
        var t = Texte.Mesurer(texte, p);
        var rayon = 3.5f * E;
        var h = 24f * E;
        var l = 9f * E + rayon * 2f + 7f * E + t.X + 11f * E;
        var fin = ou + new Vector2(l, h);
        Peinture.Carte(dl, ou, fin, h * 0.5f);
        var a = bat ? 0.35f + 0.65f * Mouvement.Battement() : 1f;
        dl.AddCircleFilled(new Vector2(ou.X + 9f * E + rayon, ou.Y + h * 0.5f), rayon,
            Peinture.Col(Teintes.Alpha(teinte, a)), 16);
        Texte.A(texte, new Vector2(ou.X + 9f * E + rayon * 2f + 7f * E, ou.Y + (h - t.Y) * 0.5f), teinte, p);
        return l;
    }

    /// <summary>Une étiquette, un mot dans une gélule. Rend sa taille.</summary>
    public static Vector2 Puce(string texte, Vector2 ou, Vector4 fond, Vector4 encre, Vector4? bord = null)
    {
        var dl = ImGui.GetWindowDrawList();
        var p = Police.Gras(12);
        var t = Texte.Mesurer(texte, p);
        var taille = new Vector2(t.X + 18f * E, 22f * E);
        var fin = ou + taille;
        if (fond.W > 0f) Peinture.Plein(dl, ou, fin, fond, taille.Y * 0.5f);
        if (bord is { } b) Peinture.Contour(dl, ou, fin, b, taille.Y * 0.5f);
        Texte.Milieu(texte, ou, fin, encre, p);
        return taille;
    }

    /// <summary>Un choix qui s'allume : une gélule, pleine quand elle
    /// agit.</summary>
    public static bool Pilule(string id, string texte, Vector2 ou, bool actif)
    {
        var taille = new Vector2(LargeurPilule(texte), 30f * E);
        var g = Zone(id, ou, taille);
        var dl = ImGui.GetWindowDrawList();
        var chaud = Mouvement.Survol(id + "#survol", g.Dessus);
        var rond = taille.Y * 0.5f;
        var fond = actif ? Teintes.Eclaircir(Teintes.Onglet, chaud * 0.08f) : Teintes.Alpha(Teintes.Onglet, chaud * 0.5f);
        if (fond.W > 0f) Peinture.Plein(dl, ou, ou + taille, fond, rond);
        Peinture.Contour(dl, ou, ou + taille, actif ? Teintes.Bronze : Teintes.Filet, rond);
        Texte.Milieu(texte, ou, ou + taille, actif ? Teintes.SurOnglet : Teintes.Encre2,
            actif ? Police.Demi(13) : Police.Normal(13));
        return g.Clic;
    }

    public static float LargeurPilule(string texte) =>
        MathF.Ceiling(Texte.Mesurer(texte, Police.Demi(13)).X + 28f * E);

    /// <summary>L'interrupteur. Rend vrai quand on vient de le basculer.</summary>
    public static bool Interrupteur(string id, Vector2 ou, ref bool valeur, float large = 44f, float haut = 24f)
    {
        var taille = new Vector2(large, haut) * E;
        var g = Zone(id, ou, taille);
        DessinerInterrupteur(id, ou, taille, valeur);
        if (g.Clic) valeur = !valeur;
        return g.Clic;
    }

    public static void DessinerInterrupteur(string id, Vector2 ou, Vector2 taille, bool valeur)
    {
        var dl = ImGui.GetWindowDrawList();
        var glisse = Mouvement.Vers(id + "#glisse", valeur ? 1f : 0f, 16f);
        Peinture.Plein(dl, ou, ou + taille, Vector4.Lerp(Teintes.Piste, Teintes.Bronze, glisse), taille.Y * 0.5f);
        Peinture.Contour(dl, ou, ou + taille, Teintes.Filet, taille.Y * 0.5f);
        var rayon = taille.Y / 3f;
        var bord = taille.Y * 0.5f;
        dl.AddCircleFilled(new Vector2(ou.X + bord + (taille.X - bord * 2f) * glisse, ou.Y + taille.Y * 0.5f), rayon,
            Peinture.Col(Teintes.Encre), 24);
    }

    /// <summary>Un choix parmi quelques mots, côte à côte dans une même gélule.
    /// Rend le rang choisi à l'instant, ou moins un.</summary>
    public static int Segment(string id, Vector2 ou, IReadOnlyList<string> noms, int choisi,
        float haut, float marge, float rond, int px = 13, Vector4? bord = null)
    {
        var dl = ImGui.GetWindowDrawList();
        var h = haut * E;
        var x = ou.X;
        var rendu = -1;
        var fin = ou + new Vector2(LargeurSegment(noms, marge, px), h);
        if (bord is not null) Peinture.Plein(dl, ou, fin, Teintes.Puits, rond * E);
        for (var i = 0; i < noms.Count; i++)
        {
            var oui = i == choisi;
            var l = LargeurChoix(noms[i], marge, px);
            var min = new Vector2(x, ou.Y);
            var g = Zone($"{id}{i}", min, new Vector2(l, h));
            var coins = (i == 0 ? ImDrawFlags.RoundCornersLeft : 0) | (i == noms.Count - 1 ? ImDrawFlags.RoundCornersRight : 0);
            if (coins == 0) coins = ImDrawFlags.RoundCornersNone;
            var chaud = Mouvement.Survol($"{id}{i}#survol", g.Dessus && !oui);
            var fond = oui ? Teintes.Onglet : Teintes.Alpha(Teintes.Onglet, chaud * 0.5f);
            if (fond.W > 0f) Peinture.Plein(dl, min, min + new Vector2(l, h), fond, rond * E, coins);
            Texte.Milieu(noms[i], min, min + new Vector2(l, h), oui ? Teintes.SurOnglet : Teintes.Encre2,
                oui ? Police.Gras(px) : Police.Normal(px));
            if (g.Clic && !oui) rendu = i;
            x += l;
        }
        Peinture.Contour(dl, ou, fin, bord ?? Teintes.Filet, rond * E);
        return rendu;
    }

    public static float LargeurSegment(IReadOnlyList<string> noms, float marge, int px = 13)
    {
        var l = 0f;
        foreach (var n in noms) l += LargeurChoix(n, marge, px);
        return l;
    }

    /// <summary>Mesuré en gras, choisi ou non : le choix ne fait pas bouger les
    /// autres.</summary>
    private static float LargeurChoix(string nom, float marge, int px)
        => MathF.Ceiling(Texte.Mesurer(nom, Police.Gras(px)).X + marge * 2f * E);

    /// <summary>Un bouton de la barre de titre : un signe, et un fond sous le
    /// curseur.</summary>
    public static bool Signe(string id, Vector2 ou, float cote, string aide, Action<ImDrawListPtr, Vector2, Vector4> tracer)
    {
        var g = Zone(id, ou, new Vector2(cote));
        var dl = ImGui.GetWindowDrawList();
        if (g.Dessus) Peinture.Plein(dl, ou, ou + new Vector2(cote), Teintes.Onglet, Teintes.RondTuile * E);
        tracer(dl, ou + new Vector2(cote * 0.5f), g.Dessus ? Teintes.Encre : Teintes.Encre2);
        Infobulle(aide);
        return g.Clic;
    }
}
