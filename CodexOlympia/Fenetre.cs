using System.Numerics;
using CodexOlympia.Ui;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace CodexOlympia;

/// <summary>
/// La fenêtre, au bronze du jeu et de l'application (PLG-R41).
///
/// Elle dessine tout elle-même, cadre et barre de titre compris : Dalamud ne lui
/// met pas de décor et ImGui pas de marge. Ce fichier tient le cadre, le rail et
/// l'état ; chaque page a le sien.
///
/// Rien ne part tant que le joueur n'a pas vu ce qui partira : c'est la seule
/// protection contre une lecture qui se tromperait.
/// </summary>
public sealed partial class Fenetre : Window, IDisposable
{
    private enum Page
    {
        Accueil,
        Autour,
        Tournee,
        Collections,
        Reglages,
    }

    private readonly Plugin plugin;

    private Page page;

    private IDisposable? theme;

    private static float E => Peinture.Echelle;

    private const float HTitre = 40f;
    private const float LRail = 86f;

    /// <summary>La largeur de la fenêtre réduite : de quoi lire le nom, l'état
    /// et les deux boutons, sans barrer l'écran.</summary>
    private const float LReduite = 400f;

    private static readonly WindowSizeConstraints Contraintes = new()
    {
        MinimumSize = new Vector2(780, 520),
        MaximumSize = new Vector2(2400, 1800),
    };

    /// <summary>Réduite à sa barre de titre (PLG-R41) : le corps ne se dessine
    /// plus, et la taille d'avant attend qu'on la redéplie.</summary>
    private bool reduite;
    private Vector2 tailleDepliee = new(960, 640);

    /// <summary>Les dessins qui restent avant de rendre la taille libre : une
    /// taille imposée ne vaut que le temps d'être posée, sinon le joueur ne
    /// pourrait plus redimensionner.</summary>
    private int tailleImposee;

    public Fenetre(Plugin plugin) : base(
        "Codex Olympia###codex-olympia-fenetre",
        ImGuiWindowFlags.NoTitleBar
        | ImGuiWindowFlags.NoScrollbar
        | ImGuiWindowFlags.NoScrollWithMouse
        | ImGuiWindowFlags.NoCollapse)
    {
        this.plugin = plugin;
        Horloge = () => plugin.Maintenant;
        Size = tailleDepliee;
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = Contraintes;
        // Les gadgets de Dalamud se poseraient sur notre barre de titre.
        AllowPinning = false;
        AllowClickthrough = false;
    }

    public void Dispose() { }

    // Chaque ouverture repart de là où est le joueur (PLG-R92).
    public override void OnOpen() => autourAilleurs = ZoneDuTrajet();

    // Réduite, la fenêtre descend à la hauteur de sa barre : la taille minimale
    // du thème la retiendrait sinon à 320 de haut.
    public override void PreDraw() => theme = Theme.Pousser(reduite ? new Vector2(LReduite, HTitre) : null);

    public override void PostDraw()
    {
        theme?.Dispose();
        theme = null;
        // La taille imposée a été posée : le joueur retrouve la main.
        if (tailleImposee > 0 && --tailleImposee == 0)
        {
            Size = null;
            SizeCondition = ImGuiCond.FirstUseEver;
        }
    }

    /// <summary>Réduit la fenêtre à sa barre, en retenant sa taille. Appelée
    /// pendant le dessin, qui seul connaît la taille réelle.</summary>
    private void Reduire()
    {
        if (reduite) return;
        tailleDepliee = ImGui.GetWindowSize() / E;
        reduite = true;
        var barre = new Vector2(LReduite, HTitre);
        // Seule la borne basse descend : la taille imposée fait le reste, et le
        // joueur ne peut plus redimensionner une barre.
        SizeConstraints = new WindowSizeConstraints { MinimumSize = barre, MaximumSize = Contraintes.MaximumSize };
        Flags |= ImGuiWindowFlags.NoResize;
        Imposer(barre);
    }

    /// <summary>Rend à la fenêtre réduite sa taille d'avant. Sans effet sur une
    /// fenêtre dépliée : /codex s'en sert pour ramener la fenêtre entière.</summary>
    public void Deplier()
    {
        if (!reduite) return;
        reduite = false;
        SizeConstraints = Contraintes;
        Flags &= ~ImGuiWindowFlags.NoResize;
        Imposer(tailleDepliee);
    }

