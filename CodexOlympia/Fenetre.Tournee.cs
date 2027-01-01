using System.Numerics;
using CodexOlympia.Ui;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace CodexOlympia;

/// <summary>
/// La tournée (PLG-R96, PLG-R97) : ce que le joueur a comme temps et ce qu'il
/// cherche, les arrêts qui en sortent, puis l'arrêt où il en est.
///
/// Une tournée en route tient la page : on y revient d'où que l'on soit.
/// </summary>
public sealed partial class Fenetre
{
    private enum Volet
    {
        Choix,
        Prete,
        Courses,
        Succes,
    }

    private Volet volet;

    /// <summary>Le personnage pour qui la page a été préparée : un autre repart du
    /// choix.</summary>
    private ulong voletPour;

    /// <summary>La demande et la tournée montrées avant de partir. Sans tournée,
    /// rien ne tenait dans le temps donné.</summary>
    private Visee visee = new(Cible.Extension);
    private Tournee? prete;
    private int arretChoisi;
    private bool arretViser;

    private readonly Planche planTournee = new();
    private (Tournee? Tournee, uint Zone) planTourneePour;

    public void AllerTournee() => page = Page.Tournee;

    private void PageTournee(Vector2 min, Vector2 max)
    {
        if (plugin.ContentId == 0)
        {
            Attente(min, max, Mots.PasDePerso);
            return;
        }
        if (!plugin.TourneePrete())
        {
            Attente(min, max, Mots.AutourPasPret, true);
            return;
        }
        if (voletPour != plugin.ContentId)
        {
            voletPour = plugin.ContentId;
            volet = Volet.Choix;
            prete = null;
        }
        if (plugin.EnTournee is { } t)
        {
            TourneeEnRoute(min, max, t);
            return;
        }
        switch (volet)
        {
            case Volet.Prete:
                TourneePrete(min, max);
                break;
            case Volet.Courses:
                PageCourses(min, max);
                break;
            case Volet.Succes:
                PageSucces(min, max);
                break;
            default:
                ChoixDeTournee(min, max);
                break;
        }
    }

    // ------------------------------------------------- ce que ces pages partagent

    /// <summary>Le bandeau : l'image d'une zone et un titre. Rend l'abscisse où
    /// finit le titre, réduit pour laisser <paramref name="reserve"/> à sa
    /// droite.</summary>
    private float Bandeau(ImDrawListPtr dl, Vector2 min, Vector2 max, uint territoire, string titre, float reserve)
    {
        FondDeZone(dl, plugin.Alentours.ZoneDe(territoire, 0), min, max, new Vector2(0.5f, 0.46f));
        Peinture.VoileLarge(dl, min, max, (0f, 0.9f), (0.55f, 0.5f), (1f, 0.82f));
        var x = min.X + 18f * E;
        var place = max.X - 18f * E - reserve - x;
        Texte.TitreCourt(titre, new Vector2(x, (min.Y + max.Y - Texte.Hauteur(Police.Titre(36))) * 0.5f), place,
            Teintes.Encre, 36);
        return x + MathF.Min(Texte.LargeurTitre(titre, 36), place);
    }

    /// <summary>Le bouton qui suit le titre d'un bandeau, lisible sur
    /// l'image.</summary>
    private static bool BoutonDeBandeau(ImDrawListPtr dl, string id, string mot, float x, float milieu)
    {
        var taille = new Vector2(Pieces.LargeurBouton(mot, 12f, 13), 30f * E);
        var ou = new Vector2(x, milieu - taille.Y * 0.5f);
        Peinture.Plein(dl, ou, ou + taille, Teintes.Puits, Teintes.RondTuile * E);
        return Pieces.BoutonFantome(id, mot, ou, taille, 13);
    }

    private static int SegmentDeTemps(string id, Vector2 ou, int duree, float haut, float marge, int px)
    {
        var durees = Itineraire.Durees;
        var rang = Pieces.Segment(id, ou, [.. durees.Select(Mots.Temps)], durees.ToList().IndexOf(duree), haut, marge, haut * 0.5f, px,
            Teintes.Bronze);
        return rang < 0 ? duree : durees[rang];
    }

    /// <summary>Ce qu'on prend à tous les arrêts, ou rien quand ils se
    /// mêlent.</summary>
    private static Genre? GenreDe(Tournee t)
    {
        var genres = t.Arrets.Select(a => a.Endroit.Genre).Distinct().Take(2).ToList();
        return genres.Count == 1 ? genres[0] : null;
    }

    private static string TitreDeVisee(Visee v) => v.Cible switch
    {
        Cible.Extension => NomDExtension(v.Extension),
        Cible.Metier => Mots.NomMetier(v.Cle),
        _ => Mots.NomRayon(Provenance.Recolte),
    };

    private static string NomDExtension(int extension) =>
        Garde.Extensions.FirstOrDefault(x => x.Majeur == extension + 2).Nom ?? string.Empty;

    // ------------------------------------------------------------- le choix

    /// <summary>Une image connue par extension, de A Realm Reborn à
    /// Dawntrail.</summary>
    private static readonly uint[] VuesDExtension = [134, 418, 628, 816, 962, 1185];

    private (Visee Pour, int Duree, int Version, int Minute) apercuPour;
    private Tournee? apercu;

    /// <summary>La tournée que ce choix donnerait. Refaite quand le choix ou ce
    /// qui manque change, et chaque minute pour ce qui a une heure.</summary>
    private Tournee? Apercu(Visee pour, int duree)
    {
        var cle = (pour, duree, plugin.VersionDesManques, (int)(plugin.Instant / 60));
        if (cle == apercuPour) return apercu;
        apercuPour = cle;
        return apercu = plugin.Preparer(pour, duree);
    }

