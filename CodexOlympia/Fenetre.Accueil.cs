using System.Numerics;
using CodexOlympia.Ui;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace CodexOlympia;

/// <summary>
/// L'accueil (PLG-R42) : qui je suis, ce qui attend d'être envoyé avec son seul
/// bouton, où en sont mes collections, et ce qu'il reste à ouvrir en jeu.
/// </summary>
public sealed partial class Fenetre
{
    private const float MargeAccueil = 18f;

    private void PageAccueil(Vector2 min, Vector2 max)
    {
        if (plugin.ContentId == 0)
        {
            Attente(min, max, Mots.PasDePerso);
            return;
        }
        plugin.LireEnArrivant();

        var dl = ImGui.GetWindowDrawList();
        var finBandeau = new Vector2(max.X, min.Y + 200f * E);
        Tete(dl, min, finBandeau);
        var y = Nouveautes(dl, new Vector2(min.X, finBandeau.Y), max.X);

        ImGui.SetCursorScreenPos(new Vector2(min.X, y));
        using var bas = ImRaii.Child("##accueil-bas", new Vector2(max.X - min.X, max.Y - y));
        if (bas) Bas(max.X - min.X, max.Y - y);
    }

    // ------------------------------------------------------------- le bandeau

    private void Tete(ImDrawListPtr dl, Vector2 min, Vector2 max)
    {
        FondDeZone(dl, plugin.Ici, min, max, new Vector2(0.6f, 0.52f));
        Peinture.VoileLarge(dl, min, max, (0f, 0.94f), (0.42f, 0.86f), (0.78f, 0.12f), (1f, 0.12f));

        var x = min.X + MargeAccueil * E;
        var milieu = (min.Y + max.Y) * 0.5f;

        // Pas de portrait, pas de trou ni de mot d'excuse (PLG-R43).
        if (plugin.Visage.Image is { } portrait)
        {
            var taille = new Vector2(102f, 164f) * E;
            var coin = new Vector2(x, milieu - taille.Y * 0.5f);
            Peinture.Plein(dl, coin, coin + taille, Teintes.Puits, Teintes.RondTuile * E);
            Peinture.ImageCouvrante(dl, portrait, coin, coin + taille, new Vector2(0.5f, 0.12f), Teintes.RondTuile * E);
            Peinture.Contour(dl, coin, coin + taille, Teintes.BronzeHaut, Teintes.RondTuile * E);
            x += taille.X + 18f * E;
        }

        var encart = 250f * E;
        var droite = max.X - MargeAccueil * E;
        var avecEncart = droite - encart - 18f * E - x >= 300f * E && plugin.Environs() is not null;
        if (avecEncart) Encart(dl, new Vector2(droite - encart, max.Y), encart);
        Identite(dl, x, MathF.Min(420f * E, (avecEncart ? droite - encart - 18f * E : droite) - x), milieu);
    }

    /// <summary>Le nom, où l'on en est, et le geste du moment.</summary>
    private void Identite(ImDrawListPtr dl, float x, float large, float milieu)
    {
        var (nom, monde) = plugin.Personnage;
        if (plugin.Visage.Qui is { Monde.Length: > 0 } q && monde.Length == 0) monde = q.Monde;
        var hNom = Texte.Hauteur(Police.Titre(38));
        var hMonde = Texte.Hauteur(Police.Normal(14));
        var hPhrase = Texte.Hauteur(Police.Demi(18));
        var hNote = Texte.Hauteur(Police.Normal(13));
        var note = Avertissement();
        var total = hNom + hMonde + 9f * E + hPhrase + (note is null ? 0f : hNote) + 10f * E + 42f * E;

        var y = milieu - total * 0.5f;
        Texte.TitreCourt(nom, new Vector2(x, y), large, Teintes.Encre, 38);
        y += hNom;
        Texte.Court(monde, new Vector2(x, y), large, Teintes.Encre2, Police.Normal(14));
        y += hMonde + 9f * E;
        Texte.Court(Phrase(), new Vector2(x, y), large, Teintes.Encre, Police.Demi(18));
        y += hPhrase;
        if (note is { } n)
        {
            Texte.Court(n.Mot, new Vector2(x, y), large, n.Teinte, Police.Normal(13));
            Pieces.Reserver(new Vector2(x, y), new Vector2(x + large, y + hNote));
            Pieces.Infobulle(n.Mot);
            y += hNote;
        }
        Gestes(dl, new Vector2(x, y + 10f * E), large);
    }