    private void Imposer(Vector2 taille)
    {
        Size = taille;
        SizeCondition = ImGuiCond.Always;
        // Posée au dessin suivant, rendue libre après lui.
        tailleImposee = 2;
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
        BarreDeTitre(dl, min, max.X);
        if (!reduite)
        {
            var haut = min.Y + HTitre * E;
            if (AuDepart)
            {
                PageDepart(new Vector2(min.X, haut), max);
            }
            else
            {
                Rail(dl, new Vector2(min.X, haut), max.Y);
                var ou = new Vector2(min.X + LRail * E, haut);
                switch (page)
                {
                    case Page.Autour:
                        PageAutour(ou, max);
                        break;
                    case Page.Tournee:
                        PageTournee(ou, max);
                        break;
                    case Page.Collections:
                        PageCollections(ou, max);
                        break;
                    case Page.Reglages:
                        PageReglages(ou, max);
                        break;
                    default:
                        PageAccueil(ou, max);
                        break;
                }
            }
        }
        Peinture.Cadre(dl, pos, fin, Teintes.RondFenetre * E, bord.X);
    }

    private void BarreDeTitre(ImDrawListPtr dl, Vector2 min, float droite)
    {
        var h = HTitre * E;
        var fin = new Vector2(droite, min.Y + h);
        // Réduite, la barre est toute la fenêtre : ses quatre coins s'arrondissent.
        Peinture.Plein(dl, min, fin, Teintes.Bandeau, (Teintes.RondFenetre - 1f) * E,
            reduite ? ImDrawFlags.RoundCornersAll : ImDrawFlags.RoundCornersTop);
        if (!reduite) Peinture.FiletBas(dl, min.X, fin.X, fin.Y - 1f);

        // Sans barre de titre, ImGui ne déplace plus la fenêtre : on le fait.
        // Un double clic la réduit ou la redéplie, comme une fenêtre du système.
        // L'état se pose avant : sa croix prend la souris la première.
        var x = min.X + 12f * E;
        var livre = 24f * E;
        var xTitre = x + livre + 10f * E;
        var xEtat = xTitre + Texte.LargeurTitre("Codex Olympia", 22) + 10f * E;
        var route = EnRoute(new Vector2(xEtat, min.Y), fin.X - 74f * E, h);
        ImGui.SetCursorScreenPos(min);
        ImGui.InvisibleButton("##deplacer", new Vector2(MathF.Max(1f, fin.X - min.X - 74f * E), h));
        if (ImGui.IsItemActive())
        {
            var delta = ImGui.GetIO().MouseDelta;
            if (delta != Vector2.Zero) ImGui.SetWindowPos(ImGui.GetWindowPos() + delta, ImGuiCond.Always);
        }
        var basculer = ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);

        if (Images.Livre() is { } image)
        {
            var coin = new Vector2(x, min.Y + (h - livre) * 0.5f);
            Peinture.Image(dl, image, coin, coin + new Vector2(livre), Vector2.Zero, Vector2.One, Vector4.One);
        }
        Texte.Titre("Codex Olympia", new Vector2(xTitre, min.Y + (h - Texte.Hauteur(Police.Titre(22))) * 0.5f),
            Teintes.BronzeHaut, 22);
        if (!route)
        {
            var (mot, teinte, bat) = Etat();
            Pieces.Pastille(mot, new Vector2(xEtat, min.Y + (h - 24f * E) * 0.5f), teinte, bat);
        }

        var cote = 30f * E;
        var hautBouton = min.Y + (h - cote) * 0.5f;
        if (Pieces.Signe("##reduire", new Vector2(fin.X - 6f * E - 2f * cote - 2f * E, hautBouton), cote,
                reduite ? Mots.Deplier : Mots.Reduire,
                (l, centre, c) => Peinture.Moins(l, centre, 14f * E, c, reduite)))
            basculer = true;
        if (Pieces.Signe("##fermer", new Vector2(fin.X - 6f * E - cote, hautBouton), cote, Mots.Fermer,
                (l, centre, c) => Peinture.Croix(l, centre, 14f * E, c)))
            IsOpen = false;