    /// <summary>L'extension choisie ; la première fois, celle où l'on
    /// se trouve.</summary>
    private int ExtensionChoisie()
    {
        var r = plugin.Reglages;
        if (r.TourneeExtension < 0)
            r.TourneeExtension = plugin.Alentours.Destinations.FirstOrDefault(d => d.Territoire == plugin.Territoire)?.Extension
                                 ?? VuesDExtension.Length - 1;
        return Math.Clamp(r.TourneeExtension, 0, VuesDExtension.Length - 1);
    }

    private void ChoixDeTournee(Vector2 min, Vector2 max)
    {
        var dl = ImGui.GetWindowDrawList();
        var r = plugin.Reglages;
        var extension = ExtensionChoisie();
        var finBandeau = new Vector2(max.X, min.Y + 78f * E);
        Bandeau(dl, min, finBandeau, VuesDExtension[extension], Mots.PageTournee, 0f);

        var pied = new Vector2(min.X, max.Y - 76f * E);
        ImGui.SetCursorScreenPos(new Vector2(min.X, finBandeau.Y));
        using (var corps = ImRaii.Child("##tournee-choix", new Vector2(max.X - min.X, pied.Y - finBandeau.Y)))
            if (corps) CorpsDuChoix(extension);
        PiedDuChoix(dl, pied, max, extension);

        void CorpsDuChoix(int choisie)
        {
            var ici = ImGui.GetWindowDrawList();
            var ou = ImGui.GetCursorScreenPos();
            var x = ou.X + 18f * E;
            var large = ImGui.GetContentRegionAvail().X - 36f * E;
            var y = ou.Y + 16f * E;
            var xChoix = x + MathF.Max(Texte.LargeurTitre(Mots.JAi, 20), Texte.LargeurTitre(Mots.JeCherchePar, 20)) + 24f * E;
            var hTitre = Texte.Hauteur(Police.Titre(20));

            Texte.Titre(Mots.JAi, new Vector2(x, y + (38f * E - hTitre) * 0.5f), Teintes.Encre, 20);
            var duree = SegmentDeTemps("##duree", new Vector2(xChoix, y), r.TourneeDuree, 38f, 24f, 14);
            if (duree != r.TourneeDuree)
            {
                r.TourneeDuree = duree;
                plugin.Enregistrer();
            }
            y += 52f * E;
            Texte.Titre(Mots.JeCherchePar, new Vector2(x, y + (38f * E - hTitre) * 0.5f), Teintes.Encre, 20);
            var angle = Pieces.Segment("##angle", new Vector2(xChoix, y), [Mots.ParExtension, Mots.ParMetier, Mots.ParSucces],
                r.TourneeAngle, 38f, 20f, 19f, 14, Teintes.Bronze);
            if (angle >= 0)
            {
                r.TourneeAngle = angle;
                plugin.Enregistrer();
            }
            y += 52f * E;
            y = r.TourneeAngle == 0
                ? GrilleDExtensions(ici, new Vector2(x, y), large, choisie)
                : GrilleDeMetiers(ici, new Vector2(x, y), large);
            Pieces.Reserver(new Vector2(x, y), new Vector2(x + large, y + 16f * E));
        }
    }

    private float GrilleDExtensions(ImDrawListPtr dl, Vector2 ou, float large, int choisie)
    {
        const int Colonnes = 3;
        const float H = 128f, Ecart = 12f;
        var l = MathF.Floor((large - Ecart * E * (Colonnes - 1)) / Colonnes);
        var compte = Police.Demi(13);
        // Trop étroit pour les deux : les noms restent entiers, les nombres se
        // suffisent.
        var etroit = Enumerable.Range(0, VuesDExtension.Length).Any(i =>
            Texte.LargeurTitre(NomDExtension(i), 22) + Texte.Mesurer(Mots.ATrouver(plugin.ATrouver(i)), compte).X > l - 32f * E);
        for (var i = 0; i < VuesDExtension.Length; i++)
        {
            var a = ou + new Vector2(i % Colonnes * (l + Ecart * E), i / Colonnes * (H + Ecart) * E);
            var b = a + new Vector2(l, H * E);
            var g = Pieces.Zone($"##extension{i}", a, b - a);
            var oui = i == choisie;
            var chaud = Mouvement.Survol($"##extension{i}#survol", g.Dessus && !oui);
            FondDeZone(dl, plugin.Alentours.ZoneDe(VuesDExtension[i], 0), a, b, new Vector2(0.5f, 0.45f), Teintes.RondBloc * E);
            if (!oui) Peinture.Plein(dl, a, b, Teintes.Alpha(Teintes.Voile, 0.4f - 0.2f * chaud), Teintes.RondBloc * E);
            // Le voile carré s'arrête avant l'arrondi du bas, qu'un plein
            // reprend au pixel près.
            var reprise = MathF.Round(b.Y - Teintes.RondBloc * E);
            Peinture.VoileHaut(dl, new Vector2(a.X, a.Y + 48f * E), b with { Y = reprise }, Teintes.Voile, (0f, 0f), (1f, 0.92f));
            dl.PushClipRect(a with { Y = reprise }, b, true);
            Peinture.Plein(dl, a with { Y = reprise - 10f * E }, b, Teintes.Alpha(Teintes.Voile, 0.92f), Teintes.RondBloc * E);
            dl.PopClipRect();

            var n = plugin.ATrouver(i);
            var mot = etroit && n > 0 ? Mots.Nb(n) : Mots.ATrouver(n);
            var bas = b.Y - 12f * E;
            var lMot = Texte.ADroite(mot, new Vector2(b.X - 12f * E, bas - Texte.Hauteur(compte)),
                n == 0 ? Teintes.Bien : Teintes.Encre, compte);
            Texte.TitreCourt(NomDExtension(i), new Vector2(a.X + 12f * E, bas - Texte.Hauteur(Police.Titre(22)) + 2f * E),
                l - 32f * E - lMot, Teintes.Encre, 22);
            if (oui) Peinture.Contour(dl, a, b, Teintes.BronzeHaut, Teintes.RondBloc * E, 2f * E);
            else Peinture.Contour(dl, a, b, Teintes.Filet, Teintes.RondBloc * E);
            if (!g.Clic || oui) continue;
            plugin.Reglages.TourneeExtension = i;
            plugin.Enregistrer();
        }
        return ou.Y + (2f * H + Ecart) * E;
    }