    /// <summary>Où l'on en est, en une phrase.</summary>
    private string Phrase()
    {
        if (plugin.LectureEnCours)
        {
            var quoi = plugin.EnCours;
            var nom = plugin.Catalogue?.Affichees.FirstOrDefault(c => Plugin.EtapeDe(c.Cle) == quoi)?.Nom;
            return nom is null ? Mots.OnRecupere : Mots.LireDe(nom.ToLowerInvariant());
        }
        if (plugin.Catalogue?.Pret != true) return Mots.PasDeCatalogue;
        if (plugin.Jeton.Length == 0) return Mots.PasRelie;
        if (plugin.EnvoiEnCours) return Mots.EnvoiParti + Points();
        if (plugin.Releves.Count == 0) return Mots.PasEncoreLu;
        if (plugin.EnVerification) return Mots.JeVerifie + Points();
        var neuf = Neuf;
        return neuf > 0 ? Mots.NeufAEnvoyer(neuf) : Mots.ToutAJour;
    }

    /// <summary>Ce qui mérite un mot de plus : un envoi refusé, un jeton qui
    /// remplit une autre fiche, ou ce que l'application laisse à
    /// trancher.</summary>
    private (string Mot, Vector4 Teinte)? Avertissement()
    {
        if (plugin.Dernier is { Ok: false } rate) return (rate.Message, Teintes.Alerte);
        if (plugin.JetonDUnAutre is { } autre) return (Mots.JetonDUnAutre(autre), Teintes.Alerte);
        if (plugin.Dernier is { Ok: true, Ecarts.Count: > 0 } fait)
            return ($"{Mots.ATrancher} : "
                    + string.Join(", ", fait.Ecarts.Select(a => $"{Mots.Nb(a.Value)} {Lisible(a.Key)}")), Teintes.BronzeHaut);
        return null;
    }

