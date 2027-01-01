using System.Numerics;
using CodexOlympia.Ui;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace CodexOlympia;

/// <summary>
/// Les collections (PLG-R48) : tout ce qui existe, possédé ou non. Les
/// rubriques à gauche, la grille au milieu, la fiche de l'entrée choisie à
/// droite.
///
/// Ce qui existe vient des tables du jeu, ce qu'on possède de ce que le jeu
/// répond (PLG-R52).
/// </summary>
public sealed partial class Fenetre
{
    /// <summary>La collection ouverte, et l'entrée choisie.</summary>
    private string galerieCle = "mounts";
    private uint galerieChoisi;

    /// <summary>L'entrée choisie vient d'une autre page : la grille défile
    /// jusqu'à elle.</summary>
    private bool galerieViser;

    /// <summary>Le texte cherché dans les noms, de toutes les collections
    /// (PLG-R95). Il ne se garde pas d'une session à l'autre, comme dans
    /// l'application ; les filtres, eux, vivent dans les réglages
    /// (PLG-R67).</summary>
    private string galerieRecherche = string.Empty;

    /// <summary>Monte à chaque changement de filtre : la liste gardée se refait.</summary>
    private int versionFiltres;

    /// <summary>La dialog des filtres est ouverte : le reste de la fenêtre se
    /// voile.</summary>
    private bool filtresOuverts;

    /// <summary>L'identifiant de la dialog des filtres : en ###, il reste le
    /// même pour l'ouverture et pour la fenêtre, quel que soit son titre.</summary>
    private const string DialogFiltres = "###filtres-galerie";

    private void PageCollections(Vector2 min, Vector2 max)
    {
        plugin.Lieux.Assurer();
        plugin.LireEnArrivant();
        if (plugin.Catalogue?.Pret != true || Rubriques.Count == 0)
        {
            Attente(min, max, Mots.PasDeCatalogue, true);
            return;
        }

        var dl = ImGui.GetWindowDrawList();
        // Dans une fenêtre étroite, les rubriques se réduisent à leur icône :
        // la grille garde sa largeur, et l'infobulle dit le nom.
        var etroite = max.X - min.X < 800f * E;
        var lColonne = (etroite ? 56f : 204f) * E;
        var lFiche = 256f * E;
        Peinture.Plein(dl, min, new Vector2(min.X + lColonne, max.Y), Teintes.Puits);
        ImGui.SetCursorScreenPos(min);
        using (var colonne = ImRaii.Child("##rubriques", new Vector2(lColonne - 1f, max.Y - min.Y)))
            if (colonne) Colonne(lColonne, etroite);
        Peinture.FiletDroit(dl, min.X + lColonne - 1f, min.Y, max.Y);

        var gauche = min.X + lColonne;
        var droite = max.X - lFiche;
        if (!plugin.Tables.ContainsKey(galerieCle))
        {
            Attente(new Vector2(gauche, min.Y), max, Mots.GaleriePasEncore);
            return;
        }
        var vue = plugin.Vue(galerieCle);
        var visibles = Filtrer(vue.Entrees, vue.Mien);
        var trouves = Chercher();
        // La fiche ne reste jamais vide : à défaut de choix, la première entrée
        // qui manque encore et s'obtient. Elle suit ce qu'on cherche.
        var suit = galerieRecherche.Trim().Length > 0 && visibles.Count > 0 ? visibles : vue.Entrees;
        var choisie = suit.FirstOrDefault(x => x.Id == galerieChoisi)
                      ?? visibles.FirstOrDefault(x => !vue.Mien.Contains(x.Id) && !Inobtenable(x))
                      ?? visibles.FirstOrDefault()
                      ?? vue.Entrees.FirstOrDefault(x => !vue.Mien.Contains(x.Id) && !Inobtenable(x));
        if (choisie is not null) galerieChoisi = choisie.Id;

        var bas = EnTeteDeCollection(dl, new Vector2(gauche, min.Y), droite);
        ImGui.SetCursorScreenPos(new Vector2(gauche, bas));
        using (var grille = ImRaii.Child($"##grille-{galerieCle}", new Vector2(droite - gauche, max.Y - bas)))
            if (grille) Grille(vue, visibles, trouves, droite - gauche, max.Y - bas);

        Peinture.Plein(dl, new Vector2(droite, min.Y), max, Teintes.Puits, (Teintes.RondFenetre - 1f) * E,
            ImDrawFlags.RoundCornersBottomRight);
        if (choisie is not null) Fiche(dl, choisie, vue.Mien.Contains(choisie.Id), new Vector2(droite, min.Y), max);
        Peinture.FiletDroit(dl, droite, min.Y, max.Y);
        if (filtresOuverts) Voiler(min - new Vector2(LRail * E, 0f), max);
    }

    /// <summary>Un voile sur la fenêtre, par-dessus ses zones qui défilent :
    /// dessiné dans la dernière d'entre elles.</summary>
    private static void Voiler(Vector2 min, Vector2 max)
    {
        ImGui.SetCursorScreenPos(min);
        using var voile = ImRaii.Child("##voile", max - min, false,
            ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoScrollbar);
        if (voile)
            Peinture.Plein(ImGui.GetWindowDrawList(), min, max, Teintes.Alpha(Teintes.Voile, 0.62f),
                (Teintes.RondFenetre - 1f) * E, ImDrawFlags.RoundCornersBottom);
    }

    /// <summary>Ouvre une collection, sans rien garder du choix d'avant ; ce qui
    /// se cherche, lui, reste.</summary>
    private void Choisir(string cle)
    {
        if (galerieCle == cle) return;
        galerieCle = cle;
        galerieChoisi = 0;
    }

    /// <summary>Ce que la fenêtre garde de la galerie ne vaut plus : les listes
    /// se sont refaites de l'autre côté.</summary>
    public void OublierGalerie()
    {
        familles.Clear();
        offertsParCle.Clear();
        versionFiltres++;
    }

    // ------------------------------------------------------- les rubriques

    /// <summary>La collection que la colonne a montrée la dernière : choisie
    /// ailleurs, sa rubrique vient sous les yeux.</summary>
    private string colonneCle = string.Empty;