    private string MetierChoisi =>
        Mots.EstUnMetier(plugin.Reglages.TourneeMetier) ? plugin.Reglages.TourneeMetier : "fish";

    private float GrilleDeMetiers(ImDrawListPtr dl, Vector2 ou, float large)
    {
        const float H = 84f, Ecart = 12f;
        var y = ou.Y;
        IReadOnlyList<string>[] rangees =
            [Plugin.Recolteurs, [.. Atelier.Metiers.Take(4)], [.. Atelier.Metiers.Skip(4)]];
        foreach (var rangee in rangees)
        {
            var l = MathF.Floor((large - Ecart * E * (rangee.Count - 1)) / rangee.Count);
            var x = ou.X;
            foreach (var cle in rangee)
            {
                CarteDeMetier(dl, cle, new Vector2(x, y), new Vector2(l, H * E));
                x += l + Ecart * E;
            }
            y += (H + Ecart) * E;
        }
        return y - Ecart * E;
    }

    private void CarteDeMetier(ImDrawListPtr dl, string cle, Vector2 a, Vector2 taille)
    {
        var b = a + taille;
        var g = Pieces.Zone($"##metier-{cle}", a, taille);
        var oui = cle == MetierChoisi;
        var chaud = Mouvement.Survol($"##metier-{cle}#survol", g.Dessus && !oui);
        Peinture.Plein(dl, a, b, oui ? Teintes.Onglet : Vector4.Lerp(Teintes.Puits, Teintes.Onglet, chaud * 0.5f), Teintes.RondBloc * E);
        if (oui) Peinture.Contour(dl, a, b, Teintes.Bronze, Teintes.RondBloc * E, 2f * E);
        else Peinture.Contour(dl, a, b, Teintes.Filet, Teintes.RondBloc * E);
        var cote = 44f * E;
        Images.Poser(dl, Images.Metier(cle), new Vector2(a.X + 14f * E, (a.Y + b.Y - cote) * 0.5f), cote);
        var (mot, nombre) = CompteDuMetier(cle);
        var fini = nombre == 0;
        var pNom = Police.Demi(15);
        var pMot = Police.Normal(13);
        var x = a.X + 14f * E + cote + 13f * E;
        var h1 = Texte.Hauteur(pNom);
        var y = (a.Y + b.Y - h1 - Texte.Hauteur(pMot)) * 0.5f;
        var place = b.X - 10f * E - x;
        if (nombre > 0 && Texte.Mesurer(mot, pMot).X > place) mot = Mots.Nb(nombre);
        Texte.Court(Mots.NomMetier(cle), new Vector2(x, y), place, Teintes.Encre, pNom);
        Texte.Court(mot, new Vector2(x, y + h1), place, fini ? Teintes.Bien : Teintes.Encre2, pMot);
        if (!g.Clic || oui) return;
        plugin.Reglages.TourneeMetier = cle;
        plugin.Enregistrer();
    }

    /// <summary>Ce qui manque à un métier, en toutes lettres et en nombre ; un
    /// nombre négatif quand le carnet n'est pas lu.</summary>
    private (string Mot, int Nombre) CompteDuMetier(string cle)
    {
        if (plugin.Reglages.TourneeAngle == 2)
        {
            var n = plugin.CompteursDe(cle).Count;
            return (n == 0 ? Mots.ToutEstFait : Mots.NSucces(n), n);
        }
        return plugin.ManquantesDe(cle) switch
        {
            null => (Mots.PasLu, -1),
            { Count: 0 } => (Mots.ToutEstFait, 0),
            { } l => (Plugin.Recolteurs.Contains(cle) ? Mots.ATrouver(l.Count) : Mots.NRecettes(l.Count), l.Count),
        };
    }