    private void Gestes(ImDrawListPtr dl, Vector2 ou, float large)
    {
        const float H = 42f;
        if (plugin.LectureEnCours)
        {
            var part = plugin.AFaire > 0 ? (float)plugin.Faites / plugin.AFaire : 0f;
            var compte = $"{plugin.Faites} / {plugin.AFaire}";
            var l = MathF.Min(300f * E, large - 70f * E);
            var y = ou.Y + (H - 8f) * 0.5f * E;
            Peinture.Jauge(dl, new Vector2(ou.X, y), l, 8f * E, Mouvement.Vers("##lecture", part), Teintes.BronzeHaut);
            Texte.A(compte, new Vector2(ou.X + l + 10f * E, y + 4f * E - Texte.Hauteur(Police.Demi(13)) * 0.5f),
                Teintes.Encre2, Police.Demi(13));
            return;
        }
        if (plugin.Catalogue?.Pret != true)
        {
            if (Fantome("##reessayer", Mots.Reessayer, ref ou)) plugin.RechargerCatalogue();
            return;
        }
        if (plugin.Jeton.Length == 0)
        {
            if (Or("##relier", Mots.Relier, ref ou)) Relier();
            return;
        }
        if (plugin.Releves.Count == 0)
        {
            if (Or("##lire", Mots.Etape3Geste, ref ou)) plugin.RegarderAJour();
            return;
        }
        var libre = !plugin.EnvoiEnCours && !plugin.EnVerification;
        if (Neuf > 0)
        {
            if (Or("##envoyer", Mots.EnvoyerCourt, ref ou, libre)) plugin.Envoyer();
            Pieces.Infobulle(libre ? Mots.RienNePart : string.Empty);
            if (Fantome("##relire", Mots.RelireLesCollections, ref ou, libre)) plugin.RegarderAJour();
            return;
        }
        if (Fantome("##relire", Mots.RelireLesCollections, ref ou, libre)) plugin.RegarderAJour();
        // Le plugin ne voit pas ce qui se decoche sur le site : sans ce geste,
        // il croirait avoir deja tout envoye et ne renverrait jamais (PLG-R58).
        if (!libre) return;
        var p = Police.Normal(13);
        if (Pieces.Lien("##renvoyer", Mots.ToutRenvoyer,
                new Vector2(ou.X + 6f * E, ou.Y + (H * E - Texte.Hauteur(p)) * 0.5f), p))
            plugin.Envoyer();
        Pieces.Infobulle(Mots.ToutRenvoyerAide);

        bool Or(string id, string mot, ref Vector2 a, bool actif = true)
        {
            var taille = new Vector2(Pieces.LargeurBouton(mot, 24f, 15, true), H * E);
            var clic = Pieces.BoutonOr(id, mot, a, taille, 15, actif);
            a.X += taille.X + 8f * E;
            return clic;
        }

        bool Fantome(string id, string mot, ref Vector2 a, bool actif = true)
        {
            var taille = new Vector2(Pieces.LargeurBouton(mot, 16f, 14), H * E);
            var clic = Pieces.BoutonFantome(id, mot, a, taille, 14, actif);
            a.X += taille.X + 8f * E;
            return clic;
        }
    }

    /// <summary>Ce qu'il y a autour, en un coup d'œil : la zone, et combien de
    /// choses de chaque genre.</summary>
    private void Encart(ImDrawListPtr dl, Vector2 basGauche, float large)
    {
        if (plugin.Environs() is not { } env) return;
        var hNom = Texte.Hauteur(Police.Titre(20));
        var h = (11f + 8f + 24f + 8f + 32f + 11f) * E + hNom;
        var ou = new Vector2(basGauche.X, basGauche.Y - MargeAccueil * E - h);
        var fin = ou + new Vector2(large, h);
        Peinture.Carte(dl, ou, fin, Teintes.RondBloc * E, Teintes.Alpha(Teintes.Voile, 0.86f));
        var x = ou.X + 13f * E;
        var dedans = large - 26f * E;
        var y = ou.Y + 11f * E;
        Texte.TitreCourt(env.Zone.Nom, new Vector2(x, y), dedans, Teintes.Encre, 20);
        y += hNom + 8f * E;

        var presents = Alentours.Cherchables.Where(g => env.Comptes[(int)g] > 0).ToList();
        var p = Police.Gras(14);
        var hTexte = Texte.Hauteur(p);
        if (presents.Count == 0)
        {
            Texte.Court(MotDeZoneVide(env), new Vector2(x, y + (24f * E - hTexte) * 0.5f), dedans, Teintes.Encre2, Police.Normal(14));
        }
        else
        {
            var largeurs = presents.Select(g => 29f * E + Texte.Mesurer(Mots.Nb(env.Comptes[(int)g]), p).X).ToList();
            var ecart = presents.Count > 1
                ? MathF.Min(26f * E, (dedans - largeurs.Sum()) / (presents.Count - 1))
                : 0f;
            var a = x;
            for (var i = 0; i < presents.Count; i++)
            {
                var g = presents[i];
                Images.Poser(dl, SymboleDe(g), new Vector2(a, y), 24f * E);
                Texte.A(Mots.Nb(env.Comptes[(int)g]), new Vector2(a + 29f * E, y + (24f * E - hTexte) * 0.5f), Teintes.Encre, p);
                Pieces.Reserver(new Vector2(a, y), new Vector2(a + largeurs[i], y + 24f * E));
                Pieces.Infobulle(Mots.NomGenre(g));
                a += largeurs[i] + ecart;
            }
        }
        y += 32f * E;
        if (Pieces.BoutonFantome("##voir-autour", Mots.VoirAutour, new Vector2(x, y), new Vector2(dedans, 32f * E), 13))
            AllerAutour();
    }

