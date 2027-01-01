using System.Numerics;
using CodexOlympia.Ui;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace CodexOlympia;

/// <summary>
/// Les succès à compteur des métiers (PLG-R99) : où en est chacun, et comment
/// l'avancer. Pour un artisan, la recette la moins chère à refaire ; pour un
/// récolteur, les zones où les points ont le bon niveau.
/// </summary>
public sealed partial class Fenetre
{
    /// <summary>Entre deux demandes d'un même avancement, en secondes : le succès
    /// choisi, et les autres de la liste.</summary>
    private const double AgeDuChoisi = 30, AgeDesAutres = 300;

    private string succesMetier = "fish";
    private uint succesChoisi;

    /// <summary>La carte ouverte dans le panneau d'un artisan : une recette
    /// conseillée, ou celles qui manquent, après la dernière.</summary>
    private int conseilOuvert;
    private uint zoneChoisie;

    private (uint Succes, int Version) conseilsPour;
    private IReadOnlyList<Conseil> conseils = [];
    private List<Recette> manquantesDuSucces = [];

    private sealed record ZoneDeSucces(uint Territoire, string Nom, int Points, int De, int A, uint Marque);

    private readonly Dictionary<uint, List<ZoneDeSucces>> zonesDeSucces = new();

    private void OuvrirSucces(string cle)
    {
        volet = Volet.Succes;
        succesMetier = cle;
        succesChoisi = 0;
    }

    private void PageSucces(Vector2 min, Vector2 max)
    {
        var dl = ImGui.GetWindowDrawList();
        var finBandeau = new Vector2(max.X, min.Y + 78f * E);
        var bout = Bandeau(dl, min, finBandeau, VuesDExtension[ExtensionChoisie()], Mots.LesSucces, 200f * E);
        if (BoutonDeBandeau(dl, "##changer", Mots.ChangerDeTournee, bout + 16f * E, (min.Y + finBandeau.Y) * 0.5f)) volet = Volet.Choix;
        var hautCorps = finBandeau.Y + 54f * E;
        ChoixDuMetier(dl, new Vector2(min.X, finBandeau.Y), new Vector2(max.X, hautCorps));

        var liste = plugin.CompteursDe(succesMetier);
        if (liste.Count == 0)
        {
            Attente(new Vector2(min.X, hautCorps), max, Mots.AucunSucces);
            return;
        }
        var choisi = liste.FirstOrDefault(c => c.Id == succesChoisi);
        if (choisi is null)
        {
            choisi = liste[0];
            succesChoisi = choisi.Id;
            (conseilOuvert, zoneChoisie) = (0, 0);
        }
        plugin.Compteurs.Regarder(choisi.Id, plugin.Instant, AgeDuChoisi);

        var lPanneau = 336f * E;
        var xPanneau = max.X - lPanneau;
        ImGui.SetCursorScreenPos(new Vector2(min.X, hautCorps));
        using (var corps = ImRaii.Child($"##succes-{succesMetier}", new Vector2(xPanneau - min.X, max.Y - hautCorps)))
            if (corps) ListeDesSucces(liste, choisi, xPanneau - min.X);
        PanneauDuSucces(dl, new Vector2(xPanneau, hautCorps), max, choisi);
    }

