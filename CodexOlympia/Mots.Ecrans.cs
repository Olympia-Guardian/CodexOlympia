namespace CodexOlympia;

/// <summary>Les textes des écrans : l'accueil, « Autour de moi », les
/// collections, les réglages, la première ouverture, et ce qui se montre
/// fenêtre fermée.</summary>
public static partial class Mots
{
    /// <summary>Un nombre, ses milliers séparés comme on les écrit.</summary>
    public static string Nb(int n) =>
        n.ToString("N0", System.Globalization.CultureInfo.InvariantCulture).Replace(",", Fr ? "\u00a0" : ",");

    // ------------------------------------------------------------- le cadre

    public static string PageAccueil => D("Accueil", "Home");
    public static string PageAutour => D("Autour de moi", "Around me");
    public static string PageCollections => D("Collections", "Collections");
    public static string PageReglages => D("Réglages", "Settings");

    public static string EtatNeuf(int n) => D($"{Nb(n)} à envoyer", $"{Nb(n)} to send");
    public static string EtatEtape(int n) => D($"Étape {n} sur 3", $"Step {n} of 3");
    public static string EtatNonRelie => D("Pas encore relié", "Not linked yet");

    // ------------------------------------------------------------ l'accueil

    public static string NeufAEnvoyer(int n) => n == 1
        ? D("1 nouveauté à envoyer", "1 new thing to send")
        : D($"{Nb(n)} nouveautés à envoyer", $"{Nb(n)} new things to send");
    public static string ToutAJour => D("Tout est à jour", "Everything is up to date");
    public static string PasRelie => D("Ce personnage n'est pas encore relié", "This character is not linked yet");
    public static string Relier => D("Relier ce personnage", "Link this character");
    public static string PasEncoreLu => D("Rien n'a encore été lu", "Nothing has been read yet");
    public static string EnvoyerCourt => D("Envoyer", "Send");
    public static string RelireLesCollections => D("Relire les collections", "Read collections again");
    public static string LireDe(string quoi) => D($"Lecture : {quoi}", $"Reading: {quoi}");
    public static string JeVerifie => D("Je vérifie avant d'envoyer", "Checking before sending");
    public static string EnvoiParti => D("Envoi en cours", "Sending");

    public static string ViensDObtenir => D("Tu viens d'obtenir", "You just got");
    public static string VientDEtreEnvoye => D("Vient d'être envoyé", "Just sent");
    public static string TesCollections => D("Tes collections", "Your collections");
    public static string VoirLes(int n) => D($"Voir les {n}", $"See all {n}");
    public static string Fini => D("fini", "done");
    public static string AOuvrirUneFois => D("À ouvrir une fois en jeu", "Open once in game");
    public static string Ouvrir => D("Ouvrir", "Open");
    public static string LuIlYA(long quand) => D($"Lu {IlYA(quand)}", $"Read {IlYA(quand)}");
    public static string LuDeja => D("Lu", "Read");
    public static string VoirAutour => D("Voir autour de moi", "See around me");
    public static string RienAChercher => D("Rien à chercher dans cette zone.", "Nothing to look for in this zone.");
    public static string RienIci => D("Tu as tout trouvé ici.", "You found everything here.");

    public static string OuATrouver(string cle)
    {
        switch (cle)
        {
            case "achievements":
                return D("Ton carnet de succès", "Your achievements log");
            case "frames":
                return D("Éditeur de portrait", "Portrait editor");
            case "outfits":
                return D("Ta coiffeuse, à l'auberge", "Your glamour dresser, at the inn");
            case "armoires":
                return D("Ton armoire, à l'auberge", "Your armoire, at the inn");
            case "beastmaster":
                return D("Ton bestiaire", "Your bestiary");
            default:
                return D("À relire dans un instant", "To read again in a moment");
        }
    }

    // ------------------------------------------------------- autour de moi