    /// <summary>Ce que le choix donne, et le bouton pour le voir.</summary>
    private void PiedDuChoix(ImDrawListPtr dl, Vector2 min, Vector2 max, int extension)
    {
        Peinture.Plein(dl, min, max, Teintes.Bandeau, (Teintes.RondFenetre - 1f) * E, ImDrawFlags.RoundCornersBottomRight);
        Peinture.FiletBas(dl, min.X, max.X, min.Y);
        var r = plugin.Reglages;
        var cle = MetierChoisi;
        string titre, detail, mot;
        bool possible;
        Action ouvrir;
        if (r.TourneeAngle == 2)
        {
            var n = plugin.CompteursDe(cle).Count;
            (titre, mot, possible) = (Mots.SuccesDe(cle), Mots.VoirLesSucces, n > 0);
            detail = n > 0 ? Mots.BilanSucces(n) : Mots.RienDePlusIci;
            ouvrir = () => OuvrirSucces(cle);
        }
        else if (r.TourneeAngle == 1 && Tables.CarnetDArtisanat(cle))
        {
            var l = plugin.ManquantesDe(cle);
            (titre, mot, possible) = (Mots.CoursesDe(cle), Mots.VoirLesCourses, l is { Count: > 0 });
            detail = l is null ? PourquoiPasLu(cle) : l.Count > 0 ? Mots.BilanCourses(l.Count) : Mots.RienDePlusIci;
            ouvrir = () => OuvrirCourses(cle, null);
        }
        else
        {
            var parMetier = r.TourneeAngle == 1;
            var pour = parMetier ? new Visee(Cible.Metier, Cle: cle) : new Visee(Cible.Extension, extension);
            var total = parMetier ? plugin.ManquantesDe(cle)?.Count : plugin.ATrouver(extension);
            var t = total > 0 ? Apercu(pour, r.TourneeDuree) : null;
            titre = Mots.EnTemps(TitreDeVisee(pour), r.TourneeDuree);
            (mot, possible) = (Mots.VoirLaTournee, t is not null);
            detail = total is null ? PourquoiPasLu(cle)
                : total == 0 ? Mots.RienDePlusIci
                : t is null ? Mots.RienDansCeTemps : Mots.BilanTournee(t, total.Value);
            ouvrir = () => VoirLaTournee(pour);
        }

        var milieu = (min.Y + max.Y) * 0.5f;
        var taille = new Vector2(Pieces.LargeurBouton(mot, 26f, 15, true), 42f * E);
        var x = max.X - 18f * E - taille.X;
        if (Pieces.BoutonOr("##voir", mot, new Vector2(x, milieu - taille.Y * 0.5f), taille, 15, possible)) ouvrir();
        if (r.TourneeAngle == 0)
        {
            // Une extension a aussi ses recettes : elles se préparent, elles ne
            // se ramassent pas en route.
            var aCote = new Vector2(Pieces.LargeurBouton(Mots.VoirLesCourses, 18f, 14), taille.Y);
            x -= aCote.X + 10f * E;
            if (Pieces.BoutonFantome("##voir-courses", Mots.VoirLesCourses, new Vector2(x, milieu - aCote.Y * 0.5f), aCote))
                OuvrirCourses(string.Empty, extension);
        }
        var pTitre = Police.Demi(18);
        var pDetail = Police.Normal(14);
        var h1 = Texte.Hauteur(pTitre);
        var y = milieu - (h1 + Texte.Hauteur(pDetail)) * 0.5f;
        var place = x - 14f * E - (min.X + 18f * E);
        Texte.Court(titre, new Vector2(min.X + 18f * E, y), place, Teintes.Encre, pTitre);
        Texte.Court(detail, new Vector2(min.X + 18f * E, y + h1), place, Teintes.Encre2, pDetail);
    }

    private string PourquoiPasLu(string cle) => ReleveDe(cle)?.Empeche ?? Mots.PasLu;

    // ------------------------------------------------------------- la tournée

    /// <summary>Montre la tournée qui répond à une demande.</summary>
    private void VoirLaTournee(Visee pour)
    {
        visee = pour;
        volet = Volet.Prete;
        prete = plugin.Preparer(pour, plugin.Reglages.TourneeDuree, pour.Cible == Cible.Courses ? aRecolter : null);
        arretChoisi = 0;
        arretViser = true;
    }

    private void TourneePrete(Vector2 min, Vector2 max)
    {
        var dl = ImGui.GetWindowDrawList();
        var t = prete;
        if (t is not null) arretChoisi = Math.Clamp(arretChoisi, 0, t.Arrets.Count - 1);
        var finBandeau = new Vector2(max.X, min.Y + 78f * E);
        var milieu = (min.Y + finBandeau.Y) * 0.5f;
        var partir = new Vector2(Pieces.LargeurBouton(Mots.Partir, 30f, 15, true), 42f * E);
        var (retour, vers) = visee.Cible == Cible.Courses
            ? (Mots.RevenirAuxCourses, Volet.Courses)
            : (Mots.ChangerDeTournee, Volet.Choix);
        var x = Bandeau(dl, min, finBandeau, t?.Arrets[arretChoisi].Endroit.Territoire ?? VuesDExtension[ExtensionChoisie()],
            TitreDeVisee(visee), partir.X + Pieces.LargeurBouton(retour, 12f, 13) + 32f * E);
        if (BoutonDeBandeau(dl, "##changer", retour, x + 16f * E, milieu)) volet = vers;
        if (Pieces.BoutonOr("##partir", Mots.Partir, new Vector2(max.X - 18f * E - partir.X, milieu - partir.Y * 0.5f), partir, 15, t is not null))
            plugin.Partir(t!);

        var hautCorps = finBandeau.Y + 54f * E;
        var centre = finBandeau.Y + 27f * E;
        Peinture.Plein(dl, new Vector2(min.X, finBandeau.Y), new Vector2(max.X, hautCorps), Teintes.Bandeau);
        Peinture.FiletBas(dl, min.X, max.X, hautCorps - 1f);
        var r = plugin.Reglages;
        var duree = SegmentDeTemps("##duree-prete", new Vector2(min.X + 14f * E, centre - 17f * E), r.TourneeDuree, 34f, 16f, 14);
        if (t is not null)
        {
            var p = Police.Demi(14);
            Texte.ADroite(Mots.ResumeTournee(t, GenreDe(t)), new Vector2(max.X - 14f * E, centre - Texte.Hauteur(p) * 0.5f), Teintes.Encre, p);
        }
        if (duree != r.TourneeDuree)
        {
            r.TourneeDuree = duree;
            plugin.Enregistrer();
            VoirLaTournee(visee);
            return;
        }
        if (t is null)
        {
            Attente(new Vector2(min.X, hautCorps), max, Mots.RienDansCeTemps);
            return;
        }

        var lCarte = LargeurDuPlan(max.X - min.X);
        if (PlanDeTournee(dl, new Vector2(min.X, hautCorps), new Vector2(min.X + lCarte, max.Y), t, arretChoisi, false) is { } clique)
        {
            arretChoisi = clique;
            arretViser = true;
        }
        ImGui.SetCursorScreenPos(new Vector2(min.X + lCarte, hautCorps));
        using var liste = ImRaii.Child("##tournee-liste", new Vector2(max.X - min.X - lCarte, max.Y - hautCorps));
        if (liste) ListeDesArrets(t, max.X - min.X - lCarte);
    }

    private static float LargeurDuPlan(float large) =>
        MathF.Round(Math.Clamp(large * 0.597f, 320f * E, MathF.Max(320f * E, large - 320f * E)));