    private void ChoixDuMetier(ImDrawListPtr dl, Vector2 min, Vector2 max)
    {
        Peinture.Plein(dl, min, max, Teintes.Bandeau);
        Peinture.FiletBas(dl, min.X, max.X, max.Y - 1f);
        var h = 36f * E;
        var ecart = 6f * E;
        var metiers = Plugin.Recolteurs.Concat(Atelier.Metiers)
            .Select(c => (Cle: c, Nombre: Mots.Nb(plugin.CompteursDe(c).Count))).ToList();
        var place = max.X - min.X - 28f * E - (metiers.Count - 1) * ecart;
        var lNombres = metiers.Sum(m => LargeurDOnglet(1, string.Empty, m.Nombre, h));
        // Ce qui ne tient pas s'en va : le nom du métier choisi, puis les
        // nombres.
        var nombres = lNombres <= place;
        var nomme = nombres && lNombres + Texte.Mesurer(Mots.NomMetier(succesMetier), Police.Demi(14)).X + 7f * E <= place;
        var ou = new Vector2(min.X + 14f * E, (min.Y + max.Y - h) * 0.5f);
        foreach (var (cle, nombre) in metiers)
        {
            var choisi = cle == succesMetier;
            ou.X += OngletDeMetier(dl, $"##succes-{cle}", Images.Metier(cle), choisi && nomme ? Mots.NomMetier(cle) : string.Empty,
                nombres ? nombre : string.Empty, ou, h, choisi, out var clic) + ecart;
            if (!choisi || !nomme) Pieces.Infobulle(Mots.NomMetier(cle));
            if (clic) OuvrirSucces(cle);
        }
    }

    private void ListeDesSucces(IReadOnlyList<Compteur> liste, Compteur choisi, float large)
    {
        const float H = 56f;
        var dl = ImGui.GetWindowDrawList();
        var x = ImGui.GetCursorScreenPos().X + 14f * E;
        var y = ImGui.GetCursorScreenPos().Y + 12f * E;
        var l = large - 28f * E;
        foreach (var c in liste)
        {
            var a = new Vector2(x, y);
            var b = a + new Vector2(l, H * E);
            y = b.Y + 6f * E;
            var g = Pieces.Zone($"##compteur{c.Id}", a, b - a);
            if (!ImGui.IsRectVisible(a, b)) continue;
            // Seuls ceux qu'on voit se demandent au jeu.
            if (c.Id != choisi.Id) plugin.Compteurs.Regarder(c.Id, plugin.Instant, AgeDesAutres);
            var oui = c.Id == choisi.Id;
            var chaud = Mouvement.Survol($"##compteur{c.Id}#survol", g.Dessus && !oui);
            Peinture.Plein(dl, a, b, oui ? Teintes.Onglet : Vector4.Lerp(Teintes.Puits, Teintes.Onglet, chaud * 0.5f), Teintes.RondTuile * E);
            Peinture.Contour(dl, a, b, oui ? Teintes.Bronze : Teintes.Filet, Teintes.RondTuile * E);
            Images.Poser(dl, c.Icone, a + new Vector2(8f) * E, 40f * E, 1f, 4f);
            var ou = plugin.Compteurs.De(c.Id);
            var connu = ou is { But: > 0 };
            var p = Police.Normal(13);
            var bout = b.X - 12f * E;
            var lNombre = Texte.ADroite(connu ? Mots.Sur((int)ou!.Value.Fait, c.But) : Mots.Nb(c.But), new Vector2(bout, a.Y + 12f * E), Teintes.Encre2, p);
            Texte.Court(c.Nom, new Vector2(a.X + 59f * E, a.Y + 11f * E), bout - lNombre - 10f * E - a.X - 59f * E, Teintes.Encre, Police.Demi(14));
            Peinture.Jauge(dl, new Vector2(a.X + 59f * E, a.Y + 37f * E), bout - a.X - 59f * E, 5f * E,
                connu ? ou!.Value.Fait / (float)c.But : 0f, Teintes.Bronze);
            if (!g.Clic || oui) continue;
            succesChoisi = c.Id;
            (conseilOuvert, zoneChoisie) = (0, 0);
        }
        Pieces.Reserver(new Vector2(x, y), new Vector2(x + l, y + 6f * E));
    }