    private void Colonne(float large, bool etroite)
    {
        const float H = 33.5f, Pas = 34.5f;
        var dl = ImGui.GetWindowDrawList();
        var ou = ImGui.GetCursorScreenPos() + new Vector2(8f, 7f) * E;
        var l = large - 16f * E;
        var i = 0;
        var trouves = Chercher();
        foreach (var r in Rubriques)
        {
            var a = ou + new Vector2(0f, i++ * Pas * E);
            var b = a + new Vector2(l, H * E);
            var choisie = r.Membres.Any(m => m.Cle == galerieCle);
            var g = Pieces.Zone($"##rubrique-{r.Cle}", a, b - a);
            Pieces.Infobulle(Aide(r));
            var chaud = Mouvement.Survol($"##rubrique-{r.Cle}#survol", g.Dessus);
            if (choisie) Peinture.Carte(dl, a, b, Teintes.RondTuile * E, Teintes.Onglet, Teintes.Bronze);
            else if (chaud > 0f) Peinture.Plein(dl, a, b, Teintes.Alpha(Teintes.Onglet, chaud * 0.5f), Teintes.RondTuile * E);

            if (choisie && colonneCle != galerieCle)
            {
                colonneCle = galerieCle;
                if (a.Y < ImGui.GetWindowPos().Y || b.Y > ImGui.GetWindowPos().Y + ImGui.GetWindowHeight())
                    ImGui.SetScrollFromPosY(a.Y - ImGui.GetWindowPos().Y, 0.5f);
            }

            var n = Compter(r);
            // Pendant une recherche, une rubrique dit ce qu'elle a trouvé, et
            // s'efface quand elle n'a rien.
            var trouve = TrouvesDans(r, trouves);
            var force = trouve == 0 ? 0.35f : n is null && trouve is null ? 0.55f : 1f;
            if (g.Clic && !choisie) Choisir(PremiereDe(r, trouves));
            if (etroite)
            {
                Images.Poser(dl, r.Icone, new Vector2((a.X + b.X) * 0.5f - 12f * E, a.Y + 3f * E), 24f * E, force, 4f);
                Peinture.Jauge(dl, new Vector2(a.X + 5f * E, b.Y - 4.5f * E), l - 10f * E, 2.5f * E,
                    Mouvement.Vers($"##rubrique-{r.Cle}#part", n?.Part ?? 0f), Teintes.Avancement(n?.Fait ?? 0, n?.Lisibles ?? 0));
                continue;
            }
            Images.Poser(dl, r.Icone, a + new Vector2(5f, (H - 24f) * 0.5f) * E, 24f * E, force, 4f);
            var x = a.X + 38f * E;
            var lt = b.X - 8f * E - x;
            var p = choisie ? Police.Gras(13) : Police.Normal(13);
            var petit = Police.Normal(12);
            // On arrondit vers le bas : cent pour cent veut dire tout.
            var mot = trouve is { } t ? t > 0 ? Mots.Nb(t) : string.Empty
                : n is null ? "…" : $"{(n.Lisibles > 0 ? (int)(100L * n.Fait / n.Lisibles) : 0)} %";
            var h1 = Texte.Hauteur(p);
            var y = a.Y + (H * E - h1 - 4f * E) * 0.5f;
            var lMot = Texte.ADroite(mot, new Vector2(b.X - 8f * E, y + h1 - Texte.Hauteur(petit) - 0.5f * E),
                trouve is not null ? Teintes.BronzeHaut : n?.Fini == true ? Teintes.Bien : choisie ? Teintes.Encre2 : Teintes.Discret, petit);
            Texte.Court(r.Nom, new Vector2(x, y), lt - lMot - 6f * E,
                choisie ? Teintes.SurOnglet : trouve == 0 ? Teintes.Discret : Teintes.Encre2, p);
            Peinture.Jauge(dl, new Vector2(x, y + h1 + 1f * E), lt, 3f * E,
                Mouvement.Vers($"##rubrique-{r.Cle}#part", n?.Part ?? 0f), Teintes.Avancement(n?.Fait ?? 0, n?.Lisibles ?? 0));
        }
        Pieces.Reserver(ou, ou + new Vector2(l, i * Pas * E + 2f * E));
    }

    // ------------------------------------------------------------ l'en-tête

    /// <summary>Le nom de la collection et son compte, le bouton des filtres, la
    /// recherche et la possession. Rend la hauteur où la grille
    /// commence.</summary>
    private float EnTeteDeCollection(ImDrawListPtr dl, Vector2 ou, float droite)
    {
        var x = ou.X + 14f * E;
        var bout = droite - 14f * E;
        var y = ou.Y + 12f * E;
        var hTitre = Texte.Hauteur(Police.Titre(30));
        var rubrique = plugin.Catalogue!.RubriqueDe(galerieCle);
        var declaree = plugin.Catalogue.Declaration(galerieCle);

        var f = plugin.Reglages.Filtres;
        var offerts = Offerts(galerieCle);
        // La possession se choisit à côté de la recherche : le badge ne compte
        // que ce que la dialog règle.
        var actifs = Garde.Actifs(f, offerts, galerieCle, Familles(galerieCle).Genres)
                     - (offerts.Contains(Garde.Possession) && f.Possession != "tout" ? 1 : 0);
        var motFiltres = actifs > 0 ? $"{Mots.Filtres} ({actifs})" : Mots.Filtres;
        var lFiltres = Pieces.LargeurPilule(motFiltres);
        if (Pieces.Pilule("##filtres", motFiltres, new Vector2(bout - lFiltres, y + (hTitre - 30f * E) * 0.5f), actifs > 0))
            ImGui.OpenPopup(DialogFiltres);
        if (actifs > 0) Pieces.Infobulle(Mots.FiltresActifs(actifs));
        Dialog(f, offerts);

        var nom = rubrique is { Membres.Count: 1 } ? rubrique.Nom : declaree?.NomOnglet ?? galerieCle;
        var p = Police.Normal(15);
        var n = Compter(galerieCle);
        var suite = n is null ? string.Empty : " / " + Mots.Nb(n.Lisibles);
        var lCompte = n is null ? 0f
            : Texte.Mesurer(Mots.Nb(n.Fait), Police.Gras(15)).X + Texte.Mesurer(suite, p).X + 10f * E;
        var place = bout - lFiltres - 12f * E - x;
        var lNom = MathF.Min(Texte.LargeurTitre(nom, 30), place - lCompte);
        Texte.TitreCourt(nom, new Vector2(x, y), place - lCompte, Teintes.Encre, 30);
        if (n is not null)
        {
            var yc = y + hTitre - Texte.Hauteur(p) - 4f * E;
            var a = x + lNom + 10f * E;
            a += Texte.Ligne(Mots.Nb(n.Fait), new Vector2(a, yc), Teintes.BronzeHaut, Police.Gras(15));
            Texte.A(suite, new Vector2(a, yc), Teintes.Discret, p);
            if (n.FaitTout != n.Fait || n.LisiblesTout != n.Lisibles)
            {
                Pieces.Reserver(new Vector2(x + lNom, y), new Vector2(x + lNom + lCompte, y + hTitre));
                Pieces.Infobulle(Mots.ToutCompris(n.FaitTout, n.LisiblesTout));
            }
        }
        y += hTitre + 8f * E;

        if (rubrique is { Membres.Count: > 1 }) y = Membres(dl, rubrique, new Vector2(x, y), bout - x) + 8f * E;

        string[] modes = [Mots.FiltresTout, Mots.FiltresPossedes, Mots.FiltresManquants];
        string[] valeurs = ["tout", "possedes", "manquants"];
        var lModes = offerts.Contains(Garde.Possession) ? Pieces.LargeurSegment(modes, 11f) : 0f;
        Recherche("##recherche", Mots.GalerieRechercher, ref galerieRecherche,
            new Vector2(x, y), bout - x - (lModes > 0f ? lModes + 8f * E : 0f));
        if (lModes > 0f)
        {
            var choix = Pieces.Segment("##possession", new Vector2(bout - lModes, y), modes,
                Math.Max(0, Array.IndexOf(valeurs, f.Possession)), 30f, 11f, 15f);
            if (choix >= 0)
            {
                f.Possession = valeurs[choix];
                versionFiltres++;
                plugin.Enregistrer();
            }
        }
        y += 30f * E + 11f * E;
        Peinture.FiletBas(dl, ou.X, droite, y);
        return y + 1f;
    }

