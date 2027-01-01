using System.Numerics;
using CodexOlympia.Ui;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace CodexOlympia;

/// <summary>
/// Autour de moi (PLG-R84) : la carte de la zone avec ce qui manque dessus, et
/// la liste à côté, ce qui ne va pas durer d'abord, puis le plus près. Celle où
/// l'on est, ou une autre choisie dans la liste des cartes (PLG-R92).
/// </summary>
public sealed partial class Fenetre
{
    /// <summary>L'endroit choisi, sur la carte comme dans la liste.</summary>
    private string autourChoisi = string.Empty;

    /// <summary>La zone pour laquelle un premier choix a été fait.</summary>
    private uint autourPour;

    /// <summary>Le choix vient de la carte : la liste défile jusqu'à lui.</summary>
    private bool autourViser;

    /// <summary>L'endroit sous le drapeau posé d'ici.</summary>
    private (uint Territoire, string Id) drapeau;

    /// <summary>La zone regardée quand ce n'est pas celle du joueur ; zéro, c'est
    /// la sienne.</summary>
    private uint autourAilleurs;

    /// <summary>La zone du joueur à l'image d'avant : dès qu'il en change, la
    /// page le suit.</summary>
    private uint autourIci;

    /// <summary>Ouvre la page sur la zone où se trouve le joueur.</summary>
    public void AllerAutour()
    {
        page = Page.Autour;
        autourAilleurs = ZoneDuTrajet();
    }

    /// <summary>La zone à regarder d'office : celle du joueur, ou celle où il se
    /// fait mener. Un trajet en traverse parfois plusieurs, et le bouton qui
    /// l'arrête ne doit pas s'en aller en chemin.</summary>
    private uint ZoneDuTrajet() =>
        plugin.Trajet.But is { } but && but.Territoire != plugin.Territoire ? but.Territoire : 0;

    private void PageAutour(Vector2 min, Vector2 max)
    {
        if (plugin.ContentId == 0)
        {
            Attente(min, max, Mots.PasDePerso);
            return;
        }
        if (autourIci != plugin.Territoire)
        {
            autourIci = plugin.Territoire;
            autourAilleurs = ZoneDuTrajet();
            // En chemin la liste se retrie : elle revient à l'endroit visé.
            if (plugin.Trajet.But is not null) autourViser = true;
        }
        var regard = autourAilleurs == 0 ? plugin.Environs() : plugin.EnvironsDe(autourAilleurs);
        if (regard is not { } env)
        {
            var prete = plugin.Catalogue?.Pret == true && plugin.Alentours.Pret;
            Attente(min, max, prete ? Mots.AutourSansZone : Mots.AutourPasPret, !prete);
            if (!prete) return;
            // Une auberge, un logement : rien à voir ici, mais ailleurs si.
            var l = Pieces.LargeurBouton(Mots.ChoisirUneCarte, 18f, 14);
            if (Pieces.BoutonFantome("##choisir-carte", Mots.ChoisirUneCarte,
                    new Vector2((min.X + max.X - l) * 0.5f, (min.Y + max.Y) * 0.5f + 24f * E), new Vector2(l, 36f * E)))
                OuvrirLesCartes();
            DialogDesCartes(max - min);
            if (cartesOuvertes) Voiler(min - new Vector2(LRail * E, 0f), max);
            return;
        }
        if (autourPour != env.Zone.Territoire)
        {
            autourPour = env.Zone.Territoire;
            autourChoisi = string.Empty;
            planLibre = false;
            if (Visibles(env).FirstOrDefault() is { } premiere) autourChoisi = premiere.Endroit.Id;
        }

        var dl = ImGui.GetWindowDrawList();
        var finBandeau = new Vector2(max.X, min.Y + 78f * E);
        BandeauDeZone(dl, min, finBandeau, env);
        DialogDesCartes(max - min);
        var finChoix = new Vector2(max.X, finBandeau.Y + 54f * E);
        Choix(dl, new Vector2(min.X, finBandeau.Y), finChoix, env);

        var visibles = Visibles(env);
        var large = max.X - min.X;
        var lCarte = MathF.Round(Math.Clamp(large * 0.597f, 320f * E, MathF.Max(320f * E, large - 320f * E)));
        var hautCorps = finChoix.Y;
        Plan(dl, new Vector2(min.X, hautCorps), new Vector2(min.X + lCarte, max.Y), env, visibles);
        ImGui.SetCursorScreenPos(new Vector2(min.X + lCarte, hautCorps));
        using (var liste = ImRaii.Child($"##autour-liste-{env.Zone.Territoire}", new Vector2(large - lCarte, max.Y - hautCorps)))
            if (liste) Liste(env, visibles, large - lCarte, max.Y - hautCorps);
        if (cartesOuvertes) Voiler(min - new Vector2(LRail * E, 0f), max);
    }