    private void PanneauDuSucces(ImDrawListPtr dl, Vector2 min, Vector2 max, Compteur c)
    {
        Peinture.Plein(dl, min, max, Teintes.Puits, (Teintes.RondFenetre - 1f) * E, ImDrawFlags.RoundCornersBottomRight);
        Peinture.FiletDroit(dl, min.X, min.Y, max.Y);
        var x = min.X + 16f * E;
        var l = max.X - min.X - 32f * E;
        var ou = plugin.Compteurs.De(c.Id);
        var connu = ou is { But: > 0 };
        var reste = connu ? Math.Max(0, c.But - (int)ou!.Value.Fait) : c.But;

        Images.Poser(dl, c.Icone, new Vector2(x, min.Y + 16f * E), 56f * E, 1f, 5f);
        var xNom = x + 68f * E;
        var titre = c.Nom.ToUpper();
        var hNom = Texte.HauteurRepliee(titre, l - 68f * E, Police.Titre(22));
        var pReste = Police.Normal(14);
        var mot = Mots.CeQuiReste(c, reste, connu);
        var hReste = Texte.HauteurRepliee(mot, l - 68f * E, pReste);
        var y = min.Y + 16f * E + MathF.Max(0f, (56f * E - hNom - hReste) * 0.5f);
        Texte.Replie(titre, new Vector2(xNom, y), l - 68f * E, Teintes.Encre, Police.Titre(22));
        Texte.Replie(mot, new Vector2(xNom, y + hNom), l - 68f * E, Teintes.Encre, pReste);
        y = MathF.Max(min.Y + 72f * E, y + hNom + hReste) + 12f * E;

        var bouton = new Vector2(x, max.Y - 16f * E - 42f * E);
        ImGui.SetCursorScreenPos(new Vector2(min.X + 1f, y));
        using (var corps = ImRaii.Child($"##detail-{c.Id}", new Vector2(max.X - min.X - 1f, bouton.Y - 10f * E - y)))
        {
            if (corps)
            {
                if (c.Artisan) Conseils(c, reste, x, l);
                else ZonesPossibles(c, x, l);
            }
        }
        var taille = new Vector2(l, 42f * E);
        if (c.Artisan)
        {
            if (Pieces.BoutonOr("##courses-du-succes", Mots.VoirLesCourses, bouton, taille, 15, conseils.Count > 0 || manquantesDuSucces.Count > 0))
                CoursesDuSucces(c, reste);
        }
        else if (Pieces.BoutonOr("##partir-pour", Mots.Partir, bouton, taille, 15, ZonesDe(c).Count > 0)
                 && plugin.Preparer(new Visee(Cible.Succes, Cle: c.Cle, Numero: c.Id, Zone: ZoneRetenue(c)), 0) is { } t)
        {
            plugin.Partir(t);
        }
    }

    // ------------------------------------------------------------ l'artisan

    private void Conseils(Compteur c, int reste, float x, float l)
    {
        if (conseilsPour != (c.Id, plugin.VersionDesManques))
        {
            var manquent = (plugin.ManquantesDe(c.Cle) ?? []).ToHashSet();
            conseilsPour = (c.Id, plugin.VersionDesManques);
            conseils = plugin.Atelier.Conseiller(c.Cle, c.De, c.A, manquent.Contains);
            manquantesDuSucces = [.. manquent.Select(plugin.Atelier.RecetteDe).OfType<Recette>()
                .Where(r => r.Niveau >= c.De && r.Niveau <= c.A).OrderBy(r => r.Niveau).ThenBy(r => r.Id)];
        }
        var dl = ImGui.GetWindowDrawList();
        var y = ImGui.GetCursorScreenPos().Y;
        conseilOuvert = Math.Clamp(conseilOuvert, 0, Math.Max(0, conseils.Count - (manquantesDuSucces.Count > 0 ? 0 : 1)));
        if (conseils.Count > 0)
        {
            var p = Police.Demi(14);
            Texte.A(Mots.LeMoinsCher, new Vector2(x, y), Teintes.BronzeHaut, p);
            y += Texte.Hauteur(p) + 8f * E;
        }
        for (var i = 0; i < conseils.Count; i++)
            y = CarteDuConseil(dl, conseils[i], i, reste, new Vector2(x, y), l) + 7f * E;
        if (manquantesDuSucces.Count > 0) y = CarteDesManquantes(dl, c, new Vector2(x, y), l) + 7f * E;
        Pieces.Reserver(new Vector2(x, y), new Vector2(x + l, y + 1f));
    }

