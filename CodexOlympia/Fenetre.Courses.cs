using System.Numerics;
using CodexOlympia.Ui;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace CodexOlympia;

/// <summary>
/// Les courses (PLG-R98) : ce qu'il faut acheter, récolter ou chercher au
/// comptoir pour les recettes qui manquent, avec le moins d'arrêts possible. Ce
/// que le joueur a déjà dans ses sacs est décompté.
/// </summary>
public sealed partial class Fenetre
{
    private const string DialogExtensions = "###courses-extension";

    /// <summary>Le métier, vide pour tous ; l'extension, rien pour toutes.</summary>
    private string coursesMetier = string.Empty;
    private int? coursesExtension;

    /// <summary>Une liste venue d'un succès : quelles recettes, et combien de
    /// fois. Elle remplace le choix du métier et de l'extension.</summary>
    private sealed record Commande(string Titre, IReadOnlyDictionary<uint, int> Fois, Func<uint, bool> Fabriquer);

    private Commande? commande;

    private Provenance coursesRayon;
    private string coursesChez = string.Empty;
    private double copieeA = double.MinValue;

    /// <summary>Ce que la tournée de récolte doit rapporter.</summary>
    private IReadOnlyList<Article> aRecolter = [];

    private (string Metier, int? Extension, Commande? Commande, bool Tout, int Manques, int Sacs) coursesPour;
    private Courses? courses;

    private void OuvrirCourses(string metier, int? extension, Commande? pour = null)
    {
        volet = Volet.Courses;
        (coursesMetier, coursesExtension, commande) = (metier, extension, pour);
        coursesRayon = Provenance.Marchand;
        coursesChez = string.Empty;
    }

    private Courses ListeDeCourses()
    {
        var tout = plugin.Reglages.CoursesToutFabriquer;
        var sacs = plugin.Sacs();
        IEnumerable<string> metiers = coursesMetier.Length > 0 ? [coursesMetier] : Atelier.Metiers;
        // Demandé d'abord : c'est ce qui met la version à jour.
        var manquantes = commande is null ? metiers.Select(c => (Cle: c, Ids: plugin.ManquantesDe(c) ?? [])).ToList() : [];
        var cle = (coursesMetier, coursesExtension, commande, tout, plugin.VersionDesManques, plugin.VersionDesSacs);
        if (courses is not null && cle == coursesPour) return courses;
        coursesPour = cle;
        if (commande is { } c) return courses = plugin.Atelier.Faire(c.Fois, c.Fabriquer, sacs);
        var fois = manquantes.SelectMany(m => m.Ids.Where(id => coursesExtension is null || plugin.ExtensionDe(m.Cle, id) == coursesExtension))
            .ToDictionary(id => id, _ => 1);
        return courses = plugin.Atelier.Faire(fois, _ => tout, sacs);
    }

    private static int AEncore(Article a, IReadOnlyDictionary<uint, int> sacs) =>
        Math.Max(0, a.Nombre - sacs.GetValueOrDefault(a.Matiere.Id));

    private static double PrixDe(Rayon r, IReadOnlyDictionary<uint, int> sacs) =>
        r.Articles.Sum(a => (double)a.Matiere.Prix * AEncore(a, sacs));

    private void PageCourses(Vector2 min, Vector2 max)
    {
        CorpsDesCourses(min, max, out var voile);
        if (voile) Voiler(min - new Vector2(LRail * E, 0f), max);
    }

    /// <summary>La page elle-même. <paramref name="voile"/> dit que le choix de
    /// l'extension est ouvert par-dessus.</summary>
    private void CorpsDesCourses(Vector2 min, Vector2 max, out bool voile)
    {
        var dl = ImGui.GetWindowDrawList();
        var liste = ListeDeCourses();
        var sacs = plugin.Sacs();

        var finBandeau = new Vector2(max.X, min.Y + 78f * E);
        BandeauDesCourses(dl, min, finBandeau, liste, sacs, out voile);
        var hautCorps = finBandeau.Y;
        if (commande is null)
        {
            hautCorps += 54f * E;
            ChoixDesCourses(dl, new Vector2(min.X, finBandeau.Y), new Vector2(max.X, hautCorps));
        }
        if (liste.Rayons.Count == 0)
        {
            Attente(new Vector2(min.X, hautCorps), max, PourquoiPasDeCourses());
            return;
        }

        // Le rayon regardé peut s'être vidé : on retombe sur le premier.
        var rayon = liste.Rayons.FirstOrDefault(r => r.Source == coursesRayon && (r.Chez is null || r.Chez.Endroit.Id == coursesChez))
                    ?? liste.Rayons.FirstOrDefault(r => r.Source == coursesRayon) ?? liste.Rayons[0];
        (coursesRayon, coursesChez) = (rayon.Source, rayon.Chez?.Endroit.Id ?? string.Empty);

        var lListe = 292f * E;
        ListeDesRayons(dl, new Vector2(min.X, hautCorps), new Vector2(min.X + lListe, max.Y), liste, rayon, sacs);
        Peinture.FiletDroit(dl, min.X + lListe - 1f, hautCorps, max.Y);
        UnRayon(dl, new Vector2(min.X + lListe, hautCorps), max, liste, rayon, sacs);
    }