    private void ListeDesArrets(Tournee t, float large)
    {
        const float H = 44f;
        var dl = ImGui.GetWindowDrawList();
        var origine = ImGui.GetCursorScreenPos();
        var x = origine.X + 14f * E;
        var l = large - 28f * E;
        var y = origine.Y + 14f * E;
        uint zone = 0;
        for (var i = 0; i < t.Arrets.Count; i++)
        {
            var a = t.Arrets[i];
            if (a.Endroit.Territoire != zone)
            {
                if (zone != 0) y += 6f * E;
                zone = a.Endroit.Territoire;
                Texte.TitreCourt(a.Zone, new Vector2(x, y), l, Teintes.Encre, 18);
                y += Texte.Hauteur(Police.Titre(18)) + 6f * E;
            }
            var ou = new Vector2(x, y);
            var ouvert = i == arretChoisi;
            var dedans = l - 20f * E;
            var parLigne = Math.Max(1, (int)((dedans + 5f * E) / (39f * E)));
            var lignes = (a.Prises.Count + parLigne - 1) / parLigne;
            var fin = new Vector2(x + l, y + H * E);
            if (ouvert) fin.Y += (lignes > 0 ? lignes * 39f + 5f : 0f) * E + 34f * E + 10f * E;

            var g = Pieces.Zone($"##arret{i}", ou, new Vector2(l, H * E));
            var chaud = Mouvement.Survol($"##arret{i}#survol", g.Dessus && !ouvert);
            Peinture.Carte(dl, ou, fin, Teintes.RondTuile * E, ouvert ? Teintes.Bandeau : Vector4.Lerp(Teintes.Puits, Teintes.Bandeau, chaud),
                ouvert ? Teintes.Bronze : null);
            LigneDArret(dl, a, i + 1, ouvert, ou, fin.X, H);
            if (g.Clic) arretChoisi = i;
            if (ouvert)
            {
                if (arretViser)
                {
                    arretViser = false;
                    ImGui.SetScrollFromPosY(ou.Y - ImGui.GetWindowPos().Y, 0.25f);
                }
                var bas = ou.Y + H * E;
                for (var n = 0; n < a.Prises.Count; n++)
                {
                    var c = a.Prises[n];
                    var coin = new Vector2(x + 10f * E + n % parLigne * 39f * E, bas + n / parLigne * 39f * E);
                    var clic = Pieces.Zone($"##prise{i}-{n}", coin, new Vector2(34f * E)).Clic;
                    Pieces.Infobulle(Mots.NomEtCondition(c));
                    Images.Poser(dl, c.Icone, coin, 34f * E, 1f, 4f);
                    if (!c.Sure) Peinture.Contour(dl, coin, coin + new Vector2(34f * E), Teintes.Alerte, 4f * E, 1.5f * E);
                    if (clic && plugin.Tables.ContainsKey(c.Cle)) Montrer(c.Cle, c.Id);
                }
                bas = fin.Y - 44f * E;
                var bouton = new Vector2(MathF.Floor((dedans - 8f * E) * 0.5f), 34f * E);
                var gauche = new Vector2(x + 10f * E, bas);
                AllerOuDrapeau($"##arret{i}", a, gauche, bouton, discret: true);
                if (Pieces.BoutonFantome($"##retirer{i}", Mots.Retirer, gauche + new Vector2(bouton.X + 8f * E, 0f), bouton, 14,
                        actif: t.Arrets.Count > 1, efface: true))
                {
                    prete = plugin.Retirer(t, a) ?? t;
                    return;
                }
            }
            y = fin.Y + 6f * E;
        }
        Pieces.Reserver(new Vector2(x, y), new Vector2(x + l, y + 8f * E));
    }

    /// <summary>Un arrêt sur une ligne : son numéro, son nom, l'heure qu'il a
    /// quand il en a une, et ce qu'il donne. Ce qui est sous condition se dit
    /// dessous ; seul, il se dit au bout. La zone se dit quand la liste ne la dit
    /// pas.</summary>
    private void LigneDArret(ImDrawListPtr dl, Arret a, int numero, bool choisi, Vector2 ou, float droite, float haut, bool avecZone = false)
    {
        var milieu = ou.Y + haut * E * 0.5f;
        Numero(dl, new Vector2(ou.X + 23f * E, milieu), 15f * E, numero, choisi, false, 18);
        var p = Police.Normal(13);
        var surs = a.Prises.Count(c => c.Sure);
        var autres = a.Prises.Count - surs;
        var nombre = a.Prises.Count == 0 ? string.Empty : Mots.Butin(a);
        var bout = droite - 10f * E;
        if (nombre.Length > 0) bout -= Texte.ADroite(nombre, new Vector2(bout, milieu - Texte.Hauteur(p) * 0.5f), Teintes.Encre2, p) + 10f * E;
        var x = ou.X + 48f * E;
        var (moment, bascule) = plugin.MomentDe(a.Endroit);
        var temps = TempsDe(moment, bascule);
        var dessous = avecZone ? a.Zone : temps.Length == 0 && surs > 0 && autres > 0 ? Mots.SousCondition(autres) : temps;
        var pNom = Police.Demi(14);
        var h1 = Texte.Hauteur(pNom);
        if (dessous.Length == 0)
        {
            Texte.Court(Plugin.NomDe(a), new Vector2(x, milieu - h1 * 0.5f), bout - x, Teintes.Encre, pNom);
            return;
        }
        var pPetit = Police.Normal(12);
        var y = milieu - (h1 + Texte.Hauteur(pPetit) - 2f * E) * 0.5f;
        Texte.Court(Plugin.NomDe(a), new Vector2(x, y), bout - x, Teintes.Encre, pNom);
        Texte.Court(dessous, new Vector2(x, y + h1 - 2f * E), bout - x,
            !avecZone && moment == Moment.Bref ? Teintes.Alerte : Teintes.Discret, pPetit);
    }