    private static uint SymboleDe(Genre g) => g switch
    {
        Genre.Vue => Images.Vue,
        Genre.Vent => Images.Vent,
        Genre.Peche => Images.Peche,
        Genre.Recolte => Images.Botaniste,
        _ => Images.TripleTriade,
    };

    // ---------------------------------------------------------- les nouveautés

    /// <summary>Ce qui attend d'être envoyé (PLG-R38), avant le bouton qui
    /// l'envoie ; puis ce qui vient de partir. Rend la hauteur où la suite
    /// commence.</summary>
    private float Nouveautes(ImDrawListPtr dl, Vector2 ou, float droite)
    {
        var neuf = Neuf;
        IReadOnlyList<Chose> liste;
        int total;
        string titre;
        if (neuf > 0)
        {
            // Le premier envoi porte toute la vie du personnage : en montrer
            // trois au hasard n'apprendrait rien.
            if (plugin.JamaisEnvoye || plugin.Jeton.Length == 0) return ou.Y;
            (liste, total, titre) = (plugin.Neuves(12), neuf, Mots.ViensDObtenir);
        }
        else
        {
            (liste, total, titre) = (plugin.DernierEnvoi, plugin.DernierEnvoiTotal, Mots.VientDEtreEnvoye);
        }
        if (liste.Count == 0) return ou.Y;

        const float Ecart = 8f, H = 60f;
        var x = ou.X + MargeAccueil * E;
        var large = droite - MargeAccueil * E - x;
        var y = ou.Y + 12f * E;
        Texte.Titre(titre, new Vector2(x, y), Teintes.Encre, 20);
        var hTitre = Texte.Hauteur(Police.Titre(20));
        var colonnes = Math.Max(1, (int)((large + Ecart * E) / ((240f + Ecart) * E)));
        var montrees = Math.Min(colonnes, liste.Count);
        if (total > montrees)
        {
            var p = Police.Normal(13);
            var mot = Mots.EtAutres(total - montrees);
            var hMot = Texte.Hauteur(p);
            var l = Texte.ADroite(mot, new Vector2(x + large, y + hTitre - hMot - 2f * E), Teintes.Discret, p);
            Pieces.Reserver(new Vector2(x + large - l, y), new Vector2(x + large, y + hTitre));
            if (ImGui.IsItemHovered()) Pieces.Bulle(DetailDuNeuf(liste, neuf));
        }
        y += hTitre + 8f * E;

        var lCarte = (large - Ecart * E * (colonnes - 1)) / colonnes;
        for (var i = 0; i < montrees; i++)
        {
            var c = liste[i];
            var a = new Vector2(x + i * (lCarte + Ecart * E), y);
            var fin = a + new Vector2(lCarte, H * E);
            var g = Pieces.Zone($"##neuf{i}", a, new Vector2(lCarte, H * E));
            var chaud = Mouvement.Survol($"##neuf{i}#survol", g.Dessus);
            Peinture.Carte(dl, a, fin, Teintes.RondTuile * E,
                Teintes.Eclaircir(Teintes.Puits, chaud * 0.05f), Teintes.Bronze);
            Images.Poser(dl, c.Icone, a + new Vector2(7f * E), 46f * E);
            var tx = a.X + 64f * E;
            var lt = fin.X - 10f * E - tx;
            var h1 = Texte.Hauteur(Police.Demi(15));
            var h2 = Texte.Hauteur(Police.Normal(13));
            var ty = a.Y + (H * E - h1 - h2 + 3f * E) * 0.5f;
            Texte.Court(c.Nom, new Vector2(tx, ty), lt, Teintes.Encre, Police.Demi(15));
            Texte.Court(Sorte(c), new Vector2(tx, ty + h1 - 3f * E), lt, Teintes.Discret, Police.Normal(13));
            if (g.Clic) Montrer(c.Cle, c.Id);
        }
        return y + H * E;
    }