    private string PourquoiPasDeCourses() =>
        commande is null && coursesMetier.Length > 0 && plugin.ManquantesDe(coursesMetier) is null
            ? PourquoiPasLu(coursesMetier) : Mots.RienAAcheter;

    private void BandeauDesCourses(ImDrawListPtr dl, Vector2 min, Vector2 max, Courses liste, IReadOnlyDictionary<uint, int> sacs, out bool voile)
    {
        voile = false;
        var gils = Mots.Gils(liste.Rayons.Where(r => r.Source == Provenance.Marchand).Sum(r => PrixDe(r, sacs)));
        var titre = commande?.Titre ?? (coursesExtension is { } choisie ? NomDExtension(choisie)
            : coursesMetier.Length > 0 ? Mots.CoursesDe(coursesMetier) : Mots.LesCourses);
        var retour = commande is null ? Mots.ChangerDeTournee : Mots.RevenirAuxSucces;
        var milieu = (min.Y + max.Y) * 0.5f;
        var pMot = Police.Normal(14);
        var lGils = Texte.LargeurTitre(gils, 28);
        var lMot = Texte.Mesurer(Mots.ChezLesMarchands, pMot).X + 12f * E;
        var boutons = Pieces.LargeurBouton(retour, 12f, 13) + 16f * E
                      + (commande is null ? Pieces.LargeurBouton(Mots.ParExtension, 12f, 13) + 8f * E : 0f);
        // Trop étroit : le nombre de gils se suffit.
        var avecMot = Texte.LargeurTitre(titre, 36) + boutons + lGils + lMot + 60f * E <= max.X - min.X;
        var zone = coursesExtension is { } e ? VuesDExtension[e] : VuesDExtension[ExtensionChoisie()];
        var bout = Bandeau(dl, min, max, zone, titre, boutons + lGils + (avecMot ? lMot : 0f) + 24f * E) + 16f * E;
        if (BoutonDeBandeau(dl, "##changer", retour, bout, milieu)) volet = commande is null ? Volet.Choix : Volet.Succes;
        if (commande is null)
        {
            bout += Pieces.LargeurBouton(retour, 12f, 13) + 8f * E;
            if (BoutonDeBandeau(dl, "##extension", Mots.ParExtension, bout, milieu)) ImGui.OpenPopup(DialogExtensions);
            voile = DialogDesExtensions();
        }
        var x = max.X - 18f * E - lGils;
        Texte.Titre(gils, new Vector2(x, milieu - Texte.Hauteur(Police.Titre(28)) * 0.5f), Teintes.Encre, 28);
        if (avecMot) Texte.ADroite(Mots.ChezLesMarchands, new Vector2(x - 12f * E, milieu - Texte.Hauteur(pMot) * 0.5f), Teintes.Encre, pMot);
    }