    /// <summary>Les collections d'une même rubrique, côte à côte : les trois de la
    /// mode, les huit métiers de l'artisanat. Trop nombreuses pour être toutes
    /// nommées, seule l'ouverte l'est.</summary>
    private float Membres(ImDrawListPtr dl, Rubrique r, Vector2 ou, float large)
    {
        const float H = 32f, Ecart = 5f;
        float Large(Declaree c, bool nomme) =>
            nomme ? 5f * E + 22f * E + 7f * E + Texte.Mesurer(c.NomOnglet, Police.Demi(13)).X + 11f * E : H * E;
        var tous = r.Membres.Sum(c => Large(c, true) + Ecart * E) - Ecart * E <= large;
        var x = ou.X;
        var y = ou.Y;
        foreach (var c in r.Membres)
        {
            var choisi = c.Cle == galerieCle;
            var nomme = tous || choisi;
            var l = Large(c, nomme);
            if (x > ou.X && x + l > ou.X + large)
            {
                x = ou.X;
                y += (H + Ecart) * E;
            }
            var a = new Vector2(x, y);
            var b = a + new Vector2(l, H * E);
            var g = Pieces.Zone($"##membre-{c.Cle}", a, b - a);
            var n = Compter(c.Cle);
            Pieces.Infobulle(n is null
                ? ReleveDe(c.Cle)?.Empeche is { } pourquoi ? $"{c.Nom}\n{pourquoi}" : c.Nom
                : $"{c.Nom}\n{Mots.GalerieCompte(n.Fait, n.Lisibles)}");
            var chaud = Mouvement.Survol($"##membre-{c.Cle}#survol", g.Dessus);
            Peinture.Plein(dl, a, b, choisi ? Teintes.Onglet : Teintes.Alpha(Teintes.Onglet, chaud * 0.5f), Teintes.RondTuile * E);
            Peinture.Contour(dl, a, b, choisi ? Teintes.Bronze : Teintes.Filet, Teintes.RondTuile * E);
            Images.Poser(dl, c.Icone, a + new Vector2(5f * E), 22f * E, choisi ? 1f : 0.75f + 0.25f * chaud, 4f);
            if (nomme)
                Texte.A(c.NomOnglet, new Vector2(a.X + 34f * E, a.Y + (H * E - Texte.Hauteur(Police.Demi(13))) * 0.5f),
                    choisi ? Teintes.SurOnglet : Teintes.Encre2, Police.Demi(13));
            if (g.Clic) Choisir(c.Cle);
            x = b.X + Ecart * E;
        }
        return y + H * E;
    }

    private static void Recherche(string id, string aide, ref string texte, Vector2 ou, float large)
    {
        using var police = Polices.Avec(Police.Normal(13));
        var h = 30f * E;
        // La croix se déclare avant le champ, pour prendre la souris la première,
        // et se dessine après.
        var croix = new Vector2(ou.X + large - h, ou.Y);
        var efface = texte.Length > 0 ? Pieces.Zone(id + "-effacer", croix, new Vector2(h)) : default;
        if (efface.Dessus) Pieces.Bulle(Mots.Effacer);
        using var style = ImRaii.PushStyle(ImGuiStyleVar.FrameRounding, h * 0.5f)
            .Push(ImGuiStyleVar.FramePadding, new Vector2(12f * E, MathF.Max(0f, (h - ImGui.GetTextLineHeight()) * 0.5f)));
        ImGui.SetCursorScreenPos(ou);
        ImGui.SetNextItemWidth(MathF.Max(80f * E, large));
        ImGui.InputTextWithHint(id, aide, ref texte, 64);
        if (texte.Length == 0) return;
        Peinture.Croix(ImGui.GetWindowDrawList(), croix + new Vector2(h * 0.5f), 10f * E, efface.Dessus ? Teintes.Encre : Teintes.Encre2);
        if (efface.Clic) texte = string.Empty;
    }

    // ------------------------------------------------ les filtres (PLG-R67)

    /// <summary>Ce que chaque collection propose dans la dialog (NAV-R43),
    /// gardé jusqu'à la prochaine lecture.</summary>
    private readonly Dictionary<string, HashSet<string>> offertsParCle = new();

