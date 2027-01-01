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
///
/// Une tournée en route prend sa place (PLG-R97) : l'arrêt où l'on est, ce qui y
/// reste, et le suivant.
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
    private Tournee? tournee;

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
        tournee = plugin.EnTournee is { Finie: false, PanneauFerme: false } t ? t : null;
        if (tournee is not null)
        {
            var images = (tournee.EnCours!.Prises.Count + ParLigne - 1) / ParLigne;
            Size = new Vector2(LargeAvecAller, HTitre + 14f + 2f * HRangee + 2f + (images > 0 ? images * 35f + 11f : 0f));
            return true;
        }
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

    public override void PreDraw() =>
        theme = Theme.Pousser(new Vector2(tournee is null ? Large : LargeAvecAller, HTitre));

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
        if (ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
        {
            if (tournee is null) plugin.OuvrirAutour();
            else plugin.OuvrirTournee();
        }
        var xMot = min.X + 11f * E;
        xMot += Texte.Titre(tournee is null ? Mots.PageAutour : Mots.PageTournee,
            new Vector2(xMot, min.Y + (h - Texte.Hauteur(Police.Titre(20))) * 0.5f), Teintes.Encre, 20);
        if (tournee is { Duree: > 0 } enRoute)
            Texte.A(Mots.EncoreTemps(enRoute.SecondesRestantes(plugin.Instant)),
                new Vector2(xMot + 8f * E, min.Y + (h - Texte.Hauteur(Police.Normal(13))) * 0.5f), Teintes.Encre2, Police.Normal(13));
        if (Pieces.Signe("##fermer", new Vector2(max.X - 33f * E, min.Y + (h - 28f * E) * 0.5f), 28f * E, Mots.Fermer,
                (l, centre, c) => Peinture.Croix(l, centre, 13f * E, c)))
        {
            // Fermer la tournée ne coupe pas le panneau des jours sans tournée.
            if (tournee is not null)
            {
                tournee.PanneauFerme = true;
            }
            else
            {
                plugin.Reglages.PetitPanneau = false;
                plugin.Enregistrer();
            }
        }

        var y = min.Y + h + 6f * E;
        if (tournee is { Finie: false } t0)
        {
            Arrets(dl, t0, new Vector2(min.X + 6f * E, y), max.X - 6f * E);
            Peinture.Cadre(dl, pos, fin, Teintes.RondFenetre * E, bord.X);
            return;
        }
        if (route is { } d)
        {
            var a = new Vector2(min.X + 6f * E, y);
            var b = new Vector2(max.X - 6f * E, y + HRangee * E);
            Peinture.Plein(dl, a, b, Teintes.Alpha(Teintes.Onglet, 0.6f), Teintes.RondTuile * E);
            LigneDeRoute(dl, d.Endroit, d.Nom, Mots.EnRoute, Teintes.BronzeHaut, a + new Vector2(5f * E), Aller(d.Endroit, d.Carte, d.Nom, a, b) - 8f * E);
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

    // ------------------------------------------------------------ la tournée

    /// <summary>Combien d'images tiennent sur une ligne, sous le nom de
    /// l'arrêt.</summary>
    private const int ParLigne = 9;

    private void Arrets(ImDrawListPtr dl, Tournee t, Vector2 ou, float droite)
    {
        var ici = t.EnCours!;
        var b = new Vector2(droite, ou.Y + HRangee * E);
        Peinture.Plein(dl, ou, b, Teintes.Alpha(Teintes.Onglet, 0.6f), Teintes.RondTuile * E);
        var enChemin = plugin.Trajet.Vers(ici.Endroit);
        // Sans l'autre plugin, la ligne pose le drapeau.
        var bout = Aller(ici.Endroit, ici.Carte, Plugin.NomDe(ici), ou, b, discret: true);
        if (!plugin.PeutMener(ici.Endroit)) Drapeau(ici, ou, new Vector2(bout, b.Y));
        var rang = enChemin ? Mots.EnRouteArret(t.Rang + 1, t.Arrets.Count) : Mots.ArretSeul(t.Rang + 1, t.Arrets.Count);
        Ligne(dl, ici, rang, enChemin ? Teintes.BronzeHaut : Teintes.Discret, ou + new Vector2(5f * E), bout - 8f * E);

        var y = b.Y;
        if (ici.Prises.Count > 0)
        {
            y += 7f * E;
            var x = ou.X + 49f * E;
            for (var i = 0; i < ici.Prises.Count; i++)
            {
                var c = ici.Prises[i];
                var a = new Vector2(x + i % ParLigne * 35f * E, y + i / ParLigne * 35f * E);
                var fait = t.EstPrise(c);
                Images.Poser(dl, c.Icone, a, 30f * E, fait ? 0.5f : 1f, 4f);
                Pieces.Zone($"##prise{i}", a, new Vector2(30f * E), false);
                Pieces.Infobulle(Mots.NomEtCondition(c));
                if (!fait && !c.Sure) Peinture.Contour(dl, a, a + new Vector2(30f * E), Teintes.Alerte, 4f * E, 1.5f * E);
                if (!fait) continue;
                var coche = a + new Vector2(19f * E);
                Peinture.Plein(dl, coche, coche + new Vector2(14f * E), Teintes.Bien, 3f * E);
                Peinture.Coche(dl, coche + new Vector2(7f * E), 10f * E, Teintes.SurBronze);
            }
            y += (ici.Prises.Count + ParLigne - 1) / ParLigne * 35f * E + 4f * E;
        }

        y += 2f * E;
        var fin = new Vector2(droite, y + HRangee * E);
        var suite = t.Ensuite;
        var mot = suite is null ? Mots.Finir : plugin.PeutMener(suite.Endroit) ? Mots.YAller : Mots.ArretSuivant;
        var taille = new Vector2(MathF.Max(68f * E, Pieces.LargeurBouton(mot, 12f, 12, true)), 28f * E);
        var coin = new Vector2(droite - taille.X - 6f * E, (y + fin.Y - taille.Y) * 0.5f);
        if (Pieces.BoutonOr("##ensuite", mot, coin, taille, 12)) plugin.ArretSuivant();
        if (suite is not null)
            Ligne(dl, suite, Mots.EnsuiteN(suite.Prises.Count == 0 ? string.Empty : Mots.Butin(suite)),
                Teintes.Discret, new Vector2(ou.X, y) + new Vector2(5f * E), coin.X - 8f * E);
    }

    private static void Drapeau(Arret a, Vector2 min, Vector2 max)
    {
        var g = Pieces.Zone("##drapeau-arret", min, max - min);
        Pieces.Infobulle(Mots.PoserLeDrapeau);
        if (g.Clic) Lieux.PoserDrapeau(a.Endroit.Territoire, a.Carte, a.Endroit.X, a.Endroit.Z);
    }

    /// <summary>Un arrêt : son symbole, son nom, où il en est, et la distance
    /// quand on est dans sa zone.</summary>
    private void Ligne(ImDrawListPtr dl, Arret a, string dessous, Vector4 teinte, Vector2 ou, float droite) =>
        LigneDeRoute(dl, a.Endroit, Plugin.NomDe(a), dessous, teinte, ou, droite);

    /// <summary>Le bouton au bout d'une ligne. Rend la place où le reste doit
    /// finir : le bord de la ligne, sans l'autre plugin.</summary>
    private float Aller(Endroit e, uint carte, string nom, Vector2 a, Vector2 b, bool discret = false)
    {
        if (!plugin.Trajet.Present || (discret && !plugin.PeutMener(e))) return b.X;
        var taille = new Vector2(68f, 28f) * E;
        var ou = new Vector2(b.X - taille.X - 6f * E, (a.Y + b.Y - taille.Y) * 0.5f);
        Fenetre.BoutonAller(plugin, $"##panneau-{e.Territoire}-{e.Id}", e, carte, nom, ou, taille, 12, discret);
        return ou.X;
    }

    /// <summary>Où l'on va : le nom, et la distance qui reste une fois dans la
    /// zone.</summary>
    private void LigneDeRoute(ImDrawListPtr dl, Endroit e, string nom, string dessous, Vector4 teinte, Vector2 ou, float droite)
    {
        var haut = (HRangee - 10f) * E;
        var cote = 34f * E;
        Images.Poser(dl, e.Marque, new Vector2(ou.X, ou.Y + (haut - cote) * 0.5f), cote);
        var x = ou.X + cote + 10f * E;
        var p1 = Police.Demi(14);
        var p2 = Police.Normal(12);
        var h1 = Texte.Hauteur(p1);
        var y = ou.Y + (haut - h1 - Texte.Hauteur(p2) + 3f * E) * 0.5f;
        var loin = plugin.DistanceDe(e) is { } m ? Fenetre.Metres(m) : string.Empty;
        var lLoin = Texte.ADroite(loin, new Vector2(droite, ou.Y + (haut - Texte.Hauteur(Police.Gras(13))) * 0.5f), Teintes.Encre, Police.Gras(13));
        Texte.Court(nom, new Vector2(x, y), droite - x - lLoin - 10f * E, Teintes.Encre, p1);
        Texte.Court(dessous, new Vector2(x, y + h1 - 3f * E), droite - x - lLoin - 10f * E, teinte, p2);
    }
}