    /// <summary>Le choix de l'extension dont on prépare les recettes. Vrai tant
    /// qu'il est ouvert.</summary>
    private bool DialogDesExtensions()
    {
        const float H = 36f, Ecart = 6f;
        var noms = new List<(int? Extension, string Nom)> { (null, Mots.ToutesLesExtensions) };
        for (var i = VuesDExtension.Length - 1; i >= 0; i--) noms.Add((i, NomDExtension(i)));
        using var marge = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(20f, 18f) * E);
        if (!CadreDeDialog(DialogExtensions, Mots.ParExtension, new Vector2(320f, 64f + noms.Count * (H + Ecart) + 12f) * E)) return false;
        var coin = ImGui.GetWindowPos() + new Vector2(20f, 60f) * E;
        var dl = ImGui.GetWindowDrawList();
        foreach (var (extension, nom) in noms)
        {
            var taille = new Vector2(280f, H) * E;
            var oui = extension == coursesExtension;
            var id = $"##ext{extension ?? -1}";
            var g = Pieces.Zone(id, coin, taille);
            var chaud = Mouvement.Survol(id + "#survol", g.Dessus && !oui);
            Peinture.Plein(dl, coin, coin + taille, oui ? Teintes.Onglet : Teintes.Alpha(Teintes.Onglet, chaud * 0.5f), Teintes.RondTuile * E);
            Peinture.Contour(dl, coin, coin + taille, oui ? Teintes.Bronze : Teintes.Filet, Teintes.RondTuile * E);
            var p = oui ? Police.Demi(14) : Police.Normal(14);
            Texte.A(nom, new Vector2(coin.X + 12f * E, coin.Y + (taille.Y - Texte.Hauteur(p)) * 0.5f), oui ? Teintes.SurOnglet : Teintes.Encre2, p);
            if (g.Clic)
            {
                coursesExtension = extension;
                ImGui.CloseCurrentPopup();
            }
            coin.Y += (H + Ecart) * E;
        }
        ImGui.EndPopup();
        return true;
    }

    /// <summary>Un métier dans une rangée : son icône, et le reste quand il y a la
    /// place. Rend sa largeur.</summary>
    private static float OngletDeMetier(
        ImDrawListPtr dl, string id, uint icone, string nom, string nombre, Vector2 ou, float haut, bool choisi, out bool clic)
    {
        var l = LargeurDOnglet(icone, nom, nombre, haut);
        var fin = ou + new Vector2(l, haut);
        var g = Pieces.Zone(id, ou, fin - ou);
        clic = g.Clic && !choisi;
        var chaud = Mouvement.Survol(id + "#survol", g.Dessus && !choisi);
        Peinture.Plein(dl, ou, fin, choisi ? Teintes.Onglet : Vector4.Lerp(Teintes.Puits, Teintes.Onglet, chaud * 0.5f), Teintes.RondTuile * E);
        Peinture.Contour(dl, ou, fin, choisi ? Teintes.Bronze : Teintes.Filet, Teintes.RondTuile * E);
        var milieu = (ou.Y + fin.Y) * 0.5f;
        var x = ou.X + (icone == 0 ? 10f : 5f) * E;
        if (icone != 0)
        {
            var cote = haut - 10f * E;
            Images.Poser(dl, icone, new Vector2(x, milieu - cote * 0.5f), cote, 1f, 3f);
            x += cote + 7f * E;
        }
        var p = Police.Demi(14);
        if (nom.Length > 0) x += Texte.Ligne(nom, new Vector2(x, milieu - Texte.Hauteur(p) * 0.5f), Teintes.Encre, p) + 7f * E;
        if (nombre.Length > 0) Texte.A(nombre, new Vector2(x, milieu - Texte.Hauteur(Police.Gras(14)) * 0.5f), Teintes.BronzeHaut, Police.Gras(14));
        return l;
    }

    private static float LargeurDOnglet(uint icone, string nom, string nombre, float haut)
    {
        var l = icone == 0 ? 20f * E : haut;
        if (nom.Length > 0) l += Texte.Mesurer(nom, Police.Demi(14)).X + (icone == 0 ? 0f : 7f * E);
        if (nombre.Length > 0) l += Texte.Mesurer(nombre, Police.Gras(14)).X + 7f * E;
        return l;
    }

    private void ChoixDesCourses(ImDrawListPtr dl, Vector2 min, Vector2 max)
    {
        Peinture.Plein(dl, min, max, Teintes.Bandeau);
        Peinture.FiletBas(dl, min.X, max.X, max.Y - 1f);
        var milieu = (min.Y + max.Y) * 0.5f;
        var r = plugin.Reglages;
        string[] manieres = [Mots.ToutFabriquer, Mots.AcheterLesComposants];
        var xSegment = max.X - 14f * E - Pieces.LargeurSegment(manieres, 14f, 14);
        var maniere = Pieces.Segment("##maniere", new Vector2(xSegment, milieu - 17f * E), manieres, r.CoursesToutFabriquer ? 0 : 1,
            34f, 14f, 17f, 14, Teintes.Bronze);
        if (maniere >= 0)
        {
            r.CoursesToutFabriquer = maniere == 0;
            plugin.Enregistrer();
        }

        var h = 34f * E;
        var ecart = 5f * E;
        var x = min.X + 14f * E;
        var nomme = coursesMetier.Length == 0
                    || x + LargeurDOnglet(0, Mots.Tous, string.Empty, h) + Atelier.Metiers.Count * (h + ecart)
                         + LargeurDOnglet(1, Mots.NomMetier(coursesMetier), string.Empty, h) - h <= xSegment - 12f * E;
        foreach (var cle in Atelier.Metiers.Prepend(string.Empty))
        {
            var choisi = cle == coursesMetier;
            var nom = cle.Length == 0 ? Mots.Tous : choisi && nomme ? Mots.NomMetier(cle) : string.Empty;
            x += OngletDeMetier(dl, $"##courses-{cle}", cle.Length == 0 ? 0 : Images.Metier(cle), nom, string.Empty,
                new Vector2(x, milieu - h * 0.5f), h, choisi, out var clic) + ecart;
            if (nom.Length == 0) Pieces.Infobulle(Mots.NomMetier(cle));
            if (!clic) continue;
            coursesMetier = cle;
            coursesChez = string.Empty;
        }
    }

    private static uint IconeDeRayon(Provenance p) => p switch
    {
        Provenance.Marchand => Images.Marchand,
        Provenance.Comptoir => Images.Comptoir,
        Provenance.Recolte => Images.Botaniste,
        _ => Images.Cristal,
    };

    /// <summary>Les quatre façons de trouver, puis les marchands.</summary>
    private void ListeDesRayons(ImDrawListPtr dl, Vector2 min, Vector2 max, Courses liste, Rayon choisi, IReadOnlyDictionary<uint, int> sacs)
    {
        const float H = 52f, Ecart = 6f;
        var x = min.X + 14f * E;
        var l = max.X - min.X - 28f * E;
        var y = min.Y + 12f * E;
        var lTuile = MathF.Floor((l - Ecart * E) * 0.5f);
        Provenance[] sources = [Provenance.Marchand, Provenance.Comptoir, Provenance.Recolte, Provenance.Cristal];
        for (var i = 0; i < sources.Length; i++)
        {
            var s = sources[i];
            var a = new Vector2(x + i % 2 * (lTuile + Ecart * E), y + i / 2 * (H + Ecart) * E);
            var b = a + new Vector2(lTuile, H * E);
            var n = liste.Articles(s);
            var oui = s == choisi.Source;
            var g = Pieces.Zone($"##rayon{i}", a, b - a, n > 0);
            var chaud = Mouvement.Survol($"##rayon{i}#survol", g.Dessus && !oui && n > 0);
            Peinture.Plein(dl, a, b, oui ? Teintes.Onglet : Vector4.Lerp(Teintes.Puits, Teintes.Onglet, chaud * 0.5f), Teintes.RondTuile * E);
            Peinture.Contour(dl, a, b, oui ? Teintes.Bronze : Teintes.Filet, Teintes.RondTuile * E);
            Images.Poser(dl, IconeDeRayon(s), new Vector2(a.X + 8f * E, a.Y + 10f * E), 32f * E, n > 0 ? 1f : 0.45f, 4f);
            var pNombre = Police.Gras(15);
            var pNom = Police.Normal(13);
            var h1 = Texte.Hauteur(pNombre);
            var haut = (a.Y + b.Y - h1 - Texte.Hauteur(pNom) + 2f * E) * 0.5f;
            Texte.A(Mots.Nb(n), new Vector2(a.X + 48f * E, haut), n > 0 ? Teintes.Encre : Teintes.Discret, pNombre);
            Texte.Court(Mots.NomRayon(s), new Vector2(a.X + 48f * E, haut + h1 - 2f * E), lTuile - 54f * E, Teintes.Encre2, pNom);
            if (g.Clic && !oui) (coursesRayon, coursesChez) = (s, string.Empty);
        }
        y += 2f * (H + Ecart) * E + 8f * E;

        var marchands = liste.Rayons.Where(r => r.Source == Provenance.Marchand).ToList();
        if (marchands.Count == 0) return;
        Texte.Titre(Mots.NArrets(marchands.Count), new Vector2(x, y), Teintes.Encre, 18);
        y += Texte.Hauteur(Police.Titre(18)) + 5f * E;
        ImGui.SetCursorScreenPos(new Vector2(min.X, y));
        using var corps = ImRaii.Child("##marchands", new Vector2(max.X - min.X - 1f, max.Y - y));
        if (!corps) return;
        var ici = ImGui.GetWindowDrawList();
        var ou = ImGui.GetCursorScreenPos();
        y = ou.Y;
        foreach (var r in marchands)
        {
            var a = new Vector2(x, y);
            var b = a + new Vector2(l, 46f * E);
            var id = $"##chez-{r.Chez!.Endroit.Id}";
            var oui = ReferenceEquals(r, choisi);
            var g = Pieces.Zone(id, a, b - a);
            y = b.Y + 5f * E;
            if (!ImGui.IsRectVisible(a, b)) continue;
            var chaud = Mouvement.Survol(id + "#survol", g.Dessus && !oui);
            Peinture.Plein(ici, a, b, oui ? Teintes.Onglet : Vector4.Lerp(Teintes.Puits, Teintes.Onglet, chaud * 0.5f), Teintes.RondTuile * E);
            Peinture.Contour(ici, a, b, oui ? Teintes.Bronze : Teintes.Filet, Teintes.RondTuile * E);
            Images.Poser(ici, Images.Marchand, new Vector2(a.X + 10f * E, a.Y + 8f * E), 30f * E);
            var encore = r.Articles.Count(x => AEncore(x, sacs) > 0);
            var milieu = (a.Y + b.Y) * 0.5f;
            var bout = b.X - 10f * E;
            if (encore == 0)
            {
                Peinture.Coche(ici, new Vector2(bout - 7f * E, milieu), 14f * E, Teintes.Bien);
                bout -= 20f * E;
            }
            else
            {
                bout -= Texte.ADroite(Mots.Nb(encore), new Vector2(bout, milieu - Texte.Hauteur(Police.Gras(14)) * 0.5f), Teintes.BronzeHaut, Police.Gras(14)) + 8f * E;
            }
            DeuxLignes(r.Chez.Endroit.Nom, ZoneDuMarchand(r.Chez), new Vector2(a.X + 50f * E, milieu), bout);
            if (g.Clic && !oui) (coursesRayon, coursesChez) = (Provenance.Marchand, r.Chez.Endroit.Id);
        }
        Pieces.Reserver(new Vector2(x, y), new Vector2(x + l, y + 5f * E));
    }

    /// <summary>Un nom et une précision dessous, centrés sur une
    /// hauteur.</summary>
    private static void DeuxLignes(string nom, string dessous, Vector2 ou, float droite, Vector4? teinte = null)
    {
        var p1 = Police.Demi(14);
        var p2 = Police.Normal(13);
        var h1 = Texte.Hauteur(p1);
        var h2 = dessous.Length == 0 ? 0f : Texte.Hauteur(p2) - 2f * E;
        var y = ou.Y - (h1 + h2) * 0.5f;
        Texte.Court(nom, new Vector2(ou.X, y), droite - ou.X, Teintes.Encre, p1);
        if (h2 > 0f) Texte.Court(dessous, new Vector2(ou.X, y + h1 - 2f * E), droite - ou.X, teinte ?? Teintes.Discret, p2);
    }

    private string ZoneDuMarchand(Lieux.Marchand m) =>
        plugin.Alentours.ZoneDe(m.Endroit.Territoire, m.Carte)?.Nom ?? string.Empty;

    /// <summary>Un rayon ouvert : où c'est, le geste qui va avec, et ses
    /// articles.</summary>
    private void UnRayon(ImDrawListPtr dl, Vector2 min, Vector2 max, Courses liste, Rayon r, IReadOnlyDictionary<uint, int> sacs)
    {
        var x = min.X + 16f * E;
        var droite = max.X - 16f * E;
        var hautBouton = new Vector2(droite, min.Y + 12f * E);
        var encore = r.Articles.Where(a => AEncore(a, sacs) > 0).ToList();
        var lBouton = 0f;
        switch (r.Source)
        {
            case Provenance.Marchand when r.Chez is { } chez:
            {
                var mener = plugin.PeutMener(chez.Endroit);
                lBouton = MathF.Max(78f * E, Pieces.LargeurBouton(mener ? Mots.SArreter : Mots.PoserLeDrapeau, 16f, 14, true));
                var taille = new Vector2(lBouton, 36f * E);
                var ou = hautBouton - new Vector2(lBouton, 0f);
                if (mener) BoutonAller(plugin, "##courses", chez.Endroit, chez.Carte, chez.Endroit.Nom, ou, taille);
                else if (Pieces.BoutonOr("##courses-drapeau", Mots.PoserLeDrapeau, ou, taille))
                    Lieux.PoserDrapeau(chez.Endroit.Territoire, chez.Carte, chez.Endroit.X, chez.Endroit.Z);
                break;
            }
            case Provenance.Comptoir:
            {
                var copiee = plugin.Instant - copieeA < 2;
                lBouton = MathF.Max(Pieces.LargeurBouton(Mots.CopierLaListe, 16f, 14, true), Pieces.LargeurBouton(Mots.Copiee, 16f, 14, true));
                if (Pieces.BoutonOr("##copier", copiee ? Mots.Copiee : Mots.CopierLaListe, hautBouton - new Vector2(lBouton, 0f),
                        new Vector2(lBouton, 36f * E), actif: encore.Count > 0))
                {
                    ImGui.SetClipboardText(string.Join("\n", encore.Select(a => $"{a.Matiere.Nom} x {AEncore(a, sacs)}")));
                    copieeA = plugin.Instant;
                }
                break;
            }
            case Provenance.Recolte:
                lBouton = Pieces.LargeurBouton(Mots.EnFaireUneTournee, 16f, 14, true);
                if (Pieces.BoutonOr("##en-tournee", Mots.EnFaireUneTournee, hautBouton - new Vector2(lBouton, 0f), new Vector2(lBouton, 36f * E),
                        actif: encore.Count > 0))
                {
                    aRecolter = encore;
                    VoirLaTournee(new Visee(Cible.Courses));
                }
                break;
        }

        var place = droite - x - (lBouton > 0f ? lBouton + 12f * E : 0f);
        var hTitre = Texte.Hauteur(Police.Titre(22));
        Texte.TitreCourt(r.Chez?.Endroit.Nom ?? Mots.TitreRayon(r.Source), new Vector2(x, min.Y + 9f * E), place, Teintes.Encre, 22);
        var sous = r.Chez is { } m
            ? string.Join(", ", new[] { ZoneDuMarchand(m), Mots.Gils(PrixDe(r, sacs)) }.Where(t => t.Length > 0))
            : Mots.IngredientsPour(r.Articles.Count, liste.Recettes);
        Texte.Court(sous, new Vector2(x, min.Y + 7f * E + hTitre), place, Teintes.Encre2, Police.Normal(13));

        var haut = min.Y + 58f * E;
        ImGui.SetCursorScreenPos(new Vector2(min.X, haut));
        using var corps = ImRaii.Child($"##articles-{r.Source}-{coursesChez}", max - new Vector2(min.X, haut));
        if (corps) Articles(r, x, droite - x, sacs);
    }

    private static void Articles(Rayon r, float x, float large, IReadOnlyDictionary<uint, int> sacs)
    {
        const float H = 48f, Ecart = 6f;
        var dl = ImGui.GetWindowDrawList();
        var haut = ImGui.GetCursorScreenPos().Y;
        var colonnes = large >= 430f * E ? 2 : 1;
        var l = MathF.Floor((large - (colonnes - 1) * Ecart * E) / colonnes);
        for (var i = 0; i < r.Articles.Count; i++)
        {
            var article = r.Articles[i];
            var a = new Vector2(x + i % colonnes * (l + Ecart * E), haut + i / colonnes * (H + Ecart) * E);
            var b = a + new Vector2(l, H * E);
            if (!ImGui.IsRectVisible(a, b)) continue;
            var ai = sacs.GetValueOrDefault(article.Matiere.Id);
            var encore = AEncore(article, sacs);
            Peinture.Carte(dl, a, b, Teintes.RondTuile * E);
            Images.Poser(dl, article.Matiere.Icone, a + new Vector2(6f) * E, 36f * E, 1f, 4f);
            var milieu = (a.Y + b.Y) * 0.5f;
            var mot = encore > 0 ? Mots.Fois(encore) : Mots.Pret.ToUpper();
            var pNombre = Police.Titre(20);
            var bout = b.X - 10f * E;
            bout -= Texte.ADroite(mot, new Vector2(bout, milieu - Texte.Hauteur(pNombre) * 0.5f), encore > 0 ? Teintes.Encre : Teintes.Bien, pNombre) + 8f * E;
            var dessous = ai > 0 || r.Source != Provenance.Marchand ? Mots.DansTesSacs(ai) : Mots.GilsPiece(article.Matiere.Prix);
            DeuxLignes(article.Matiere.Nom, dessous, new Vector2(a.X + 52f * E, milieu), bout, ai > 0 ? Teintes.Bien : null);
        }
        var lignes = (r.Articles.Count + colonnes - 1) / colonnes;
        Pieces.Reserver(new Vector2(x, haut), new Vector2(x + large, haut + lignes * (H + Ecart) * E + 8f * E));
    }
}