    private HashSet<string> Offerts(string cle)
    {
        if (offertsParCle.TryGetValue(cle, out var deja)) return deja;
        var ids = (plugin.Tables.GetValueOrDefault(cle) ?? []).Select(x => plugin.NumeroCatalogue(cle, x.Id));
        var offerts = Garde.Offerts(plugin.Catalogue, cle, ids, Familles(cle).Genres.Length);
        offertsParCle[cle] = offerts;
        return offerts;
    }

    /// <summary>
    /// La dialog des filtres (PLG-R67) : les filtres communs que la collection
    /// propose, puis ceux de cet écran. Chaque changement s'applique et se garde
    /// aussitôt ; Réinitialiser remet ce qui est proposé, et vide la recherche.
    /// </summary>
    private void Dialog(FiltresGalerie f, HashSet<string> offerts)
    {
        var cle = galerieCle;
        using var marge = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(20f, 18f) * E);
        filtresOuverts = CadreDeDialog(DialogFiltres, Mots.Filtres, new Vector2(470f * E, 0f));
        if (!filtresOuverts) return;
        var coin = ImGui.GetWindowPos();
        var taille = ImGui.GetWindowSize();
        using var police = Polices.Avec(Police.Corps);

        var change = false;
        Note(Mots.FiltresNote);

        Partie(Mots.FiltresCommuns);
        if (offerts.Contains(Garde.Echange) && Choix("##echange", Mots.FiltresEchange, f.Echange,
                [("tout", Mots.FiltresTout), ("echangeables", Mots.FiltresEchangeables),
                    ("non-echangeables", Mots.FiltresNonEchangeables)],
                out var echange))
        {
            f.Echange = echange;
            change = true;
        }
        if (offerts.Contains(Garde.Extension))
        {
            NomDeFiltre(Mots.FiltresExtension);
            var index = f.Extension is { } x ? Array.FindIndex(Garde.Extensions, y => y.Majeur == x) + 1 : 0;
            var liste = Mots.FiltresToutesExtensions + "\0"
                + string.Join("\0", Garde.Extensions.Select(y => y.Nom)) + "\0";
            ImGui.SetNextItemWidth(-1);
            if (ImGui.Combo("##extension", ref index, liste))
            {
                f.Extension = index <= 0 ? null : Garde.Extensions[index - 1].Majeur;
                change = true;
            }
        }
        var exclusions = Garde.Motifs.Where(offerts.Contains).ToArray();
        if (exclusions.Length > 0)
        {
            NomDeFiltre(Mots.FiltresExclure);
            var ecart = 6f * E;
            var debut = ImGui.GetCursorScreenPos();
            var large = ImGui.GetContentRegionAvail().X;
            var ou = debut;
            foreach (var m in exclusions)
            {
                var texte = Mots.Exclusion(m);
                var l = Pieces.LargeurPilule(texte);
                if (ou.X > debut.X && ou.X + l > debut.X + large) ou = new Vector2(debut.X, ou.Y + 30f * E + ecart);
                var exclu = f.Exclure.Contains(m);
                if (Pieces.Pilule($"##exclure-{m}", texte, ou, exclu))
                {
                    if (exclu) f.Exclure.Remove(m);
                    else f.Exclure.Add(m);
                    Garde.Normaliser(f);
                    change = true;
                }
                ou.X += l + ecart;
            }
            Note(Mots.FiltresExclureNote);
        }