    /// <summary>Ce qui reste une fois les genres coupés et, au besoin, ce qui ne
    /// se fait pas maintenant.</summary>
    private List<Trouvaille> Visibles(Environs env)
    {
        var r = plugin.Reglages;
        return [.. env.Trouvailles.Where(t =>
            !r.AutourSans.Contains(t.Endroit.Genre) && !(r.AutourMaintenant && t.Moment == Moment.PlusTard))];
    }

    /// <summary>Une zone où tout est pris, et une où le jeu ne place rien : ce
    /// n'est pas la même nouvelle.</summary>
    private static string MotDeZoneVide(Environs env) => env.Endroits > 0 ? Mots.RienIci : Mots.RienAChercher;

    // -------------------------------------------------- le bandeau et les choix

    private void BandeauDeZone(ImDrawListPtr dl, Vector2 min, Vector2 max, Environs env)
    {
        FondDeZone(dl, env.Zone, min, max, new Vector2(0.5f, 0.46f));
        Peinture.VoileLarge(dl, min, max, (0f, 0.9f), (0.55f, 0.45f), (1f, 0.8f));
        var milieu = (min.Y + max.Y) * 0.5f;

        // À droite d'abord : l'heure et le temps. Le nom et le bouton des
        // cartes prennent la place qui reste, le compte ce qu'ils laissent.
        var minutes = (int)Eorzea.Minutes(plugin.Maintenant) % Creneau.Journee;
        var bout = max.X - 18f * E;
        var heure = $"{minutes / 60:00}:{minutes % 60:00}";
        bout -= Texte.ADroite(heure, new Vector2(bout, milieu - Texte.Hauteur(Police.Titre(28)) * 0.5f),
            Teintes.Encre, Police.Titre(28)) + 9f * E;
        if (env.Temps is { } temps)
        {
            bout -= Texte.ADroite(temps.Nom, new Vector2(bout, milieu - Texte.Hauteur(Police.Normal(14)) * 0.5f),
                Teintes.Encre, Police.Normal(14)) + 9f * E;
            Images.Poser(dl, temps.Icone, new Vector2(bout - 30f * E, milieu - 15f * E), 30f * E);
            bout -= 30f * E + 14f * E;
        }

        var x = min.X + 18f * E;
        var lBouton = Pieces.LargeurBouton(Mots.ChangerDeCarte, 12f, 13);
        var place = bout - x - lBouton - 14f * E;
        var lNom = MathF.Min(Texte.LargeurTitre(env.Zone.Nom, 36), place);
        Texte.TitreCourt(env.Zone.Nom, new Vector2(x, milieu - Texte.Hauteur(Police.Titre(36)) * 0.5f), place,
            Teintes.Encre, 36);
        x += lNom + 14f * E;
        var hBouton = 30f * E;
        var coin = new Vector2(x, milieu - hBouton * 0.5f);
        Peinture.Plein(dl, coin, coin + new Vector2(lBouton, hBouton), Teintes.Alpha(Teintes.Voile, 0.6f), Teintes.RondTuile * E);
        if (Pieces.BoutonFantome("##changer-de-carte", Mots.ChangerDeCarte, coin, new Vector2(lBouton, hBouton), 13))
            OuvrirLesCartes();
        x += lBouton + 14f * E;
        if (bout - x > 60f * E)
            Texte.Court(env.Total > 0 ? Mots.Choses(env.Total) : MotDeZoneVide(env),
                new Vector2(x, milieu - Texte.Hauteur(Police.Demi(15)) * 0.5f), bout - x, Teintes.Encre, Police.Demi(15));
    }