    /// <summary>Le rond d'un arrêt : son numéro, ou une coche quand il est
    /// fait.</summary>
    private static void Numero(ImDrawListPtr dl, Vector2 centre, float rayon, int numero, bool choisi, bool fait, int px)
    {
        if (fait)
        {
            Peinture.RondFait(dl, centre, rayon * 2f);
            return;
        }
        dl.AddCircleFilled(centre, rayon, Peinture.Col(choisi ? Teintes.Bronze : Teintes.Puits), 40);
        if (!choisi) dl.AddCircle(centre, rayon, Peinture.Col(Teintes.Bronze), 40, 1.3f * E);
        Texte.Milieu(numero.ToString(), centre - new Vector2(rayon), centre + new Vector2(rayon),
            choisi ? Teintes.SurBronze : Teintes.Encre, Police.Titre(px));
    }

    /// <summary>« Y aller » quand le plugin qui sait mener est là, le drapeau
    /// sinon.</summary>
    private void AllerOuDrapeau(string id, Arret a, Vector2 ou, Vector2 taille, bool discret)
    {
        if (plugin.PeutMener(a.Endroit))
        {
            BoutonAller(plugin, id, a.Endroit, a.Carte, Plugin.NomDe(a), ou, taille, discret: discret);
            return;
        }
        if (Pieces.BoutonFantome($"{id}-drapeau", Mots.PoserLeDrapeau, ou, taille))
            Lieux.PoserDrapeau(a.Endroit.Territoire, a.Carte, a.Endroit.X, a.Endroit.Z);
    }

    // ---------------------------------------------------------------- le plan

    /// <summary>Le plan de la zone d'un arrêt, avec ses voisins et le chemin.
    /// Rend l'arrêt cliqué.</summary>
    private int? PlanDeTournee(ImDrawListPtr dl, Vector2 min, Vector2 max, Tournee t, int choisi, bool enRoute)
    {
        Peinture.Plein(dl, min, max, Teintes.Puits, (Teintes.RondFenetre - 1f) * E, ImDrawFlags.RoundCornersNone);
        var ici = t.Arrets[choisi];
        if (plugin.Alentours.ZoneDe(ici.Endroit.Territoire, 0) is not { } zone) return null;
        if (planTourneePour != (t, zone.Territoire))
        {
            planTourneePour = (t, zone.Territoire);
            planTournee.Recadrer();
        }
        var rangs = Enumerable.Range(0, t.Arrets.Count).Where(i => t.Arrets[i].Endroit.Territoire == zone.Territoire).ToList();
        Place? place = enRoute && plugin.Territoire == zone.Territoire ? plugin.PlaceSur(zone) : null;
        var main = planTournee.Tenir("##plan-tournee", min, max, () =>
            rangs.SelectMany(i => t.Arrets[i].De is { } de ? new[] { t.Arrets[i].Ou, de } : [t.Arrets[i].Ou]));

        dl.PushClipRect(min, max, true);
        if (Images.DuJeu(zone.Plan) is { } plan)
            Peinture.Image(dl, plan, planTournee.Sur(Vector2.Zero), planTournee.Sur(Vector2.One), Vector2.Zero, Vector2.One, Teintes.Carte);
        Peinture.Vignette(dl, min, max, 60f * E, 0.75f);

        foreach (var i in rangs)
            if (t.Arrets[i].De is { } de)
            {
                Peinture.Trait(dl, planTournee.Sur(de), planTournee.Sur(t.Arrets[i].Ou), Teintes.Alpha(Teintes.Voile, 0.8f), 5f * E);
                Peinture.Pointilles(dl, planTournee.Sur(de), planTournee.Sur(t.Arrets[i].Ou), Teintes.SurOnglet, 7f * E, 1.4f * E);
            }
        var cote = 30f * E;
        foreach (var i in rangs)
            if (t.Arrets[i] is { DEtherite: true, De: { } e })
                Images.Poser(dl, Images.Etherite, planTournee.Sur(e) - new Vector2(cote * 0.5f), cote, 1f, 0f);
        if (place is { } moi && Images.Icone(Images.Joueur) is { } fleche)
            Peinture.ImageTournee(dl, fleche, planTournee.Sur(moi.Ou), 34f * E, new Vector2(MathF.Sin(moi.Cap), MathF.Cos(moi.Cap)));

        var rayon = 18f * E;
        int? vise = null;
        if (main.Dessus && !enRoute)
            foreach (var i in rangs)
                if (Vector2.Distance(ImGui.GetIO().MousePos, planTournee.Sur(t.Arrets[i].Ou)) <= rayon) vise = i;
        foreach (var i in rangs.OrderBy(i => i == choisi))
        {
            var centre = planTournee.Sur(t.Arrets[i].Ou);
            var fait = enRoute && i < t.Rang;
            var oui = i == choisi && !fait;
            if (oui) Peinture.Lueur(dl, centre - new Vector2(rayon), centre + new Vector2(rayon), rayon, Teintes.BronzeHaut, 0.32f, 10f * E);
            Numero(dl, centre, rayon, i + 1, oui, fait, 20);
            if (oui) dl.AddCircle(centre, rayon, Peinture.Col(Teintes.SurOnglet), 40, 2f * E);
            else if (vise == i) dl.AddCircle(centre, rayon, Peinture.Col(Teintes.BronzeHaut), 40, 2f * E);
        }
        dl.PopClipRect();
        Peinture.FiletDroit(dl, max.X - 1f, min.Y, max.Y);
        if (vise is not { } sous) return null;
        ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        if (!main.Tenue) Pieces.Bulle(Plugin.NomDe(t.Arrets[sous]));
        return main.Clic ? vise : null;
    }

    // --------------------------------------------------------------- en route