    public static string Choses(int n) => n == 1
        ? D("1 chose à trouver ici", "1 thing to find here")
        : D($"{Nb(n)} choses à trouver ici", $"{Nb(n)} things to find here");
    public static string AutourPasPret => D("Un instant, je regarde la carte.", "One moment, looking at the map.");
    public static string AutourSansZone => D("Le jeu ne donne pas de carte de cet endroit.", "The game has no map of this place.");
    public static string ChangerDeCarte => D("Changer de carte", "Change map");
    public static string ChoisirUneCarte => D("Choisir une carte", "Choose a map");
    public static string ChercherUneCarte => D("Chercher une zone", "Search for a zone");
    public static string AucuneCarte => D("Aucune zone ne porte ce nom.", "No zone by that name.");
    public static string RevenirIci => D("Revenir où je suis", "Back to where I am");
    public static string TuEsIci => D("Tu es ici.", "You are here.");
    public static string AutourVide => D("Plus rien à trouver ici avec ces choix.", "Nothing left to find here with these choices.");

    public static string NomGenre(Genre g) => g switch
    {
        Genre.Vue => D("Points d'exploration", "Sightseeing"),
        Genre.Vent => D("Vents", "Currents"),
        Genre.Peche => D("Poissons", "Fish"),
        Genre.Recolte => D("Récolte", "Gathering"),
        _ => D("Cartes", "Cards"),
    };

    public static string FaisableMaintenant => D("Faisable maintenant", "Doable now");
    public static string PlusPourLongtemps => D("Plus pour longtemps", "Not for long");
    public static string LePlusPres => D("Le plus près", "Closest");
    public static string NImporteQuand => D("N'importe quand", "Any time");
    public static string PlusTard => D("Plus tard", "Later");
    public static string Encore(double secondes) => D($"encore {Duree(secondes)}", $"{Duree(secondes)} left");
    public static string DansTemps(double secondes) => D($"dans {Duree(secondes)}", $"in {Duree(secondes)}");
    public static string EnCeMoment => D("en ce moment", "right now");

    private static string Duree(double secondes)
    {
        var s = Math.Max(0, (int)Math.Round(secondes));
        if (s >= 3600)
        {
            var minutes = (int)Math.Round(s / 60.0);
            return $"{minutes / 60} h {minutes % 60:00}";
        }
        return s >= 600 ? $"{(int)Math.Round(s / 60.0)} min" : $"{s / 60} min {s % 60:00}";
    }

    public static string VueUne => D("Point d'exploration", "Sightseeing");
    public static string VentUn => D("Vent éthéré", "Aether current");
    public static string Mineur => D("Mineur", "Miner");
    public static string Botaniste => D("Botaniste", "Botanist");
    public static string CarteUne => D("Carte", "Card");
    public static string PecheDe(int n, bool harpon) => (n, harpon) switch
    {
        (1, true) => D("Pêche au harpon, 1 poisson", "Spearfishing, 1 fish"),
        (_, true) => D($"Pêche au harpon, {n} poissons", $"Spearfishing, {n} fish"),
        (1, _) => D("Pêche, 1 poisson", "Fishing, 1 fish"),
        _ => D($"Pêche, {n} poissons", $"Fishing, {n} fish"),
    };
    public static string DuelContre(string qui) => D($"Duel contre {qui}", $"Duel against {qui}");
    public static string EchangeChez(string qui) => D($"Échange chez {qui}", $"Trade with {qui}");