    private static string CoutDe(Conseil c, int fois) => string.Join(", ", new[]
    {
        c.Gils > 0 ? Mots.Gils(c.Gils * fois) : string.Empty,
        c.ARecolter > 0 ? Mots.NARecolter(c.ARecolter * fois) : string.Empty,
        c.AuComptoir > 0 ? Mots.NAuComptoir(c.AuComptoir * fois) : string.Empty,
    }.Where(t => t.Length > 0));

    private bool Ouvrable(ImDrawListPtr dl, int rang, Vector2 ou, Vector2 fin, float haut)
    {
        var id = $"##conseil{rang}";
        var ouvert = rang == conseilOuvert;
        var g = Pieces.Zone(id, ou, new Vector2(fin.X - ou.X, haut));
        var chaud = Mouvement.Survol(id + "#survol", g.Dessus && !ouvert);
        Peinture.Plein(dl, ou, fin, ouvert ? Teintes.Onglet : Vector4.Lerp(Teintes.Puits, Teintes.Onglet, chaud * 0.5f), Teintes.RondTuile * E);
        Peinture.Contour(dl, ou, fin, ouvert ? Teintes.Bronze : Teintes.Filet, Teintes.RondTuile * E);
        if (g.Clic) conseilOuvert = rang;
        return ouvert;
    }

    private float CarteDuConseil(ImDrawListPtr dl, Conseil c, int rang, int fois, Vector2 ou, float large)
    {
        const float H = 52f, HCase = 38f, Ecart = 5f;
        var ouvert = rang == conseilOuvert;
        var lignes = (c.Ingredients.Count + 1) / 2;
        var p = Police.Normal(13);
        var fin = ou + new Vector2(large, H * E);
        var pied = c.Marchands > 0 ? Mots.LaSynthese(c.Gils, c.Marchands, c.Chez) : string.Empty;
        if (ouvert) fin.Y += lignes * (HCase + Ecart) * E + (pied.Length > 0 ? Texte.Hauteur(p) + 12f * E : 3f * E);
        Ouvrable(dl, rang, ou, fin, H * E);
        Images.Poser(dl, c.Recette.Icone, ou + new Vector2(7f) * E, 38f * E, 1f, 4f);
        // Le nom prend toute sa ligne, le coût finit celle du dessous.
        var x = ou.X + 55f * E;
        var droite = fin.X - 10f * E;
        var p1 = Police.Demi(14);
        var h1 = Texte.Hauteur(p1);
        var y = ou.Y + (H * E - h1 - Texte.Hauteur(p) + 2f * E) * 0.5f;
        Texte.Court(c.Recette.Nom, new Vector2(x, y), droite - x, Teintes.Encre, p1);
        var manque = manquantesDuSucces.Any(r => r.Id == c.Recette.Id);
        var cout = CoutDe(c, fois);
        var lCout = Texte.Mesurer(cout, Police.Gras(13)).X;
        Texte.ADroite(cout, new Vector2(droite, y + h1 - 2f * E), Teintes.BronzeHaut, Police.Gras(13));
        var niveau = manque ? Mots.NiveauCourtManque(c.Recette.Niveau) : Mots.NiveauCourt(c.Recette.Niveau);
        if (Texte.Mesurer(niveau, p).X > droite - x - lCout - 8f * E) niveau = Mots.NiveauCourt(c.Recette.Niveau);
        Texte.Court(niveau, new Vector2(x, y + h1 - 2f * E), droite - x - lCout - 8f * E, Teintes.Encre2, p);
        if (!ouvert) return fin.Y;

        var lCase = MathF.Floor((large - 14f * E - Ecart * E) * 0.5f);
        for (var i = 0; i < c.Ingredients.Count; i++)
        {
            var g = c.Ingredients[i];
            var a = ou + new Vector2(7f * E + i % 2 * (lCase + Ecart * E), (H + i / 2 * (HCase + Ecart)) * E);
            var b = a + new Vector2(lCase, HCase * E);
            Peinture.Plein(dl, a, b, Teintes.Puits, Teintes.RondTuile * E);
            Images.Poser(dl, g.Matiere.Icone, a + new Vector2(4f) * E, 30f * E, 1f, 3f);
            Pieces.Zone($"##ingredient{rang}-{i}", a, b - a, false);
            Pieces.Infobulle($"{g.Matiere.Nom}\n{(g.Source == Provenance.Fabrique ? Mots.AFabriquer : Mots.TitreRayon(g.Source))}");
            // Une marque seulement quand la matière ne s'achète pas.
            var marque = g.Source switch
            {
                Provenance.Recolte => Images.Botaniste,
                Provenance.Comptoir => Images.Comptoir,
                Provenance.Fabrique => Images.Metier(c.Recette.Cle),
                _ => 0u,
            };
            if (marque != 0) Images.Poser(dl, marque, new Vector2(b.X - 21f * E, a.Y + 4f * E), 17f * E, 1f, 2f);
            var hNombre = Texte.Hauteur(Police.Gras(13));
            Texte.A(Mots.Fois(g.Nombre * fois), a + new Vector2(40f, 2f) * E, Teintes.Encre, Police.Gras(13));
            Texte.Court(g.Matiere.Nom, new Vector2(a.X + 40f * E, a.Y + hNombre), lCase - 45f * E, Teintes.Encre2, Police.Normal(12));
        }
        if (pied.Length > 0) Texte.Court(pied, new Vector2(ou.X + 9f * E, fin.Y - Texte.Hauteur(p) - 9f * E), large - 18f * E, Teintes.Encre2, p);
        return fin.Y;
    }