    /// <summary>Les genres à montrer, et « Faisable maintenant ». Les choix se
    /// gardent d'une session à l'autre.</summary>
    private void Choix(ImDrawListPtr dl, Vector2 min, Vector2 max, Environs env)
    {
        Peinture.Plein(dl, min, max, Teintes.Bandeau);
        Peinture.FiletBas(dl, min.X, max.X, max.Y - 1f);
        var r = plugin.Reglages;
        var milieu = (min.Y + max.Y) * 0.5f;
        var p = Police.Demi(13);
        var hTexte = Texte.Hauteur(p);

        var bout = max.X - 18f * E;
        var bascule = new Vector2(36f, 20f) * E;
        var lMot = Texte.Mesurer(Mots.FaisableMaintenant, p).X;
        var coin = new Vector2(bout - bascule.X - 8f * E - lMot, milieu - 18f * E);
        var g = Pieces.Zone("##maintenant", coin, new Vector2(bout - coin.X, 36f * E));
        Texte.A(Mots.FaisableMaintenant, new Vector2(coin.X, milieu - hTexte * 0.5f), Teintes.Encre, p);
        Pieces.DessinerInterrupteur("##maintenant", new Vector2(bout - bascule.X, milieu - bascule.Y * 0.5f), bascule,
            r.AutourMaintenant);
        if (g.Clic)
        {
            r.AutourMaintenant = !r.AutourMaintenant;
            plugin.Enregistrer();
        }

        var genres = Enum.GetValues<Genre>();
        const float H = 36f, Ecart = 5f;
        var dispo = coin.X - 12f * E - (min.X + 14f * E);
        float Large(Genre x, bool nomme)
        {
            var n = Texte.Mesurer(Mots.Nb(env.Comptes[(int)x]), Police.Gras(13)).X;
            return (7f + 24f + 6f + 11f) * E + n + (nomme ? Texte.Mesurer(Mots.NomGenre(x), p).X + 7f * E : 0f);
        }
        // Trop étroit : l'icône et le nombre suffisent, le nom vient au survol.
        var nommes = genres.Sum(x => Large(x, true) + Ecart * E) <= dispo;
        var a = new Vector2(min.X + 14f * E, milieu - H * 0.5f * E);
        foreach (var genre in genres)
        {
            var oui = !r.AutourSans.Contains(genre);
            var l = Large(genre, nommes);
            var fin = a + new Vector2(l, H * E);
            var geste = Pieces.Zone($"##genre{(int)genre}", a, new Vector2(l, H * E));
            if (!nommes) Pieces.Infobulle(Mots.NomGenre(genre));
            var chaud = Mouvement.Survol($"##genre{(int)genre}#survol", geste.Dessus);
            var rond = H * 0.5f * E;
            Peinture.Plein(dl, a, fin, oui ? Teintes.Eclaircir(Teintes.Onglet, chaud * 0.08f)
                : Teintes.Alpha(Teintes.Onglet, chaud * 0.5f), rond);
            Peinture.Contour(dl, a, fin, oui ? Teintes.Bronze : Teintes.Filet, rond);
            Images.Poser(dl, SymboleDe(genre), new Vector2(a.X + 7f * E, milieu - 12f * E), 24f * E, oui ? 1f : 0.45f);
            var x = a.X + 37f * E;
            if (nommes)
                x += Texte.Ligne(Mots.NomGenre(genre), new Vector2(x, milieu - hTexte * 0.5f),
                    oui ? Teintes.SurOnglet : Teintes.Discret, p) + 7f * E;
            Texte.A(Mots.Nb(env.Comptes[(int)genre]), new Vector2(x, milieu - hTexte * 0.5f),
                oui ? Teintes.BronzeHaut : Teintes.Discret, Police.Gras(13));
            if (geste.Clic)
            {
                if (oui) r.AutourSans.Add(genre);
                else r.AutourSans.Remove(genre);
                plugin.Enregistrer();
            }
            a.X = fin.X + Ecart * E;
        }
    }

    // ------------------------------------------------------------- la carte

    /// <summary>Le côté du plan entier à l'écran, et le point du plan au milieu
    /// de la vue. Libres dès que le joueur agrandit ou déplace.</summary>
    private float planCote;
    private Vector2 planCentre;
    private bool planLibre;
    private bool planTire;