    public static string NoteVue(string geste) => geste.Length == 0
        ? D("Place-toi au point.", "Stand on the spot.")
        : D($"Place-toi au point et fais l'émote {geste}.", $"Stand on the spot and use the {geste} emote.");
    public static string NoteVent => D("À toucher sur place.", "Touch it on the spot.");
    public static string NoteCarte => D("Se gagne au Triple Triad.", "Won at Triple Triad.");
    public static string NoteEchange => D("S'échange sur place.", "Traded on the spot.");
    public static string ToutTemps => D("À toute heure, par tous les temps.", "At any hour, in any weather.");
    public static string TouteHeure => D("À toute heure.", "At any hour.");
    public static string HeureDEorzea(IEnumerable<string> plages) => D(
        $"{Phrase(string.Join(" et ", plages))}, heure d'Éorzéa.",
        $"{Phrase(string.Join(" and ", plages))}, Eorzea time.");
    public static string Plage(string de, string a) => D($"de {de} à {a}", $"from {de} to {a}");
    public static string ParTemps(IEnumerable<string> temps) => D(
        $"Par ce temps : {string.Join(", ", temps)}.",
        $"In this weather: {string.Join(", ", temps)}.");

    private static string Phrase(string t) => t.Length == 0 ? t : char.ToUpper(t[0]) + t[1..];

    public static string PoserLeDrapeau => D("Poser le drapeau", "Place the flag");
    public static string DrapeauPose => D("Drapeau posé, ouvrir la carte", "Flag placed, open the map");
    public static string OuvrirLaCarte => D("Ouvrir la carte", "Open the map");

    public static string YAller => D("Y aller", "Go there");
    public static string SArreter => D("S'arrêter", "Stop");
    public static string YAllerAide => D(
        $"{Trajet.Guide} t'y emmène, téléportation comprise.",
        $"{Trajet.Guide} takes you there, teleports included.");
    public static string YAllerSans => D(
        $"Pour t'y rendre d'un clic, il faut le plugin {Trajet.Guide}.",
        $"To get there in one click, you need the {Trajet.Guide} plugin.");
    public static string YAllerPasPret => D(
        $"{Trajet.Guide} n'est pas encore prêt.",
        $"{Trajet.Guide} is not ready yet.");
    public static string YAllerOccupe => D(
        "Pas en combat, ni en mission.",
        "Not in combat, nor in a duty.");
    public static string TrajetImpossible(string ou) => D($"Trajet impossible : {ou}", $"No route: {ou}");
    public static string TrajetImpossibleDetail => D(
        $"{Trajet.Guide} n'a pas pu t'y emmener. Le drapeau est sur la carte.",
        $"{Trajet.Guide} could not take you there. The flag is on the map.");
    public static string TrajetAuPlusPres(string ou) => D($"Au plus près : {ou}", $"As close as it gets: {ou}");
    public static string TrajetAuPlusPresDetail => D(
        "Le chemin s'arrête là, la fin est à toi. Le drapeau est sur la carte.",
        "The path ends here, the rest is yours. The flag is on the map.");

    // -------------------------------------------------------- les collections

    public static string IlTeManque => D("Il te manque", "You miss it");
    public static string TuLAs => D("Tu l'as", "You have it");
    public static string Essayer => D("Essayer", "Try on");
    public static string Voir => D("Voir", "View");
    public static string VoirLaTenue(int n) =>
        n == 1 ? D("Voir la tenue", "View the outfit") : D("Voir les tenues", "View the outfits");
    public static string PasDeCatalogue => D("Le catalogue arrive, un instant.", "The catalogue is on its way.");

    // ----------------------------------------------------------- les réglages