    private void TourneeEnRoute(Vector2 min, Vector2 max, Tournee t)
    {
        var dl = ImGui.GetWindowDrawList();
        var rang = Math.Min(t.Rang, t.Arrets.Count - 1);
        var arret = t.Arrets[rang];
        var compteur = plugin.CompteurDe(t, arret);
        if (compteur is not null) plugin.Compteurs.Regarder(compteur.Id, plugin.Instant, 30);
        var ou = compteur is null ? null : plugin.Compteurs.De(compteur.Id);

        // Ce qui reste : du temps, ou des récoltes quand c'est elles qu'on
        // compte.
        var reste = t.Finie ? string.Empty
            : t.Duree > 0 ? Mots.TempsRond(t.SecondesRestantes(plugin.Instant))
            : compteur is not null && ou is { But: > 0 } a ? Mots.NUnites(compteur.Cle, (int)(a.But - Math.Min(a.Fait, a.But))) : string.Empty;
        var finBandeau = new Vector2(max.X, min.Y + 78f * E);
        var milieu = (min.Y + finBandeau.Y) * 0.5f;
        var lReste = reste.Length == 0 ? 0f
            : Texte.LargeurTitre(reste, 28) + 12f * E + Texte.Mesurer(Mots.EncoreMot, Police.Normal(14)).X;
        Bandeau(dl, min, finBandeau, arret.Endroit.Territoire, arret.Zone, lReste + 20f * E);
        if (reste.Length > 0)
        {
            var bout = max.X - 18f * E - Texte.LargeurTitre(reste, 28);
            Texte.Titre(reste, new Vector2(bout, milieu - Texte.Hauteur(Police.Titre(28)) * 0.5f), Teintes.Encre, 28);
            Texte.ADroite(Mots.EncoreMot, new Vector2(bout - 12f * E, milieu - Texte.Hauteur(Police.Normal(14)) * 0.5f), Teintes.Encre, Police.Normal(14));
        }

        var hautCorps = finBandeau.Y + 54f * E;
        Peinture.Plein(dl, new Vector2(min.X, finBandeau.Y), new Vector2(max.X, hautCorps), Teintes.Bandeau);
        Peinture.FiletBas(dl, min.X, max.X, hautCorps - 1f);
        Progression(dl, t, new Vector2(min.X + 14f * E, finBandeau.Y), max.X - 14f * E, 54f * E);

        var lCarte = LargeurDuPlan(max.X - min.X);
        PlanDeTournee(dl, new Vector2(min.X, hautCorps), new Vector2(min.X + lCarte, max.Y), t, rang, true);
        ImGui.SetCursorScreenPos(new Vector2(min.X + lCarte, hautCorps));
        using var liste = ImRaii.Child("##tournee-route", new Vector2(max.X - min.X - lCarte, max.Y - hautCorps));
        if (!liste) return;
        var ici = ImGui.GetWindowDrawList();
        var x = ImGui.GetCursorScreenPos().X + 14f * E;
        var y = ImGui.GetCursorScreenPos().Y + 12f * E;
        var l = max.X - min.X - lCarte - 28f * E;
        y = (t.Finie ? CarteDeFin(ici, t, new Vector2(x, y), l) : CarteDeLArret(ici, t, arret, new Vector2(x, y), l)) + 10f * E;
        if (compteur is not null) y = CarteDuCompteur(ici, compteur, ou, new Vector2(x, y), l) + 10f * E;
        for (var i = t.Rang + 1; i < Math.Min(t.Rang + 3, t.Arrets.Count); i++)
        {
            var coin = new Vector2(x, y);
            Peinture.Carte(ici, coin, coin + new Vector2(l, 44f * E), Teintes.RondTuile * E);
            LigneDArret(ici, t.Arrets[i], i + 1, false, coin, x + l, 44f, avecZone: true);
            y += 50f * E;
        }
        Pieces.Reserver(new Vector2(x, y), new Vector2(x + l, y + 6f * E));
    }

    /// <summary>Un trait par arrêt, et ce qui est pris.</summary>
    private static void Progression(ImDrawListPtr dl, Tournee t, Vector2 ou, float droite, float haut)
    {
        var p = Police.Demi(14);
        var milieu = ou.Y + haut * 0.5f;
        var mot = t.Total + t.SousCondition > 0 ? Mots.PrisesSur(t, GenreDe(t))
            : Mots.ArretSeul(Math.Min(t.Rang + 1, t.Arrets.Count), t.Arrets.Count);
        var bout = droite - Texte.ADroite(mot, new Vector2(droite, milieu - Texte.Hauteur(p) * 0.5f), Teintes.Encre, p) - 24f * E;
        var ecart = 4f * E;
        var l = (bout - ou.X - ecart * (t.Arrets.Count - 1)) / t.Arrets.Count;
        for (var i = 0; i < t.Arrets.Count; i++)
        {
            var a = new Vector2(ou.X + i * (l + ecart), milieu - 4f * E);
            Peinture.Plein(dl, a, a + new Vector2(MathF.Max(2f * E, l), 8f * E),
                i < t.Rang ? Teintes.Bien : i == t.Rang ? Teintes.BronzeHaut : Teintes.Piste, 4f * E);
        }
    }