    private float CarteDesManquantes(ImDrawListPtr dl, Compteur c, Vector2 ou, float large)
    {
        const int Montrees = 5;
        const float H = 52f, Ligne = 30f;
        var rang = conseils.Count;
        var ouvert = rang == conseilOuvert;
        var fin = ou + new Vector2(large, H * E);
        if (ouvert) fin.Y += Math.Min(Montrees, manquantesDuSucces.Count) * Ligne * E + 7f * E;
        Ouvrable(dl, rang, ou, fin, H * E);
        Images.Poser(dl, Images.Collections, ou + new Vector2(7f) * E, 38f * E, 1f, 4f);
        DeuxLignes(Mots.NTeManquent(manquantesDuSucces.Count), Mots.UneSyntheseChacune(manquantesDuSucces.Count),
            new Vector2(ou.X + 55f * E, ou.Y + H * 0.5f * E), fin.X - 10f * E, Teintes.Encre2);
        if (!ouvert) return fin.Y;
        var p = Police.Normal(13);
        var y = ou.Y + H * E;
        foreach (var r in manquantesDuSucces.Take(Montrees))
        {
            if (Pieces.Zone($"##manquante{r.Id}", new Vector2(ou.X + 7f * E, y), new Vector2(large - 14f * E, Ligne * E)).Clic) Montrer(c.Cle, r.Id);
            Images.Poser(dl, r.Icone, new Vector2(ou.X + 9f * E, y + 2f * E), 26f * E, 1f, 3f);
            var haut = y + (Ligne * E - Texte.Hauteur(p)) * 0.5f;
            var l = Texte.ADroite(Mots.NiveauCourt(r.Niveau), new Vector2(fin.X - 10f * E, haut), Teintes.Encre2, p);
            Texte.Court(r.Nom, new Vector2(ou.X + 43f * E, haut), large - 61f * E - l, Teintes.Encre, p);
            y += Ligne * E;
        }
        return fin.Y;
    }