    /// <summary>Ce qu'est une chose, au singulier : « Monture ».</summary>
    private string Sorte(Chose c) =>
        c.Cle == "exploration"
            ? c.Id >= Photo.IdCourants ? Mots.VentUn : Mots.VueUne
            : plugin.Catalogue?.Declaration(c.Cle)?.NomUn ?? string.Empty;

    /// <summary>Tout ce qui attend, collection par collection : huit noms
    /// chacune, et combien d'autres.</summary>
    private string DetailDuNeuf(IReadOnlyList<Chose> parties, int neuf)
    {
        const int ParCollection = 8;
        if (neuf == 0) return string.Join("\n", parties.Select(c => c.Nom));
        var cat = plugin.Catalogue;
        var lignes = new List<string>();
        foreach (var (cle, ids) in plugin.Nouveautes())
        {
            var noms = ids.Take(ParCollection).Select(id => cat?.Nom(cle, id) ?? $"#{id}");
            var suite = ids.Count > ParCollection ? " " + Mots.EtAutres(ids.Count - ParCollection) : string.Empty;
            lignes.Add($"{Lisible(cle)} ({Mots.Nb(ids.Count)}) : {string.Join(", ", noms)}{suite}");
        }
        return string.Join("\n", lignes);
    }

    // ------------------------------------------- les collections, et à ouvrir

    /// <summary>Le bas de l'accueil : mes collections à gauche, ce qu'il reste à
    /// ouvrir en jeu à droite. Quand tout est lu, mes collections prennent toute
    /// la place.</summary>
    private void Bas(float large, float haut)
    {
        var dl = ImGui.GetWindowDrawList();
        var ou = ImGui.GetCursorScreenPos() + new Vector2(MargeAccueil, 14f) * E;
        var dedans = large - 2f * MargeAccueil * E;
        var dispo = haut - 28f * E;
        var aOuvrir = AOuvrir();
        var droite = aOuvrir.All(a => a.Lue) ? 0f : Math.Clamp(dedans * 0.323f, 220f * E, 270f * E);
        var gauche = dedans - (droite > 0f ? droite + 18f * E : 0f);
        MesCollections(dl, ou, gauche, dispo);
        if (droite > 0f) ResteAOuvrir(dl, new Vector2(ou.X + gauche + 18f * E, ou.Y), droite, dispo, aOuvrir);
    }

    private void MesCollections(ImDrawListPtr dl, Vector2 ou, float large, float dispo)
    {
        const float Ecart = 7f, H = 50f;
        var rubriques = Rubriques;
        Texte.Titre(Mots.TesCollections, ou, Teintes.Encre, 20);
        var hTitre = Texte.Hauteur(Police.Titre(20));
        if (rubriques.Count > 0)
        {
            var p = Police.Normal(13);
            var mot = Mots.VoirLes(rubriques.Count);
            if (Pieces.Lien("##voir-toutes", mot,
                    new Vector2(ou.X + large - Texte.Mesurer(mot, p).X, ou.Y + hTitre - Texte.Hauteur(p) - 1f * E), p))
                page = Page.Collections;
        }
        var y = ou.Y + hTitre + 8f * E;
        var colonnes = Math.Max(2, (int)((large + Ecart * E) / ((170f + Ecart) * E)));
        var rangees = Math.Max(2, (int)((dispo - hTitre - 8f * E + Ecart * E) / ((H + Ecart) * E)));
        var l = (large - Ecart * E * (colonnes - 1)) / colonnes;
        for (var i = 0; i < Math.Min(rubriques.Count, colonnes * rangees); i++)
            Tuile(dl, rubriques[i],
                new Vector2(ou.X + i % colonnes * (l + Ecart * E), y + i / colonnes * ((H + Ecart) * E)),
                new Vector2(l, H * E));
    }