        if (!basculer) return;
        if (reduite) Deplier();
        else Reduire();
    }

    /// <summary>L'état en deux mots, lisible sans entrer dans la fenêtre
    /// (PLG-R41).</summary>
    private (string Mot, Vector4 Teinte, bool Bat) Etat()
    {
        if (plugin.ContentId == 0) return (Mots.EtatPerso, Teintes.Discret, false);
        if (plugin.LectureEnCours) return (Mots.EtatLecture, Teintes.BronzeHaut, true);
        if (AuDepart) return (Mots.EtatEtape(EtapeDuDepart), Teintes.BronzeHaut, false);
        if (plugin.Jeton.Length == 0) return (Mots.EtatNonRelie, Teintes.Discret, false);
        if (plugin.EnvoiEnCours) return (Mots.EtatEnvoi, Teintes.BronzeHaut, true);
        if (plugin.Releves.Count == 0) return (Mots.EtatARegarder, Teintes.Discret, false);
        var neuf = Neuf;
        return neuf > 0 ? (Mots.EtatNeuf(neuf), Teintes.BronzeHaut, false) : (Mots.EtatAJour, Teintes.Bien, false);
    }

    /// <summary>Combien de choses attendent d'être envoyées.</summary>
    private int Neuf => plugin.Releves.Count == 0 ? 0 : plugin.Nouveautes().Sum(x => x.Ids.Count);

    private void Rail(ImDrawListPtr dl, Vector2 min, float bas)
    {
        var l = LRail * E;
        Peinture.Plein(dl, min, new Vector2(min.X + l, bas), Teintes.Bandeau, (Teintes.RondFenetre - 1f) * E,
            ImDrawFlags.RoundCornersBottomLeft);
        Peinture.FiletDroit(dl, min.X + l - 1f, min.Y, bas);

        var y = min.Y + 10f * E;
        y = Porte(dl, Page.Accueil, Images.Accueil, Mots.PageAccueil, min.X, y);
        y = Porte(dl, Page.Autour, Images.Autour, Mots.PageAutour, min.X, y);
        y = Porte(dl, Page.Tournee, Images.Tournee, Mots.PageTournee, min.X, y);
        y = Porte(dl, Page.Collections, Images.Collections, Mots.PageCollections, min.X, y);
        Porte(dl, Page.Reglages, Images.Reglages, Mots.PageReglages, min.X, y);
    }

    /// <summary>Une page dans le rail : son icône, et son nom dessous. Rend la
    /// hauteur où commence la suivante.</summary>
    private float Porte(ImDrawListPtr dl, Page laquelle, uint icone, string nom, float x, float y)
    {
        const float Ligne = 14f, Cote = 34f;
        var active = page == laquelle;
        var large = (LRail - 12f) * E;
        var police = active ? Police.Gras(12) : Police.Normal(12);
        var lignes = Couper(nom, large - 6f * E, police);
        var taille = new Vector2(large, (9f + Cote + 5f + Ligne * lignes.Count + 8f) * E);
        var ou = new Vector2(x + 6f * E, y);
        var fin = ou + taille;
        var g = Pieces.Zone($"##rail{(int)laquelle}", ou, taille);
        var chaud = Mouvement.Survol($"##rail{(int)laquelle}#survol", g.Dessus);
        if (active)
        {
            Peinture.Lueur(dl, ou, fin, 6f * E, Teintes.Bronze, 0.16f, 8f * E);
            Peinture.Carte(dl, ou, fin, 6f * E, Teintes.Fond, Teintes.Bronze);
        }
        Images.Poser(dl, icone, new Vector2(ou.X + (taille.X - Cote * E) * 0.5f, ou.Y + 9f * E), Cote * E,
            active ? 1f : 0.72f + 0.28f * chaud);
        var haut = ou.Y + (9f + Cote + 5f) * E;
        foreach (var t in lignes)
        {
            Texte.Milieu(t, new Vector2(ou.X, haut), new Vector2(fin.X, haut + Ligne * E),
                active ? Teintes.Encre : Vector4.Lerp(Teintes.Encre2, Teintes.Encre, chaud), police);
            haut += Ligne * E;
        }
        if (g.Clic) page = laquelle;
        return fin.Y + 6f * E;
    }

    /// <summary>Coupe un nom en lignes qui tiennent dans une largeur.</summary>
    private static List<string> Couper(string t, float largeur, Police p)
    {
        using var pose = Polices.Avec(p);
        var lignes = new List<string>();
        var ligne = string.Empty;
        foreach (var mot in t.Split(' '))
        {
            var essai = ligne.Length == 0 ? mot : ligne + " " + mot;
            if (ligne.Length > 0 && Texte.Mesurer(essai).X > largeur)
            {
                lignes.Add(ligne);
                ligne = mot;
            }
            else
            {
                ligne = essai;
            }
        }
        lignes.Add(ligne);
        return lignes;
    }

    // ------------------------------------------------- ce que les pages partagent

    /// <summary>L'image d'arrivée d'une zone, sous un voile à poser par-dessus.
    /// Sans elle, celle d'une zone connue.</summary>
    private void FondDeZone(ImDrawListPtr dl, Zone? zone, Vector2 min, Vector2 max, Vector2 foyer,
        float rond = 0f, ImDrawFlags coins = ImDrawFlags.RoundCornersAll)
    {
        Peinture.Plein(dl, min, max, Teintes.Puits, rond, coins);
        var image = Images.DuJeu(zone?.Image) ?? Images.DuJeu(plugin.Alentours.ImageParDefaut());
        if (image is not null) Peinture.ImageCouvrante(dl, image, min, max, foyer, rond, coins);
    }

    /// <summary>
    /// Le cadre d'une dialog : au milieu de la fenêtre, son titre et sa croix.
    /// Vrai quand elle est ouverte ; il reste alors à la remplir et à la fermer.
    ///
    /// Pas de fenêtre modale d'ImGui : elle voilerait tout le jeu, dans une
    /// couleur qui n'est pas la nôtre. Le voile est posé sur la fenêtre seule, et
    /// un clic dehors referme.
    /// </summary>
    private static bool CadreDeDialog(string id, string titre, Vector2 taille)
    {
        ImGui.SetNextWindowSize(taille, ImGuiCond.Always);
        ImGui.SetNextWindowPos(ImGui.GetWindowPos() + ImGui.GetWindowSize() * 0.5f, ImGuiCond.Always, new Vector2(0.5f));
        if (!ImGui.BeginPopup(id, ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoMove)) return false;
        if (ImGui.IsKeyPressed(ImGuiKey.Escape)) ImGui.CloseCurrentPopup();
        var dl = ImGui.GetWindowDrawList();
        var coin = ImGui.GetWindowPos();
        var fin = coin + ImGui.GetWindowSize();
        dl.PushClipRect(coin, fin, false);
        Peinture.Cadre(dl, coin, fin, Teintes.RondBloc * E, MathF.Max(1f, MathF.Floor(E)));
        dl.PopClipRect();
        using var police = Polices.Avec(Police.Corps);
        Texte.Titre(titre, ImGui.GetCursorScreenPos(), Teintes.Encre, 26);
        if (Pieces.Signe($"{id}-croix", new Vector2(fin.X - 42f * E, coin.Y + 12f * E), 30f * E,
                Mots.GalerieFermer, (l, centre, c) => Peinture.Croix(l, centre, 14f * E, c)))
            ImGui.CloseCurrentPopup();
        return true;
    }

    /// <summary>Une page qui n'a encore rien à montrer dit pourquoi, au
    /// milieu.</summary>
    private void Attente(Vector2 min, Vector2 max, string mot, bool tourne = false)
    {
        var dl = ImGui.GetWindowDrawList();
        var police = Police.Demi(15);
        var large = MathF.Min(420f * E, max.X - min.X - 40f * E);
        var h = Texte.HauteurRepliee(mot, large, police);
        var l = MathF.Min(large, Texte.Mesurer(mot, police).X);
        var ou = new Vector2((min.X + max.X - l) * 0.5f, (min.Y + max.Y - h) * 0.5f);
        Texte.Replie(mot, ou, large, Teintes.Encre2, police);
        if (tourne)
            Peinture.Comete(dl, new Vector2((min.X + max.X) * 0.5f, ou.Y - 34f * E), 14f * E, 3f * E, Teintes.BronzeHaut);
    }

    /// <summary>Ce que le plugin montre, tel que l'application le déclare
    /// (PLG-R63), ou rien tant que le catalogue n'est pas là.</summary>
    private IReadOnlyList<Rubrique> Rubriques =>
        (IReadOnlyList<Rubrique>?)plugin.Catalogue?.Rubriques ?? Array.Empty<Rubrique>();

    private Releve? ReleveDe(string cle) => plugin.Releves.FirstOrDefault(r => r.Cle == cle);

    /// <summary>« . », « .. », « ... » : une attente qui se voit, sans exiger
    /// du jeu un glyphe qu'il n'a peut-être pas.</summary>
    private static string Points() => new('.', 1 + (int)(ImGui.GetTime() * 3) % 3);

    private string Lisible(string cle) =>
        plugin.Catalogue?.Declaration(cle)?.Nom.ToLowerInvariant() ?? cle;

    /// <summary>
    /// Ce qu'une collection compte, et pour quel catalogue. <c>Lisibles</c> est
    /// ce que le plugin sait lire, le catalogue entier ou la portée déclarée :
    /// dire « 0 / 398 » à qui possède tout ce qui se lit serait faux. Les deux
    /// premiers nombres suivent la base du classement, les deux derniers
    /// comptent tout.
    /// </summary>
    private sealed record Compte(Catalogue? Cat, int Fait, int Lisibles, int FaitTout, int LisiblesTout)
    {
        public bool Fini => Lisibles > 0 && Fait >= Lisibles;

        public float Part => Lisibles > 0 ? Math.Clamp((float)Fait / Lisibles, 0f, 1f) : 0f;
    }

    /// <summary>Les comptes, par relevé : un relevé ne change pas, une lecture en
    /// produit un autre.</summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Releve, Compte> comptes = new();

    /// <summary>Le compte d'une collection lue, sur la base du classement comme
    /// Mon Codex (PLG-R66) ; le tout compris se lit au survol. Gardé d'une image
    /// sur l'autre : l'armoire compte trois mille cinq cents entrées.</summary>
    private Compte? Compter(string cle)
    {
        if (ReleveDe(cle) is not { Empeche: null } x) return null;
        var cat = plugin.Catalogue;
        if (comptes.TryGetValue(x, out var deja) && ReferenceEquals(deja.Cat, cat)) return deja;
        var portee = x.Limite == Limite.Capacite ? x.Portee : null;
        var toutFait = x.Trouves.Count;
        var toutLisible = portee?.Count ?? x.Total;
        int baseFait = toutFait, baseLisible = toutLisible;
        if (cat is not null && cat.HorsBase.ContainsKey(cle))
        {
            baseFait = x.Trouves.Count(id => cat.DansLaBase(cle, id));
            baseLisible = portee is not null
                ? portee.Count(id => cat.DansLaBase(cle, id))
                : cat.Ids.TryGetValue(cle, out var ids)
                    ? ids.Count(id => cat.DansLaBase(cle, id))
                    : toutLisible;
        }
        var neuf = new Compte(cat, baseFait, baseLisible, toutFait, toutLisible);
        comptes.AddOrUpdate(x, neuf);
        return neuf;
    }

    /// <summary>Le compte d'une rubrique : la somme de ce qui y a été lu, ou rien
    /// quand rien ne l'a été.</summary>
    private Compte? Compter(Rubrique r)
    {
        if (r.Comptees.Count == 1) return Compter(r.Comptees[0].Cle);
        Compte? somme = null;
        foreach (var c in r.Comptees)
            if (Compter(c.Cle) is { } un)
                somme = somme is null
                    ? un
                    : new Compte(un.Cat, somme.Fait + un.Fait, somme.Lisibles + un.Lisibles,
                        somme.FaitTout + un.FaitTout, somme.LisiblesTout + un.LisiblesTout);
        return somme;
    }

    /// <summary>Ce qu'une rubrique n'a pas la place de dire : le détail de ses
    /// collections, le tout compris quand la base en écarte quelque chose
    /// (PLG-R66), et ce qui empêche d'en lire une.</summary>
    private string Aide(Rubrique r)
    {
        var lignes = new List<string> { r.Nom };
        foreach (var c in r.Comptees)
        {
            var releve = ReleveDe(c.Cle);
            var debut = r.Comptees.Count > 1 ? c.NomBref + " : " : string.Empty;
            if (Compter(c.Cle) is { } n)
            {
                if (r.Comptees.Count > 1) lignes.Add(debut + Mots.GalerieCompte(n.Fait, n.Lisibles));
                else if (n.FaitTout != n.Fait || n.LisiblesTout != n.Lisibles)
                    lignes.Add(Mots.ToutCompris(n.FaitTout, n.LisiblesTout));
                // Une lecture en retard se dit : elle se rattrape toute seule.
                if (releve is { Limite: Limite.Capacite, NonLues: > 0 }) lignes.Add(Mots.PasEncoreLues(releve.NonLues));
                if (releve?.Note is { } note) lignes.Add(note);
            }
            else if (releve?.Empeche is { } pourquoi)
            {
                lignes.Add(debut + pourquoi);
            }
            if (c.AOuvrir && releve is { Empeche: null } && plugin.LueA(c.Cle) is > 0 and var quand)
                lignes.Add(debut + Mots.LuIlYA(quand));
        }
        return string.Join("\n", lignes);
    }

    /// <summary>Ouvre l'accueil, qui dit ce qui vient de partir.</summary>
    public void AllerAccueil() => page = Page.Accueil;

    /// <summary>Ouvre la page des collections sur une entrée du
    /// catalogue.</summary>
    public void Montrer(string cle, uint numero)
    {
        page = Page.Collections;
        Choisir(cle);
        galerieRecherche = string.Empty;
        if (plugin.Tables.TryGetValue(cle, out var entrees))
            galerieChoisi = entrees.FirstOrDefault(e => plugin.NumeroCatalogue(cle, e.Id) == numero)?.Id ?? 0;
        galerieViser = true;
    }
}