    /// <summary>La liste de courses de la carte ouverte : la recette conseillée
    /// autant de fois qu'il en faut, ou celles qui manquent.</summary>
    private void CoursesDuSucces(Compteur c, int reste)
    {
        if (conseilOuvert < conseils.Count)
        {
            var conseil = conseils[conseilOuvert];
            OuvrirCourses(c.Cle, null, new Commande(conseil.Recette.Nom,
                new Dictionary<uint, int> { [conseil.Recette.Id] = Math.Max(1, reste) },
                objet => plugin.Atelier.SeFabrique(c.Cle, objet, c.A)));
            return;
        }
        OuvrirCourses(c.Cle, null, new Commande(c.Nom, manquantesDuSucces.ToDictionary(r => r.Id, _ => 1),
            _ => plugin.Reglages.CoursesToutFabriquer));
    }

    // ----------------------------------------------------------- le récolteur

    /// <summary>Les zones où un succès avance, les plus fournies
    /// d'abord.</summary>
    private List<ZoneDeSucces> ZonesDe(Compteur c)
    {
        if (zonesDeSucces.TryGetValue(c.Id, out var deja)) return deja;
        return zonesDeSucces[c.Id] =
        [
            .. plugin.PointsDe(c).GroupBy(e => e.Territoire)
                .Select(g => new ZoneDeSucces(g.Key, plugin.Alentours.ZoneDe(g.Key, 0)?.Nom ?? string.Empty,
                    g.Count(), g.Min(e => e.Niveau), g.Max(e => e.Niveau), g.First().Marque))
                .OrderByDescending(z => z.Points).ThenBy(z => z.De).ThenBy(z => z.Territoire),
        ];
    }

    private uint ZoneRetenue(Compteur c)
    {
        var zones = ZonesDe(c);
        return zones.Any(z => z.Territoire == zoneChoisie) ? zoneChoisie : zones.Count > 0 ? zones[0].Territoire : 0;
    }

    private void ZonesPossibles(Compteur c, float x, float l)
    {
        var dl = ImGui.GetWindowDrawList();
        var y = ImGui.GetCursorScreenPos().Y;
        var zones = ZonesDe(c);
        var retenue = ZoneRetenue(c);
        var p = Police.Demi(14);
        Texte.A(Mots.ZonesPossibles(zones.Count), new Vector2(x, y), Teintes.BronzeHaut, p);
        y += Texte.Hauteur(p) + 8f * E;
        var petit = Police.Normal(13);
        foreach (var z in zones)
        {
            var a = new Vector2(x, y);
            var b = a + new Vector2(l, 40f * E);
            var id = $"##zone-succes{z.Territoire}";
            var oui = z.Territoire == retenue;
            var g = Pieces.Zone(id, a, b - a);
            var chaud = Mouvement.Survol(id + "#survol", g.Dessus && !oui);
            Peinture.Plein(dl, a, b, oui ? Teintes.Onglet : Vector4.Lerp(Teintes.Puits, Teintes.Onglet, chaud * 0.5f), Teintes.RondTuile * E);
            Peinture.Contour(dl, a, b, oui ? Teintes.Bronze : Teintes.Filet, Teintes.RondTuile * E);
            Images.Poser(dl, z.Marque, new Vector2(a.X + 8f * E, a.Y + 7f * E), 26f * E);
            var milieu = (a.Y + b.Y) * 0.5f;
            var bout = b.X - 10f * E;
            bout -= Texte.ADroite(Mots.Points(z.Points, z.De, z.A), new Vector2(bout, milieu - Texte.Hauteur(petit) * 0.5f), Teintes.Encre2, petit) + 8f * E;
            Texte.Court(z.Nom, new Vector2(a.X + 44f * E, milieu - Texte.Hauteur(p) * 0.5f), bout - a.X - 44f * E, Teintes.Encre, p);
            if (g.Clic) zoneChoisie = z.Territoire;
            y = b.Y + 6f * E;
        }
        Pieces.Reserver(new Vector2(x, y), new Vector2(x + l, y + 1f));
    }
}