    private void Plan(ImDrawListPtr dl, Vector2 min, Vector2 max, Environs env, List<Trouvaille> visibles)
    {
        var vue = max - min;
        Peinture.Plein(dl, min, max, Teintes.Puits);

        // La place du joueur, relue à chaque image : la liste peut attendre, pas
        // la flèche.
        Place? place = env.Moi is null ? null : plugin.PlaceSur(env.Zone) ?? env.Moi;
        // Posé sur le plan, ce bouton se déclare avant lui : le premier déclaré
        // prend la souris.
        var coinRetour = min + new Vector2(12f * E);
        var tailleRetour = new Vector2(Texte.Mesurer(Mots.RevenirIci, Police.Demi(13)).X + 48f * E, 34f * E);
        var retour = place is null ? Pieces.Zone("##revenir", coinRetour, tailleRetour) : default;

        ImGui.SetCursorScreenPos(min);
        ImGui.InvisibleButton("##plan", vue);
        var dessus = ImGui.IsItemHovered();
        var tenu = ImGui.IsItemActive();
        var relache = ImGui.IsItemDeactivated();
        var souris = ImGui.GetIO().MousePos;
        Cadrer(env, place?.Ou, vue);
        if (dessus) Manier(min, vue, souris);
        if (tenu && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 4f * E))
        {
            planLibre = true;
            planTire = true;
            planCentre -= ImGui.GetIO().MouseDelta / planCote;
        }
        Borner(vue);

        Vector2 Sur(Vector2 part) => min + vue * 0.5f + (part - planCentre) * planCote;

        dl.PushClipRect(min, max, true);
        if (Images.DuJeu(env.Zone.Plan) is { } plan)
            Peinture.Image(dl, plan, Sur(Vector2.Zero), Sur(Vector2.One), Vector2.Zero, Vector2.One, Teintes.Carte);
        Peinture.Vignette(dl, min, max, 60f * E, 0.75f);

        // Le plus proche du curseur prend le survol : deux repères se
        // chevauchent souvent.
        Trouvaille? vise = null;
        if (dessus)
        {
            var portee = 17f * E;
            foreach (var t in visibles)
            {
                var d = Vector2.Distance(souris, Sur(env.Zone.Placer(t.Endroit.X, t.Endroit.Z)));
                if (d > portee) continue;
                portee = d;
                vise = t;
            }
        }

        var choisie = visibles.FirstOrDefault(t => t.Endroit.Id == autourChoisi);
        if (choisie is not null && place is { } depuis)
            Peinture.Pointilles(dl, Sur(depuis.Ou), Sur(env.Zone.Placer(choisie.Endroit.X, choisie.Endroit.Z)),
                Teintes.SurOnglet, 8f * E, 1.1f * E);
        foreach (var t in visibles.OrderByDescending(t => t.Moment))
            if (!ReferenceEquals(t, choisie))
                Repere(dl, Sur(env.Zone.Placer(t.Endroit.X, t.Endroit.Z)), t, false, ReferenceEquals(t, vise));
        if (place is { } moi && Images.Icone(Images.Joueur) is { } fleche)
            Peinture.ImageTournee(dl, fleche, Sur(moi.Ou), 34f * E, new Vector2(MathF.Sin(moi.Cap), MathF.Cos(moi.Cap)));
        if (choisie is not null)
            Repere(dl, Sur(env.Zone.Placer(choisie.Endroit.X, choisie.Endroit.Z)), choisie, true, ReferenceEquals(choisie, vise));
        if (place is null) BoutonRetour(dl, coinRetour, coinRetour + tailleRetour, retour.Dessus);
        dl.PopClipRect();
        Peinture.FiletDroit(dl, max.X - 1f, min.Y, max.Y);
        if (retour.Clic) autourAilleurs = 0;