    private float CarteDeLArret(ImDrawListPtr dl, Tournee t, Arret a, Vector2 ou, float large)
    {
        const float H = 30f;
        var (moment, bascule) = plugin.MomentDe(a.Endroit);
        var temps = TempsDe(moment, bascule);
        var hTitre = Texte.Hauteur(Police.Titre(22));
        var petit = Police.Normal(13);
        var fin = new Vector2(ou.X + large,
            ou.Y + 10f * E + hTitre + (temps.Length > 0 ? Texte.Hauteur(petit) + 2f * E : 0f) + 6f * E + a.Prises.Count * H * E + 8f * E + 38f * E + 12f * E);
        Peinture.Carte(dl, ou, fin, Teintes.RondTuile * E, Teintes.Bandeau, Teintes.Bronze);
        var x = ou.X + 12f * E;
        var droite = fin.X - 12f * E;
        var y = ou.Y + 10f * E;
        var lSur = Texte.ADroite(Mots.NSur(t.Rang + 1, t.Arrets.Count), new Vector2(droite, y + (hTitre - Texte.Hauteur(petit)) * 0.5f + 2f * E), Teintes.Encre2, petit);
        Texte.TitreCourt(Plugin.NomDe(a), new Vector2(x, y), droite - x - lSur - 10f * E, Teintes.Encre, 22);
        y += hTitre;
        if (temps.Length > 0)
        {
            Texte.Court(temps, new Vector2(x, y), droite - x, moment == Moment.Bref ? Teintes.Alerte : Teintes.Discret, petit);
            y += Texte.Hauteur(petit) + 2f * E;
        }
        y += 6f * E;
        var pNom = Police.Normal(14);
        for (var i = 0; i < a.Prises.Count; i++)
        {
            var c = a.Prises[i];
            var fait = t.EstPrise(c);
            var centre = y + H * E * 0.5f;
            var clic = Pieces.Zone($"##a-prendre{i}", new Vector2(x, y), new Vector2(droite - x, H * E)).Clic;
            Images.Poser(dl, c.Icone, new Vector2(x, centre - 12.5f * E), 25f * E, fait ? 0.5f : 1f, 3f);
            var lCondition = c.Sure || fait ? 0f
                : Texte.ADroite(Mots.ConditionDe(c.Condition), new Vector2(droite - 28f * E, centre - Texte.Hauteur(petit) * 0.5f), Teintes.Alerte, petit) + 10f * E;
            Texte.Court(c.Nom, new Vector2(x + 34f * E, centre - Texte.Hauteur(pNom) * 0.5f), droite - x - 64f * E - lCondition,
                fait ? Teintes.Discret : Teintes.Encre, pNom);
            var case_ = new Vector2(droite - 18f * E, centre - 9f * E);
            if (fait)
            {
                Peinture.Plein(dl, case_, case_ + new Vector2(18f * E), Teintes.Bien, 3f * E);
                Peinture.Coche(dl, case_ + new Vector2(9f * E), 13f * E, Teintes.SurBronze);
            }
            else
            {
                Peinture.Contour(dl, case_, case_ + new Vector2(18f * E), Teintes.Bronze, 3f * E);
            }
            if (clic && plugin.Tables.ContainsKey(c.Cle)) Montrer(c.Cle, c.Id);
            y += H * E;
        }
        y += 8f * E;
        var mener = plugin.PeutMener(a.Endroit);
        var aCote = new Vector2(Pieces.LargeurBouton(mener ? Mots.SArreter : Mots.PoserLeDrapeau, 13f, 14), 38f * E);
        var suivant = new Vector2(droite - x - aCote.X - 8f * E, 38f * E);
        AllerOuDrapeau("##en-route", a, new Vector2(x + suivant.X + 8f * E, y), aCote, discret: true);
        if (Pieces.BoutonOr("##suivant", t.Ensuite is null ? Mots.Finir : Mots.ArretSuivant, new Vector2(x, y), suivant, 15)) plugin.ArretSuivant();
        return fin.Y;
    }

    private float CarteDeFin(ImDrawListPtr dl, Tournee t, Vector2 ou, float large)
    {
        var hTitre = Texte.Hauteur(Police.Titre(22));
        var p = Police.Normal(14);
        var fin = new Vector2(ou.X + large, ou.Y + 12f * E + hTitre + 6f * E + (t.Total + t.SousCondition > 0 ? Texte.Hauteur(p) + 12f * E : 6f * E) + 38f * E + 12f * E);
        Peinture.Carte(dl, ou, fin, Teintes.RondTuile * E, Teintes.Bandeau, Teintes.Bronze);
        var x = ou.X + 14f * E;
        var l = large - 28f * E;
        Texte.TitreCourt(Mots.TourneeFinie, new Vector2(x, ou.Y + 12f * E), l, Teintes.Encre, 22);
        if (t.Total + t.SousCondition > 0) Texte.Court(Mots.PrisesSur(t, GenreDe(t)), new Vector2(x, ou.Y + 18f * E + hTitre), l, Teintes.Encre, p);
        if (Pieces.BoutonOr("##refaire", Mots.EnRefaireUne, new Vector2(x, fin.Y - 50f * E), new Vector2(l, 38f * E), 15))
        {
            plugin.FinirTournee();
            volet = Volet.Choix;
        }
        return fin.Y;
    }

    /// <summary>Le succès que l'arrêt fait avancer : son nom, sa jauge et ses
    /// nombres, dès que le jeu les a dits.</summary>
    private static float CarteDuCompteur(ImDrawListPtr dl, Compteur c, Avancement? ou, Vector2 min, float large)
    {
        var fin = min + new Vector2(large, 52f * E);
        Peinture.Carte(dl, min, fin, Teintes.RondTuile * E);
        Images.Poser(dl, c.Icone, min + new Vector2(10f, 9f) * E, 34f * E, 1f, 4f);
        var x = min.X + 54f * E;
        var droite = fin.X - 11f * E;
        Texte.Court(c.Nom, new Vector2(x, min.Y + 7f * E), droite - x, Teintes.Encre, Police.Demi(13));
        LigneDAvancement(dl, c, ou, new Vector2(x, min.Y + 27f * E), droite);
        return fin.Y;
    }

    private static void LigneDAvancement(ImDrawListPtr dl, Compteur c, Avancement? ou, Vector2 min, float droite)
    {
        var p = Police.Normal(13);
        var connu = ou is { But: > 0 };
        var mot = connu ? Mots.Sur((int)ou!.Value.Fait, c.But) : "…";
        var l = Texte.ADroite(mot, new Vector2(droite, min.Y), Teintes.Encre2, p);
        Peinture.Jauge(dl, new Vector2(min.X, min.Y + Texte.Hauteur(p) * 0.5f - 2.5f * E), droite - min.X - l - 10f * E, 5f * E,
            connu ? ou!.Value.Fait / (float)c.But : 0f, Teintes.Bronze);
    }
}