        if (offerts.Contains(Garde.Source))
        {
            Partie(Mots.FiltresEcran);
            var (genres, liste) = Familles(cle);
            NomDeFiltre(Mots.FiltresSource);
            var index = f.Source.TryGetValue(cle, out var genre) ? Array.IndexOf(genres, genre) + 1 : 0;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.Combo("##source", ref index, liste))
            {
                if (index <= 0) f.Source.Remove(cle);
                else f.Source[cle] = genres[index - 1];
                change = true;
            }
        }

        ImGui.Dummy(new Vector2(0, 6f * E));
        var bas = ImGui.GetCursorScreenPos();
        var lReinit = Pieces.LargeurBouton(Mots.FiltresReinitialiser, 14f, 13);
        if (Pieces.BoutonFantome("##filtres-reinit", Mots.FiltresReinitialiser, bas, new Vector2(lReinit, 34f * E), 13))
        {
            Garde.Reinitialiser(f, offerts, cle);
            galerieRecherche = string.Empty;
            change = true;
        }
        var lFermer = Pieces.LargeurBouton(Mots.GalerieFermer, 18f, 13, true);
        if (Pieces.BoutonOr("##filtres-fermer", Mots.GalerieFermer,
                new Vector2(coin.X + taille.X - 20f * E - lFermer, bas.Y), new Vector2(lFermer, 34f * E), 13))
            ImGui.CloseCurrentPopup();

        if (change)
        {
            versionFiltres++;
            plugin.Enregistrer();
        }
        ImGui.EndPopup();
    }

    private static void Note(string mot)
    {
        using var police = Polices.Avec(Police.Normal(13));
        ImGui.PushTextWrapPos(0f);
        ImGui.TextColored(Teintes.Discret, mot);
        ImGui.PopTextWrapPos();
    }

    /// <summary>Le titre d'une partie de la dialog.</summary>
    private static void Partie(string titre)
    {
        ImGui.Dummy(new Vector2(0, 2f * E));
        var ou = ImGui.GetCursorScreenPos();
        var h = Texte.Hauteur(Police.Titre(18));
        Texte.Titre(titre, ou, Teintes.BronzeHaut, 18);
        ImGui.Dummy(new Vector2(ImGui.GetContentRegionAvail().X, h));
        Peinture.FiletBas(ImGui.GetWindowDrawList(), ou.X, ou.X + ImGui.GetContentRegionAvail().X, ou.Y + h + 1f * E);
    }

    private static void NomDeFiltre(string nom)
    {
        using var police = Polices.Avec(Police.Demi(13));
        ImGui.TextColored(Teintes.Encre2, nom);
    }

    /// <summary>Une rangée de mots dont un seul est choisi. Rend vrai et la
    /// nouvelle valeur quand le choix change.</summary>
    private static bool Choix(
        string id, string nom, string valeur, (string Valeur, string Nom)[] options, out string choisi)
    {
        NomDeFiltre(nom);
        var rang = Pieces.Segment(id, ImGui.GetCursorScreenPos(), [.. options.Select(o => o.Nom)],
            Math.Max(0, Array.FindIndex(options, o => o.Valeur == valeur)), 30f, 12f, 15f);
        choisi = rang < 0 ? valeur : options[rang].Valeur;
        return rang >= 0;
    }

    /// <summary>Les façons d'obtenir présentes dans une collection, gardées par
    /// collection : les genres tels que le catalogue les nomme, et la liste
    /// prête pour la liste déroulante, « toutes » en tête.</summary>
    private readonly Dictionary<string, (string[] Genres, string Liste)> familles = new();

    private (string[] Genres, string Liste) Familles(string cle)
    {
        if (familles.TryGetValue(cle, out var deja)) return deja;
        var vus = new HashSet<string>();
        var cat = plugin.Catalogue;
        if (cat is not null)
            foreach (var x in plugin.Tables.GetValueOrDefault(cle) ?? [])
            {
                var d = cat.Detail(cle, plugin.NumeroCatalogue(cle, x.Id));
                if (d is null) continue;
                foreach (var src in d.Sources)
                    if (src.Genre.Length > 0) vus.Add(src.Genre);
            }
        var genres = vus.OrderBy(Mots.Famille, StringComparer.CurrentCultureIgnoreCase).ToArray();
        var liste = Mots.GalerieToutesSources + "\0" + string.Join("\0", genres.Select(Mots.Famille)) + "\0";
        var sortie = (genres, liste);
        familles[cle] = sortie;
        return sortie;
    }

    /// <summary>Un texte sans accents ni majuscules, pour que « ecureuil »
    /// trouve « Écureuil ».</summary>
    private static string Plat(string t)
    {
        if (t.Length == 0) return t;
        var d = t.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(d.Length);
        foreach (var c in d)
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c)
                != System.Globalization.UnicodeCategory.NonSpacingMark)
                sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }

    // ------------------------------------------------------------- la grille

    /// <summary>La liste filtrée, gardée d'une image sur l'autre : six mille
    /// pièces de tenue se trient vite, mais pas soixante fois par seconde.</summary>
    private List<Entree> filtrees = [];
    private (string Cle, int Version, int Mien, int Total, string Recherche) filtre =
        (string.Empty, -1, -1, -1, string.Empty);

    private List<Entree> Filtrer(List<Entree> entrees, HashSet<uint> mien)
    {
        var clef = (galerieCle, versionFiltres, mien.Count, entrees.Count, galerieRecherche);
        if (filtre == clef) return filtrees;

        var cat = plugin.Catalogue;
        var reglages = plugin.Reglages.Filtres;
        var offerts = Offerts(galerieCle);
        var cherche = Plat(galerieRecherche.Trim());

        var sortie = new List<Entree>(entrees.Count);
        foreach (var x in entrees)
        {
            var numero = plugin.NumeroCatalogue(galerieCle, x.Id);
            if (cherche.Length > 0 && !Plat(x.Nom).Contains(cherche)
                && !Plat(cat?.AutreNom(galerieCle, numero) ?? string.Empty).Contains(cherche)) continue;
            if (!Garde.Garder(reglages, offerts, cat, galerieCle, numero, mien.Contains(x.Id))) continue;
            sortie.Add(x);
        }
        filtrees = sortie;
        filtre = clef;
        return sortie;
    }

    private void Grille(Plugin.VueGalerie vue, List<Entree> visibles, Resultats trouves, float large, float haut)
    {
        var dl = ImGui.GetWindowDrawList();
        var origine = ImGui.GetCursorScreenPos();
        var x0 = origine.X + 14f * E;
        var y0 = origine.Y + 12f * E;
        if (visibles.Count == 0 && ChercheEncore) return;
        if (visibles.Count == 0 && trouves.Ailleurs.Count > 0)
        {
            var fin = Ailleurs(dl, trouves, new Vector2(x0, y0), large - 28f * E);
            Pieces.Reserver(new Vector2(x0, y0), new Vector2(x0 + large - 28f * E, fin + 4f * E));
            return;
        }
        if (visibles.Count == 0)
        {
            // Une grille que les filtres ont vidée le dit, avec le geste qui
            // les remet.
            var police = Police.Normal(14);
            Texte.Replie(Mots.GalerieAucune, new Vector2(x0, y0), large - 28f * E, Teintes.Encre2, police);
            if (vue.Entrees.Count == 0) return;
            var y = y0 + Texte.HauteurRepliee(Mots.GalerieAucune, large - 28f * E, police) + 12f * E;
            var l = Pieces.LargeurBouton(Mots.FiltresReinitialiser, 14f, 13);
            if (!Pieces.BoutonFantome("##vide-reinit", Mots.FiltresReinitialiser, new Vector2(x0, y), new Vector2(l, 34f * E), 13)) return;
            Garde.Reinitialiser(plugin.Reglages.Filtres, Offerts(galerieCle), galerieCle);
            galerieRecherche = string.Empty;
            versionFiltres++;
            plugin.Enregistrer();
            return;
        }

        // Une tenue dont on a quelques pieces n'est ni possedee ni absente :
        // elle est entamee, et le dit par leur nombre.
        var morceaux = galerieCle == "outfits" ? plugin.Vue("outfitpieces").Mien : null;
        var cote = 56f * E;
        var ecart = 9f * E;
        var dispo = large - 28f * E;
        var colonnes = Math.Max(1, (int)((dispo + ecart) / (cote + ecart)));
        // Les colonnes se partagent la largeur : la grille touche ses deux bords.
        var pasX = colonnes > 1 ? (dispo - cote) / (colonnes - 1) : 0f;
        var pasY = cote + ecart;
        var rangees = (visibles.Count + colonnes - 1) / colonnes;

        if (galerieViser)
        {
            galerieViser = false;
            var rang = visibles.FindIndex(e => e.Id == galerieChoisi);
            if (rang >= 0) ImGui.SetScrollY(MathF.Max(0f, rang / colonnes * pasY - haut * 0.35f));
        }

        // On ne dessine que les rangees qu'on voit. L'armoire en compte trois
        // mille cinq cents et les pieces de tenue six mille : les poser toutes
        // a chaque image ferait ramer la fenetre pour rien.
        var defile = ImGui.GetScrollY();
        var premiere = Math.Max(0, (int)((defile - 12f * E) / pasY));
        var derniere = Math.Min(rangees - 1, (int)((defile + haut) / pasY));
        for (var r = premiere; r <= derniere; r++)
        for (var c = 0; c < colonnes; c++)
        {
            var rang = r * colonnes + c;
            if (rang >= visibles.Count) break;
            var ou = new Vector2(MathF.Round(x0 + c * pasX), MathF.Round(y0 + r * pasY));
            Case(dl, visibles[rang], vue.Mien.Contains(visibles[rang].Id), morceaux, ou, cote);
        }
        var bas = y0 + rangees * pasY + 3f * E;
        if (trouves.Ailleurs.Count > 0) bas = Ailleurs(dl, trouves, new Vector2(x0, bas + 8f * E), dispo);
        Pieces.Reserver(new Vector2(x0, y0), new Vector2(x0 + dispo, bas));
    }

    /// <summary>Une entrée de la grille : ce qu'on a est net et coché, ce qui
    /// manque est en retrait.</summary>
    private void Case(ImDrawListPtr dl, Entree e, bool aMoi, HashSet<uint>? morceaux, Vector2 ou, float cote)
    {
        var fin = ou + new Vector2(cote);
        var rond = 6f * E;
        var (entamee, jai, total) = aMoi ? (false, 0, 0) : Entamee(e, morceaux);
        var g = Pieces.Zone($"##g{e.Id}", ou, new Vector2(cote));
        var chaud = Mouvement.Survol($"##g{e.Id}#s", g.Dessus);
        var choisi = e.Id == galerieChoisi;

        if (choisi) Peinture.Lueur(dl, ou, fin, rond, Teintes.BronzeHaut, 0.3f, 8f * E);
        Peinture.Plein(dl, ou, fin, Teintes.Puits, rond);
        var force = aMoi ? 1f : entamee ? 0.62f : 0.34f;
        if (!Images.Poser(dl, e.Icone, ou, cote, MathF.Min(1f, force + chaud * 0.25f), 6f) && e.Nom.Length > 0)
            Texte.Milieu(e.Nom[..1], ou, fin, aMoi ? Teintes.Encre2 : Teintes.Discret, Police.Titre(24));
        if (choisi) Peinture.Contour(dl, ou - new Vector2(E), fin + new Vector2(E), Teintes.SurOnglet, rond + E, 2f * E);
        else Peinture.Contour(dl, ou, fin, aMoi || entamee ? Teintes.Bronze : Vector4.Lerp(Teintes.Filet, Teintes.Bronze, chaud), rond, E);

        if (aMoi)
        {
            var b = fin + new Vector2(3f * E);
            var a = b - new Vector2(17f * E);
            Peinture.Plein(dl, a, b, Teintes.Bronze, 4f * E);
            Peinture.Coche(dl, (a + b) * 0.5f, 11f * E, Teintes.SurBronze);
        }
        else if (entamee)
        {
            var mot = $"{jai}/{total}";
            var p = Police.Gras(12);
            var b = fin + new Vector2(3f * E);
            var a = b - new Vector2(Texte.Mesurer(mot, p).X + 8f * E, 17f * E);
            Peinture.Carte(dl, a, b, 4f * E, Teintes.Onglet, Teintes.Bronze);
            Texte.Milieu(mot, a, b, Teintes.SurOnglet, p);
        }
        // Ce qui ne s'obtient plus le dit en haut a gauche, en rouge, a
        // l'oppose de la coche.
        if (!aMoi && Inobtenable(e))
            dl.AddCircleFilled(ou + new Vector2(8f * E), 3.5f * E, Peinture.Col(Teintes.Alerte), 16);

        if (g.Dessus)
        {
            var bulle = plugin.Catalogue?.NomsDe(galerieCle, plugin.NumeroCatalogue(galerieCle, e.Id), e.Nom).Nom ?? e.Nom;
            if (entamee) bulle += "\n" + Mots.GalerieEntamee(jai, total);
            if (!aMoi && Inobtenable(e)) bulle += "\n" + Mots.GaleriePlusObtenable;
            if (Essayable) bulle += "\n" + Mots.GalerieClicDroit;
            Pieces.Bulle(bulle);
        }
        if (g.Clic) galerieChoisi = e.Id;
        if (g.Droit) EssayerEntree(e);
    }

    /// <summary>
    /// Une tenue dont on possède quelques pièces, sans les avoir toutes : le cas
    /// le plus frequent d'une garde-robe en cours, et le nombre le dit.
    /// </summary>
    private (bool Entamee, int Jai, int Total) Entamee(Entree e, HashSet<uint>? morceaux)
    {
        if (morceaux is null || morceaux.Count == 0) return (false, 0, 0);
        if (!plugin.Jeu.Ensembles.TryGetValue(e.Id, out var dedans)) return (false, 0, 0);
        var jai = 0;
        foreach (var objet in dedans)
            if (morceaux.Contains(objet)) jai++;
        return (jai > 0, jai, dedans.Length);
    }

    /// <summary>Vrai quand l'application sait que cette entrée ne s'obtient plus.</summary>
    private bool Inobtenable(Entree e) =>
        plugin.Catalogue?.Inobtenable(galerieCle, plugin.NumeroCatalogue(galerieCle, e.Id)) == true;

    /// <summary>Vrai quand une entrée de cette collection s'essaie : la cabine
    /// du jeu accepte de l'équipement, et rien d'autre. La déclaration le dit
    /// (PLG-R63).</summary>
    private bool Essayable => plugin.Catalogue?.Declaration(galerieCle)?.Essayable == true;

    /// <summary>Essaie ce qu'on montre : une tenue entière, une pièce, ou l'objet
    /// que range une case d'armoire (PLG-R51).</summary>
    private void EssayerEntree(Entree e)
    {
        switch (galerieCle)
        {
            case "outfits":
                if (plugin.Jeu.Ensembles.TryGetValue(e.Id, out var dedans))
                    foreach (var objet in dedans) plugin.Essayer(objet);
                break;
            case "outfitpieces":
                plugin.Essayer(e.Id);
                break;
            case "armoires":
                if (plugin.Jeu.ObjetsArmoire.TryGetValue(e.Id, out var range))
                    plugin.Essayer(range);
                break;
        }
    }

    // -------------------------------------------------------------- la fiche

    /// <summary>La grande image d'une entrée, quand le jeu en a une : la monture
    /// ou la mascotte en pied, la carte entière.</summary>
    private static uint GrandeImage(string cle, uint icone)
    {
        const uint EnPied = 64_000, CarteEntiere = 1_000;
        if (icone == 0) return 0;
        switch (cle)
        {
            case "mounts":
            case "minions":
                return icone + EnPied;
            case "cards":
                return icone - CarteEntiere;
            default:
                return 0;
        }
    }

    /// <summary>
    /// La fiche de l'entrée choisie (PLG-R49), calquée sur celle de
    /// l'application : l'image, le nom, l'autre langue, les puces, la notice,
    /// comment l'obtenir, et le geste au pied.
    /// </summary>
    private void Fiche(ImDrawListPtr dl, Entree e, bool aMoi, Vector2 min, Vector2 max)
    {
        var large = max.X - min.X;
        var numero = plugin.NumeroCatalogue(galerieCle, e.Id);
        var grande = Images.Icone(GrandeImage(galerieCle, e.Icone));
        var hImage = (grande is not null ? 214f : 128f) * E;
        var finImage = new Vector2(max.X, min.Y + hImage);
        if (grande is not null)
        {
            Peinture.Plein(dl, min, finImage, new Vector4(0f, 0f, 0f, 1f));
            dl.PushClipRect(min, finImage, true);
            // Entière dans sa boîte, quel que soit son format.
            var boite = new Vector2(232f * E);
            var echelle = MathF.Min(boite.X / grande.Width, boite.Y / grande.Height);
            var t = new Vector2(grande.Width, grande.Height) * echelle;
            var centre = new Vector2(min.X + large * 0.5f, min.Y + 110f * E);
            if (galerieCle == "cards")
            {
                // La carte est en hauteur : elle tient sous le fondu.
                t *= 0.8f;
                centre.Y = min.Y + 102f * E;
            }
            Peinture.Image(dl, grande, centre - t * 0.5f, centre + t * 0.5f, Vector2.Zero, Vector2.One, Vector4.One);
            Peinture.VoileHaut(dl, new Vector2(min.X, finImage.Y - 44f * E), finImage, Teintes.Puits, (0f, 0f), (1f, 1f));
            dl.PopClipRect();
        }
        else
        {
            var cote = 84f * E;
            Images.Poser(dl, e.Icone, new Vector2(min.X + 16f * E, min.Y + 26f * E), cote, 1f, 8f);
        }

        // Le geste au pied : la carte du jeu, ou la cabine d'essayage.
        var x = min.X + 16f * E;
        var dedans = large - 32f * E;
        var bas = max.Y - 16f * E;
        var pistes = plugin.Pistes(galerieCle, numero, ObjetDe(galerieCle, e.Id));
        var piste = PisteChoisie(pistes);
        if (piste is not null)
        {
            bas -= 38f * E;
            GestesDePiste(piste, e, new Vector2(x, bas), new Vector2(dedans, 38f * E));
            bas -= 8f * E;
        }
        if (Essayable)
        {
            bas -= 38f * E;
            if (Pieces.BoutonFantome("##essayer", galerieCle == "outfits" ? Mots.GalerieToutEssayer : Mots.Essayer,
                    new Vector2(x, bas), new Vector2(dedans, 38f * E)))
                EssayerEntree(e);
            bas -= 8f * E;
        }

        ImGui.SetCursorScreenPos(new Vector2(min.X + 1f, finImage.Y));
        using var corps = ImRaii.Child($"##fiche-{galerieCle}-{e.Id}", new Vector2(large - 2f, MathF.Max(1f, bas - finImage.Y)));
        if (corps) Dire(e, aMoi, numero, pistes, piste, dedans);
    }

    /// <summary>Le texte de la fiche, qui défile quand il est long.</summary>
    private void Dire(Entree e, bool aMoi, uint numero, IReadOnlyList<Piste> pistes, Piste? piste, float dedans)
    {
        var debut = ImGui.GetCursorScreenPos() + new Vector2(15f, 4f) * E;
        var x = debut.X;
        var y = debut.Y;
        var corps = Police.Normal(13);
        var gras = Police.Gras(13);
        var detail = plugin.Catalogue?.Detail(galerieCle, numero);

        var (nom, autre) = plugin.Catalogue?.NomsDe(galerieCle, numero, e.Nom) ?? (e.Nom, string.Empty);
        y += Texte.Replie(nom.ToUpper(), new Vector2(x, y), dedans, Teintes.Encre, Police.Titre(26));
        if (autre.Length > 0)
            y += Texte.Replie(autre, new Vector2(x, y), dedans, Teintes.Discret, corps);
        y += 9f * E;

        var ou = new Vector2(x, y);
        ou.X += (aMoi
            ? Pieces.Puce(Mots.TuLAs, ou, Teintes.Bronze, Teintes.SurBronze)
            : Pieces.Puce(Mots.IlTeManque, ou, Vector4.Zero, Teintes.BronzeHaut, Teintes.Bronze)).X + 6f * E;
        if (detail is { Patch.Length: > 0 }) Pieces.Puce(Mots.GaleriePatch(detail.Patch), ou, Teintes.Bandeau, Teintes.Encre2);
        y += 22f * E + 9f * E;

        if (detail is not null) y = Quand(detail, numero, new Vector2(x, y), dedans);
        if (detail is { Notice.Length: > 0 })
            y += Texte.Replie(detail.Notice, new Vector2(x, y), dedans, Teintes.Encre2, corps) + 9f * E;
        y = LesPieces(e, new Vector2(x, y), dedans);

        // Une recette ou un poisson n'a pas de source au catalogue : le dire à
        // chaque fiche n'apprendrait rien.
        if (pistes.Count > 0 || (detail is not null && (detail.Sources.Count > 0 || Familles(galerieCle).Genres.Length > 0)))
        {
            y += Texte.Replie(Mots.GalerieObtention, new Vector2(x, y), dedans, Teintes.BronzeHaut, gras) + 5f * E;
            if (pistes.Count == 0 && detail?.Sources.Count == 0)
                y += Texte.Replie(Mots.GalerieSourceInconnue, new Vector2(x, y), dedans, Teintes.Discret, corps) + 6f * E;
            foreach (var src in detail?.Sources ?? [])
            {
                if (DejaDite(src, pistes)) continue;
                y += Texte.Replie(Mots.Famille(src.Genre), new Vector2(x, y), dedans, Teintes.Encre, gras);
                if (src.Phrase.Length > 0)
                    y += Texte.Replie(src.Phrase, new Vector2(x, y), dedans, Teintes.Encre2, corps);
                y += 6f * E;
            }
        }
        if (piste is not null) y = LesPistes(pistes, piste, new Vector2(x, y), dedans);
        Pieces.Reserver(debut, new Vector2(x + dedans, y));
    }

    /// <summary>Ce que l'entrée a de passager : un événement vivant l'emporte sur
    /// la marque du catalogue, car ce qui se gagne en ce moment n'est pas perdu,
    /// et la fiche dit jusqu'à quand.</summary>
    private float Quand(Detail detail, uint numero, Vector2 ou, float dedans)
    {
        var corps = Police.Normal(13);
        if (plugin.Catalogue?.EvenementVivant(galerieCle, numero) is { } v)
        {
            var (ev, vie) = v;
            var (mot, teinte) = vie switch
            {
                Vie.EnCours => (Mots.GalerieEvenementEnCours, Teintes.Bien),
                Vie.Echange => (Mots.GalerieEchangeOuvert, Teintes.BronzeHaut),
                _ => (Mots.GalerieEvenementAVenir, Teintes.Encre2),
            };
            Pieces.Puce(mot, ou, Vector4.Zero, teinte, Teintes.Alpha(teinte, 0.6f));
            var quand = vie switch
            {
                Vie.EnCours when DateTime.TryParse(ev.Fin, null,
                    System.Globalization.DateTimeStyles.AdjustToUniversal, out var fin)
                    => Mots.GalerieJusquau(ev.Nom, fin),
                Vie.EnCours when ev.FinPatch.Length > 0 => Mots.GalerieJusquauPatch(ev.Nom, ev.FinPatch),
                Vie.Echange => Mots.GalerieJusquauPatch(ev.Nom, ev.EchangeJusqua),
                Vie.AVenir when DateTime.TryParse(ev.Debut, null,
                    System.Globalization.DateTimeStyles.AdjustToUniversal, out var debut)
                    => Mots.GalerieDesLe(ev.Nom, debut),
                _ => ev.Nom,
            };
            var y = ou.Y + 26f * E;
            return y + Texte.Replie(quand, new Vector2(ou.X, y), dedans, Teintes.Encre2, corps) + 9f * E;
        }
        if (!detail.Inobtenable) return ou.Y;
        Pieces.Puce(Mots.GaleriePlusObtenable, ou, Vector4.Zero, Teintes.Alerte, Teintes.Alpha(Teintes.Alerte, 0.6f));
        return ou.Y + 31f * E;
    }

    /// <summary>L'objet qui déverrouille une entrée, ou zéro. Une pièce, une
    /// tenue et une brochure sont des objets ; une case d'armoire en range un ;
    /// le reste passe par le catalogue, qui sait quel objet enseigne quoi.</summary>
    private uint ObjetDe(string cle, uint id)
    {
        switch (cle)
        {
            case "outfitpieces":
            case "outfits":
            case "hairstyles":
                return id;
            case "armoires":
                return plugin.Jeu.ObjetsArmoire.GetValueOrDefault(id);
            default:
                var cat = plugin.Catalogue;
                if (cat is null || !cat.Objets.TryGetValue(cle, out var objets)) return 0;
                return objets.GetValueOrDefault(plugin.NumeroCatalogue(cle, id));
        }
    }

    /// <summary>
    /// Les pièces d'une tenue (PLG-R51). Chacune se clique pour l'essayer ; le
    /// bouton au pied de la fiche les essaie toutes. Rien n'est acheté ni
    /// équipé. Rend la hauteur où la suite commence.
    /// </summary>
    private float LesPieces(Entree tenue, Vector2 ou, float dedans)
    {
        if (galerieCle != "outfits") return ou.Y;
        if (!plugin.Jeu.Ensembles.TryGetValue(tenue.Id, out var objets)) return ou.Y;

        var y = ou.Y + Texte.Replie(Mots.GaleriePieces(objets.Length), ou, dedans, Teintes.BronzeHaut, Police.Gras(13)) + 5f * E;
        var mien = plugin.Vue("outfitpieces").Mien;
        var cote = 40f * E;
        var ecart = 6f * E;
        var dl = ImGui.GetWindowDrawList();
        var colonnes = Math.Max(1, (int)((dedans + ecart) / (cote + ecart)));
        var rang = 0;
        foreach (var objet in objets)
        {
            if (!plugin.Jeu.Pieces.TryGetValue(objet, out var piece)) continue;
            var a = new Vector2(ou.X + rang % colonnes * (cote + ecart), y + rang / colonnes * (cote + ecart));
            rang++;
            var b = a + new Vector2(cote);
            var aMoi = mien.Contains(piece.Id);
            var g = Pieces.Zone($"##p{piece.Id}", a, new Vector2(cote));
            var chaud = Mouvement.Survol($"##p{piece.Id}#s", g.Dessus);
            Peinture.Plein(dl, a, b, Teintes.Fond, 5f * E);
            Images.Poser(dl, piece.Icone, a, cote, aMoi ? 1f : 0.34f + 0.25f * chaud);
            Peinture.Contour(dl, a, b, aMoi ? Teintes.Bronze : Teintes.Filet, 5f * E, E);
            if (aMoi)
            {
                var c = b + new Vector2(2f * E);
                Peinture.Plein(dl, c - new Vector2(14f * E), c, Teintes.Bronze, 3f * E);
                Peinture.Coche(dl, c - new Vector2(7f * E), 9f * E, Teintes.SurBronze);
            }
            Pieces.Infobulle($"{piece.Nom}\n{Mots.GalerieEssayer}");
            if (g.Clic) plugin.Essayer(piece.Id);
        }
        var rangees = (rang + colonnes - 1) / colonnes;
        return y + rangees * (cote + ecart) + 6f * E;
    }
}