    /// <summary>Une rubrique de l'accueil : son icône, son compte et sa jauge. Un
    /// clic l'ouvre.</summary>
    private void Tuile(ImDrawListPtr dl, Rubrique r, Vector2 ou, Vector2 taille)
    {
        var fin = ou + taille;
        var g = Pieces.Zone($"##tuile-{r.Cle}", ou, taille);
        Pieces.Infobulle(Aide(r));
        var chaud = Mouvement.Survol($"##tuile-{r.Cle}#survol", g.Dessus);
        Peinture.Carte(dl, ou, fin, Teintes.RondTuile * E, Teintes.Eclaircir(Teintes.Puits, chaud * 0.05f),
            Vector4.Lerp(Teintes.Filet, Teintes.Bronze, chaud));

        var n = Compter(r);
        Images.Poser(dl, r.Icone, ou + new Vector2(7f, 8f) * E, 34f * E, n is null ? 0.5f : 1f);
        var x = ou.X + 49f * E;
        var large = fin.X - 9f * E - x;
        var petit = Police.Normal(12);
        var (mot, teinte) = MotDuCompte(r, n);
        var lMot = Texte.Mesurer(mot, petit).X;
        var h1 = Texte.Hauteur(Police.Demi(13));
        var y = ou.Y + (taille.Y - h1 - 2f * E - 5f * E) * 0.5f;
        Texte.Court(r.Nom, new Vector2(x, y), large - lMot - 6f * E, n is null ? Teintes.Encre2 : Teintes.Encre, Police.Demi(13));
        Texte.A(mot, new Vector2(fin.X - 9f * E - lMot, y + h1 - Texte.Hauteur(petit) - 0.5f * E), teinte, petit);
        Peinture.Jauge(dl, new Vector2(x, y + h1 + 2f * E), large, 5f * E,
            Mouvement.Vers($"##tuile-{r.Cle}#part", n?.Part ?? 0f), Teintes.Avancement(n?.Fait ?? 0, n?.Lisibles ?? 0));
        if (g.Clic)
        {
            page = Page.Collections;
            galerieRecherche = string.Empty;
            Choisir(r.Membres[0].Cle);
        }
    }

    /// <summary>Le compte d'une rubrique, en mots : ce qu'on a sur ce qui se
    /// compte, « fini », ou ce qu'on attend encore.</summary>
    private (string Mot, Vector4 Teinte) MotDuCompte(Rubrique r, Compte? n)
    {
        if (n is not null)
            return n.Fini
                ? (Mots.Fini, Teintes.Bien)
                : (Mots.GalerieCompte(n.Fait, n.Lisibles), Teintes.Discret);
        if (r.Comptees.Any(c => plugin.EnFile(c.Cle)))
            return (r.Comptees.Any(c => Plugin.EtapeDe(c.Cle) == plugin.EnCours) ? Mots.Lecture + Points() : "…",
                Teintes.Discret);
        return (plugin.Releves.Count == 0 ? "…" : Mots.NonLu, Teintes.Discret);
    }

    private readonly record struct Attendue(string Cle, string Nom, uint Icone, bool Lue);