    public static string TonPersonnage => D("Ton personnage", "Your character");
    public static string Relie(long? derniere) => D(
        "Relié à Codex Olympia. " + (derniere is > 0 ? $"Dernier envoi {IlYA(derniere)}." : "Rien n'a encore été envoyé."),
        "Linked to Codex Olympia. " + (derniere is > 0 ? $"Last sent {IlYA(derniere)}." : "Nothing has been sent yet."));
    public static string JetonDUnAutre(string nom) => D(
        $"Attention : ce jeton remplit la fiche de {nom}.",
        $"Careful: this token fills in {nom}'s page.");
    public static string ChangerDeJeton => D("Changer de jeton", "Change token");
    public static string EnJeu => D("En jeu", "In game");
    public static string EnvoyerSeul => D("Envoyer tout seul", "Send on its own");
    public static string EnvoyerSeulAide => D(
        "À la connexion, au changement de zone et toutes les cinq minutes. Jamais en combat.",
        "At login, on zone change and every five minutes. Never in combat.");
    public static string LigneInfos => D("Ligne dans la barre d'infos", "Line in the info bar");
    public static string LigneInfosAide => D(
        "« Codex : 3 à envoyer », à côté de l'horloge du jeu.",
        "\"Codex: 3 to send\", next to the game clock.");
    public static string PetitPanneau => D("Petit panneau « Autour de moi »", "Small \"Around me\" panel");
    public static string PetitPanneauAide => D(
        "Les trois choses les plus proches, sans ouvrir la fenêtre.",
        "The three closest things, without opening the window.");
    public static string PrevenirPieces => D("Prévenir pour les pièces de tenue", "Tell me about outfit pieces");
    public static string PrevenirPiecesAide => D(
        "Une notification quand une pièce n'est pas encore dans ta coiffeuse.",
        "A notification when a piece is not in your glamour dresser yet.");
    public static string LeSite => D("Le site", "Website");
    public static string UnBug => D("Un bug ?", "A bug?");
    public static string UnCafe => D("Un café", "A coffee");
    public static string VersionN(string v) => $"Version {v}";

    // ------------------------------------------------- la première ouverture

    public static string RelieNom(string nom) => D($"Relie {nom}", $"Link {nom}");
    public static string UneSeuleFois => D(
        "Une seule fois par personnage. Ensuite, un clic coche tout.",
        "Only once per character. After that, one click ticks everything.");
    public static string Etape1 => D("Crée ton jeton", "Create your token");
    public static string Etape1Aide => D(
        "Le site s'ouvre sur la bonne page. Choisis ce personnage, puis copie le jeton.",
        "The website opens on the right page. Pick this character, then copy the token.");
    public static string Etape1Geste => D("Ouvrir le site", "Open the website");
    public static string Etape2 => D("Colle-le", "Paste it");
    public static string Etape2Aide => D(
        "Un clic suffit. Il ne sert qu'à déposer tes déblocages, rien d'autre.",
        "One click is enough. It only drops off your unlocks, nothing else.");
    public static string Etape2Geste => D("Coller mon jeton", "Paste my token");
    public static string PasUnJeton => D(
        "Ce n'est pas un jeton Codex Olympia. Copie-le sur le site, puis reviens ici.",
        "This is not a Codex Olympia token. Copy it on the website, then come back here.");
    public static string Etape3 => D("Regarde ton jeu", "Look at your game");
    public static string Etape3Aide => D(
        "Le plugin lit tes collections et te les montre avant d'envoyer quoi que ce soit.",
        "The plugin reads your collections and shows them to you before sending anything.");
    public static string Etape3Geste => D("Lire mes collections", "Read my collections");
    public static string PlusTardLien => D("Plus tard, je regarde d'abord", "Later, let me look first");
    public static string GarderMonJeton => D("Garder mon jeton", "Keep my token");

    // --------------------------------------------------------- fenêtre fermée

    public static string BarreAJour => D("Codex : à jour", "Codex: up to date");
    public static string BarreNeuf(int n) => D($"Codex : {Nb(n)} à envoyer", $"Codex: {Nb(n)} to send");
    public static string BarreLecture => D("Codex : lecture", "Codex: reading");
    public static string BarreAide => D("Ouvrir Codex Olympia", "Open Codex Olympia");
    public static string Obtenu(string nom) => D($"Obtenu : {nom}", $"You got {nom}");
    public static string NObtenus(int n) => D($"{Nb(n)} nouveautés", $"{Nb(n)} new things");
    public static string CocheDansCodex => D("Coché dans Codex Olympia", "Ticked in Codex Olympia");
}