        if (vise is not null)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (!tenu) Pieces.Bulle($"{TitreDe(vise)}\n{SousTitreDe(vise)}");
        }
        if (!relache) return;
        if (!planTire && vise is not null)
        {
            autourChoisi = vise.Endroit.Id;
            autourViser = true;
        }
        planTire = false;
    }

    private static void BoutonRetour(ImDrawListPtr dl, Vector2 min, Vector2 max, bool dessus)
    {
        var chaud = Mouvement.Survol("##revenir#survol", dessus);
        Peinture.Plein(dl, min, max, Vector4.Lerp(Teintes.Puits, Teintes.Onglet, chaud), Teintes.RondTuile * E);
        Peinture.Contour(dl, min, max, Teintes.Bronze, Teintes.RondTuile * E);
        var milieu = (min.Y + max.Y) * 0.5f;
        Images.Poser(dl, Images.Joueur, new Vector2(min.X + 8f * E, milieu - 12f * E), 24f * E);
        var p = Police.Demi(13);
        Texte.A(Mots.RevenirIci, new Vector2(min.X + 36f * E, milieu - Texte.Hauteur(p) * 0.5f), Teintes.Encre, p);
    }

    /// <summary>Tant que le joueur n'y a pas touché, la carte se cadre sur lui
    /// et sur tout ce qu'il y a à prendre.</summary>
    private void Cadrer(Environs env, Vector2? moi, Vector2 vue)
    {
        if (planLibre && planCote > 0f) return;
        if (moi is null && env.Trouvailles.Count == 0)
        {
            planCote = MathF.Max(vue.X, vue.Y);
            planCentre = new Vector2(0.5f);
            return;
        }
        var bas = moi ?? Vector2.One;
        var haut = moi ?? Vector2.Zero;
        foreach (var t in env.Trouvailles)
        {
            var p = env.Zone.Placer(t.Endroit.X, t.Endroit.Z);
            bas = Vector2.Min(bas, p);
            haut = Vector2.Max(haut, p);
        }
        var marge = new Vector2(80f * E);
        var etendue = Vector2.Max(haut - bas, new Vector2(0.05f));
        var place = (vue - marge) / etendue;
        var plancher = MathF.Max(vue.X, vue.Y);
        planCote = Math.Clamp(MathF.Min(place.X, place.Y), plancher, plancher * 2.2f);
        planCentre = (bas + haut) * 0.5f;
    }

    private void Manier(Vector2 min, Vector2 vue, Vector2 souris)
    {
        if (ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
        {
            planLibre = false;
            return;
        }
        var molette = ImGui.GetIO().MouseWheel;
        if (molette == 0f) return;
        planLibre = true;
        var plancher = MathF.Max(vue.X, vue.Y);
        var neuf = Math.Clamp(planCote * MathF.Pow(1.18f, molette), plancher, plancher * 6f);
        // Le point sous le curseur ne bouge pas.
        var ecart = souris - min - vue * 0.5f;
        planCentre += ecart / planCote - ecart / neuf;
        planCote = neuf;
    }

    /// <summary>Le bord du plan ne rentre jamais dans la vue.</summary>
    private void Borner(Vector2 vue)
    {
        planCote = MathF.Max(planCote, MathF.Max(vue.X, vue.Y));
        var demi = vue * 0.5f / planCote;
        planCentre = Vector2.Clamp(planCentre, demi, Vector2.One - demi);
    }

    /// <summary>Un repère sur la carte : son symbole, et combien de choses quand
    /// il y en a plusieurs.</summary>
    private static void Repere(ImDrawListPtr dl, Vector2 centre, Trouvaille t, bool choisi, bool survole)
    {
        var rayon = 16f * E;
        var force = t.Moment == Moment.PlusTard && !choisi && !survole ? 0.6f : 1f;
        if (choisi)
        {
            Peinture.Lueur(dl, centre - new Vector2(rayon), centre + new Vector2(rayon), rayon, Teintes.BronzeHaut, 0.32f, 10f * E);
            dl.AddCircleFilled(centre, rayon, Peinture.Col(Teintes.Onglet), 32);
            dl.AddCircle(centre, rayon + E, Peinture.Col(Teintes.SurOnglet), 32, 2f * E);
        }
        else
        {
            dl.AddCircleFilled(centre + new Vector2(0f, 2f * E), rayon + E, Peinture.Col(new Vector4(0f, 0f, 0f, 0.28f * force)), 32);
            dl.AddCircleFilled(centre, rayon, Peinture.Col(Teintes.Alpha(survole ? Teintes.Onglet : Teintes.Puits, 0.88f * force)), 32);
            dl.AddCircle(centre, rayon, Peinture.Col(Teintes.Alpha(survole ? Teintes.BronzeHaut : Teintes.Bronze, force)), 32, E);
        }
        var cote = 28f * E;
        Images.Poser(dl, t.Endroit.Marque, centre - new Vector2(cote * 0.5f), cote, force, 14f);
        if (t.Reste.Count < 2) return;
        var mot = t.Reste.Count.ToString();
        var p = Police.Gras(12);
        var l = MathF.Max(17f * E, Texte.Mesurer(mot, p).X + 8f * E);
        var a = new Vector2(centre.X + rayon + 6f * E - l, centre.Y - rayon - 5f * E);
        var b = a + new Vector2(l, 17f * E);
        Peinture.Plein(dl, a, b, Teintes.Alpha(Teintes.BronzeHaut, force), 8.5f * E);
        Texte.Milieu(mot, a, b, Teintes.SurBronze, p);
    }

    // -------------------------------------------------------------- la liste

    private void Liste(Environs env, List<Trouvaille> visibles, float large, float haut)
    {
        if (visibles.Count == 0)
        {
            var ou = ImGui.GetCursorScreenPos();
            Attente(ou, ou + new Vector2(large, MathF.Min(haut, 150f * E)),
                env.Total == 0 ? MotDeZoneVide(env) : Mots.AutourVide);
            return;
        }
        var dl = ImGui.GetWindowDrawList();
        var origine = ImGui.GetCursorScreenPos();
        var x = origine.X + 14f * E;
        var l = large - 28f * E;
        var y = origine.Y + 12f * E;
        Moment? section = null;
        foreach (var t in visibles)
        {
            if (section != t.Moment)
            {
                section = t.Moment;
                Texte.Titre(t.Moment switch
                {
                    Moment.Bref => Mots.PlusPourLongtemps,
                    Moment.Toujours => env.Moi is null ? Mots.NImporteQuand : Mots.LePlusPres,
                    _ => Mots.PlusTard,
                }, new Vector2(x, y + 4f * E), Teintes.Encre, 18);
                y += Texte.Hauteur(Police.Titre(18)) + 10f * E;
            }
            y = Rangee(dl, env, t, new Vector2(x, y), l) + 5f * E;
        }
        Pieces.Reserver(new Vector2(x, y), new Vector2(x + l, y + 7f * E));
    }

    /// <summary>Un endroit dans la liste, déplié quand il est choisi. Rend la
    /// hauteur où il finit.</summary>
    private float Rangee(ImDrawListPtr dl, Environs env, Trouvaille t, Vector2 ou, float large)
    {
        const float H = 46f;
        var e = t.Endroit;
        var ouvert = e.Id == autourChoisi;
        var dedans = large - 20f * E;
        var note = NoteDe(t);
        var petit = Police.Normal(13);
        // Une récolte ou une carte seule est déjà le titre de la ligne ; un coin
        // de pêche porte le nom du lieu, et son poisson se dit toujours.
        var objets = e.Genre == Genre.Peche || (t.Reste.Count > 1 && e.Genre is Genre.Recolte or Genre.Carte) ? t.Reste : [];
        var bas = ou.Y + H * E;
        if (ouvert)
        {
            bas += 2f * E + objets.Count * 30f * E + (objets.Count > 0 ? 5f * E : 0f);
            bas += Texte.HauteurRepliee(note, dedans, petit) + 9f * E + 36f * E + 10f * E;
            if (!plugin.Trajet.Present) bas += 7f * E + Texte.HauteurRepliee(Mots.YAllerSans, dedans, Police.Normal(12));
        }
        var fin = new Vector2(ou.X + large, bas);

        var g = Pieces.Zone($"##ici-{e.Id}", ou, new Vector2(large, H * E));
        var chaud = Mouvement.Survol($"##ici-{e.Id}#survol", g.Dessus);
        if (ouvert || chaud > 0f)
            Peinture.Plein(dl, ou, fin, Teintes.Alpha(Teintes.Puits, ouvert ? 1f : chaud), Teintes.RondTuile * E);
        Peinture.Contour(dl, ou, fin, ouvert ? Teintes.Bronze : Teintes.Filet, Teintes.RondTuile * E);
        EnTete(dl, t, ou + new Vector2(7f, 6f) * E, fin.X - 10f * E, H - 12f);
        if (g.Clic) autourChoisi = ouvert ? string.Empty : e.Id;
        if (!ouvert) return fin.Y;

        if (autourViser)
        {
            autourViser = false;
            // Au quart de la liste, ou plus haut s'il le faut pour que ses
            // boutons tiennent à l'écran.
            var place = 1f - (fin.Y - ou.Y + 8f * E) / MathF.Max(1f, ImGui.GetWindowHeight());
            ImGui.SetScrollFromPosY(ou.Y - ImGui.GetWindowPos().Y, Math.Clamp(place, 0f, 0.25f));
        }
        var x = ou.X + 10f * E;
        var y = ou.Y + (H + 2f) * E;
        foreach (var o in objets)
        {
            Images.Poser(dl, o.Icone, new Vector2(x, y), 26f * E, 1f, 4f);
            Texte.Court(o.Nom, new Vector2(x + 35f * E, y + (26f * E - Texte.Hauteur(petit)) * 0.5f), dedans - 35f * E,
                Teintes.Encre2, petit);
            if (Pieces.Zone($"##ici-{e.Id}-{o.Id}", new Vector2(x, y), new Vector2(dedans, 26f * E)).Clic) Montrer(o.Cle, o.Id);
            y += 30f * E;
        }
        if (objets.Count > 0) y += 5f * E;
        y += Texte.Replie(note, new Vector2(x, y), dedans, Teintes.Encre2, petit) + 9f * E;
        Gestes(env, t, new Vector2(x, y), new Vector2(dedans, 36f * E));
        return fin.Y;
    }

    /// <summary>Ce qu'on fait d'un endroit : poser le drapeau, et s'y faire
    /// mener quand le plugin qui sait le faire est là (PLG-R94).</summary>
    private void Gestes(Environs env, Trouvaille t, Vector2 ou, Vector2 taille)
    {
        var e = t.Endroit;
        var pose = drapeau == (e.Territoire, e.Id);
        bool clic;
        if (plugin.Trajet.Present)
        {
            var aller = new Vector2(MathF.Floor((taille.X - 8f * E) * 0.44f), taille.Y);
            if (plugin.Trajet.Vers(e))
            {
                if (Pieces.BoutonOr($"##arret-{e.Id}", Mots.SArreter, ou, aller)) plugin.Trajet.Arreter();
            }
            else
            {
                var empeche = !plugin.PeutPartir ? Mots.YAllerOccupe : !plugin.Trajet.Pret ? Mots.YAllerPasPret : null;
                if (Pieces.BoutonOr($"##aller-{e.Id}", Mots.YAller, ou, aller, actif: empeche is null))
                {
                    plugin.Trajet.Partir(e, env.Zone.Carte, TitreDe(t));
                    drapeau = (e.Territoire, e.Id);
                }
                Pieces.Infobulle(empeche ?? Mots.YAllerAide);
            }
            var decale = aller.X + 8f * E;
            clic = Pieces.BoutonFantome($"##drapeau-{e.Id}", pose ? Mots.OuvrirLaCarte : Mots.PoserLeDrapeau,
                ou + new Vector2(decale, 0f), taille with { X = taille.X - decale });
        }
        else
        {
            clic = Pieces.BoutonOr($"##drapeau-{e.Id}", pose ? Mots.DrapeauPose : Mots.PoserLeDrapeau, ou, taille);
            Texte.Replie(Mots.YAllerSans, ou + new Vector2(0f, taille.Y + 7f * E), taille.X, Teintes.Discret, Police.Normal(12));
        }
        if (!clic) return;
        if (pose) Lieux.Ouvrir(e.Territoire, env.Zone.Carte);
        else PoserDrapeau(env, e);
    }

    private void PoserDrapeau(Environs env, Endroit e)
    {
        Lieux.PoserDrapeau(e.Territoire, env.Zone.Carte, e.X, e.Z);
        drapeau = (e.Territoire, e.Id);
    }

    /// <summary>La ligne d'un endroit : son image, son nom, la distance et le
    /// temps qui reste. Le petit panneau s'en sert aussi.</summary>
    internal static void EnTete(ImDrawListPtr dl, Trouvaille t, Vector2 ou, float droite, float haut, bool panneau = false)
    {
        var cote = 34f * E;
        var image = t.Endroit.Genre is Genre.Recolte or Genre.Carte ? t.Reste[0].Icone : t.Endroit.Marque;
        Images.Poser(dl, image, new Vector2(ou.X, ou.Y + (haut * E - cote) * 0.5f), cote);

        var temps = TempsDe(t);
        var bref = t.Moment == Moment.Bref;
        var loin = t.Metres is { } m ? Metres(m) : string.Empty;
        var pLoin = Police.Gras(13);
        var pPetit = Police.Normal(12);
        var h1 = Texte.Hauteur(Police.Demi(14));
        var h2 = Texte.Hauteur(pPetit);
        var y = ou.Y + (haut * E - h1 - h2 + 3f * E) * 0.5f;
        var lLoin = Texte.Mesurer(loin, pLoin).X;
        var aCote = panneau ? string.Empty : temps;
        var lTemps = aCote.Length == 0 ? 0f : Texte.Mesurer(aCote, pPetit).X;
        var milieu = ou.Y + haut * E * 0.5f;
        Texte.ADroite(loin, new Vector2(droite, aCote.Length == 0 ? milieu - Texte.Hauteur(pLoin) * 0.5f : y + 0.5f * E),
            Teintes.Encre, pLoin);
        if (aCote.Length > 0)
            Texte.ADroite(aCote, new Vector2(droite, loin.Length == 0 ? milieu - h2 * 0.5f : y + h1 - 3f * E), bref ? Teintes.Alerte : Teintes.Discret, pPetit);

        var x = ou.X + cote + 10f * E;
        // Sans distance, le temps qui reste est au milieu : il prend sa part des
        // deux lignes.
        var lBout = loin.Length == 0 ? lTemps : lLoin;
        Texte.Court(TitreDe(t), new Vector2(x, y), droite - x - lBout - 10f * E, Teintes.Encre, Police.Demi(14));
        var dessous = panneau && temps.Length > 0 ? temps : SousTitreDe(t);
        Texte.Court(dessous, new Vector2(x, y + h1 - 3f * E),
            droite - x - (panneau ? lLoin : lTemps) - 10f * E,
            panneau && bref && temps.Length > 0 ? Teintes.Alerte : Teintes.Discret, pPetit);
    }

    private static string TitreDe(Trouvaille t) => t.Endroit.Genre switch
    {
        Genre.Vue or Genre.Peche => t.Endroit.Nom.Length > 0 ? t.Endroit.Nom : t.Reste[0].Nom,
        _ => string.Join(", ", t.Reste.Select(c => c.Nom)),
    };

    private static string SousTitreDe(Trouvaille t)
    {
        var e = t.Endroit;
        return e.Genre switch
        {
            Genre.Vue => Mots.VueUne,
            Genre.Vent => Mots.VentUn,
            Genre.Peche => Mots.PecheDe(t.Reste.Count, e.Autrement),
            Genre.Recolte => Suivi(e.Marque == Images.Mineur ? Mots.Mineur : Mots.Botaniste, e.Nom),
            _ => Suivi(Mots.CarteUne, e.Nom.Length == 0 ? string.Empty
                : e.Autrement ? Mots.EchangeChez(e.Nom) : Mots.DuelContre(e.Nom)),
        };

        static string Suivi(string a, string b) => b.Length == 0 ? a : $"{a}, {b}";
    }

    /// <summary>Ce qu'il faut faire une fois sur place, et quand.</summary>
    private static string NoteDe(Trouvaille t)
    {
        var e = t.Endroit;
        var quand = e.Heures.Count == 0
            ? string.Empty
            : Mots.HeureDEorzea(e.Heures.Select(h => Mots.Plage(Heure(h.Debut), Heure(h.Fin))));
        switch (e.Genre)
        {
            case Genre.Vue:
                var ciels = t.Ciels.Count == 0 ? string.Empty : Mots.ParTemps(t.Ciels);
                var conditions = quand.Length + ciels.Length == 0 ? Mots.ToutTemps : $"{quand} {ciels}".Trim();
                return $"{Mots.NoteVue(e.Geste)} {conditions}";
            case Genre.Vent:
                return Mots.NoteVent;
            case Genre.Carte:
                return e.Autrement ? Mots.NoteEchange : Mots.NoteCarte;
            default:
                return quand.Length > 0 ? quand : Mots.TouteHeure;
        }
    }

    private static string Heure(int minutes)
    {
        var m = minutes % Creneau.Journee;
        return $"{m / 60:00}:{m % 60:00}";
    }

    private static string TempsDe(Trouvaille t)
    {
        if (t.Moment == Moment.Toujours) return string.Empty;
        // Une seconde de moins à chaque image, entre deux regards.
        var reste = t.Bascule > 0 ? t.Bascule - Horloge() : 0;
        return t.Moment == Moment.Bref
            ? t.Bascule > 0 ? Mots.Encore(reste) : Mots.EnCeMoment
            : t.Bascule > 0 ? Mots.DansTemps(reste) : string.Empty;
    }

    /// <summary>L'heure du serveur, pour les pièces qui se dessinent sans
    /// connaître le plugin.</summary>
    internal static Func<double> Horloge = () => 0;

    /// <summary>Une distance dite en gros : au pas de cinq mètres.</summary>
    private static string Metres(float m) => $"{Mots.Nb((int)MathF.Round(m / 5f) * 5)} m";
}