    /// <summary>Les collections que le jeu ne charge qu'à l'ouverture de leur
    /// fenêtre (PLG-R34), et celles qui n'ont pas pu être lues cette fois-ci : ce
    /// qui manque d'abord. Une rubrique de plusieurs collections ne fait qu'une
    /// ligne.</summary>
    private List<Attendue> AOuvrir()
    {
        var sortie = new List<Attendue>();
        foreach (var r in Rubriques)
        {
            Attendue? retenue = null;
            foreach (var c in r.Comptees)
            {
                var releve = ReleveDe(c.Cle);
                if (releve?.Illisible == true) continue;
                var bloquee = releve?.Empeche is not null;
                if (!c.AOuvrir && !bloquee) continue;
                var ligne = new Attendue(c.Cle, r.Nom, r.Icone, releve is { Empeche: null });
                if (retenue is null || (retenue.Value.Lue && !ligne.Lue)) retenue = ligne;
            }
            if (retenue is { } a) sortie.Add(a);
        }
        return [.. sortie.OrderBy(a => a.Lue)];
    }

    private void ResteAOuvrir(ImDrawListPtr dl, Vector2 ou, float large, float dispo, List<Attendue> liste)
    {
        const float H = 50f, Ecart = 7f;
        Texte.TitreCourt(Mots.AOuvrirUneFois, ou, large, Teintes.Encre, 20);
        var y = ou.Y + Texte.Hauteur(Police.Titre(20)) + 8f * E;
        // Ce qui manque se montre toujours ; ce qui est lu, tant qu'il reste de
        // la place.
        var place = Math.Max(liste.Count(a => !a.Lue), (int)((ou.Y + dispo - y + Ecart * E) / ((H + Ecart) * E)));
        foreach (var a in liste.Take(place))
        {
            var min = new Vector2(ou.X, y);
            var max = min + new Vector2(large, H * E);
            Peinture.Carte(dl, min, max, Teintes.RondTuile * E);
            Pieces.Reserver(min, max);
            var releve = ReleveDe(a.Cle);
            Pieces.Infobulle(releve?.Empeche ?? releve?.Note ?? string.Empty);
            Images.Poser(dl, a.Icone, min + new Vector2(9f * E), 32f * E);

            var bout = max.X - 9f * E;
            if (a.Lue)
            {
                Peinture.RondFait(dl, new Vector2(bout - 10f * E, (min.Y + max.Y) * 0.5f), 20f * E);
                bout -= 28f * E;
            }
            else if (releve is not null && !plugin.LectureEnCours)
            {
                var ouvre = Plugin.SOuvre(a.Cle);
                // Ce que le jeu charge sans fenêtre se relit d'un clic ; ce qui
                // se trouve à l'auberge se relit tout seul en l'ouvrant.
                if (ouvre || !Photo.SeGuette(Plugin.EtapeDe(a.Cle)))
                {
                    var mot = ouvre ? Mots.Ouvrir : Mots.Relire;
                    var l = Pieces.LargeurBouton(mot, 10f, 12);
                    if (Pieces.BoutonFantome($"##ouvrir-{a.Cle}", mot,
                            new Vector2(bout - l, min.Y + (H - 28f) * 0.5f * E), new Vector2(l, 28f * E), 12))
                    {
                        if (ouvre) plugin.OuvrirEnJeu(a.Cle);
                        else plugin.Relire(a.Cle);
                    }
                    bout -= l + 8f * E;
                }
            }

            var x = min.X + 51f * E;
            var h1 = Texte.Hauteur(Police.Demi(14));
            var h2 = Texte.Hauteur(Police.Normal(12));
            var haut = min.Y + (H * E - h1 - h2 + 3f * E) * 0.5f;
            Texte.Court(a.Nom, new Vector2(x, haut), bout - x, Teintes.Encre, Police.Demi(14));
            var quand = plugin.LueA(a.Cle);
            var mot2 = a.Lue ? quand > 0 ? Mots.LuIlYA(quand) : Mots.LuDeja
                : plugin.EnFile(a.Cle) ? Mots.EnAttente
                : Mots.OuATrouver(a.Cle);
            Texte.Court(mot2, new Vector2(x, haut + h1 - 3f * E), bout - x, Teintes.Discret, Police.Normal(12));
            y = max.Y + Ecart * E;
        }
        Pieces.Reserver(new Vector2(ou.X, y), new Vector2(ou.X + large, y));
    }
}
