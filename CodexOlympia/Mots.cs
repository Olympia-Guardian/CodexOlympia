using Dalamud.Game;

namespace CodexOlympia;

/// <summary>Ce que le joueur a choisi comme langue.</summary>
public enum Langue
{
    /// <summary>Celle du client de jeu.</summary>
    Auto,
    Francais,
    Anglais,
}

/// <summary>
/// Tous les textes du plugin, en deux langues.
///
/// Des propriétés plutôt qu'un dictionnaire : le compilateur refuse alors un
/// texte oublié, là où une clé manquante ne se voit qu'à l'exécution. La
/// langue suit le client de jeu par défaut.
/// </summary>
public static partial class Mots
{
    public static bool Fr { get; private set; } = true;

    /// <summary>Fixe la langue. `Auto` suit le client, et tout ce qui n'est pas
    /// français passe en anglais : c'est la langue commune du jeu.</summary>
    public static void Choisir(Langue choix, ClientLanguage jeu)
    {
        Fr = choix switch
        {
            Langue.Francais => true,
            Langue.Anglais => false,
            _ => jeu == ClientLanguage.French,
        };
    }

    private static string D(string fr, string en) => Fr ? fr : en;

    public static string Reessayer => D("Réessayer", "Try again");

    public static string RienNePart => D("rien n'est envoyé à cette étape", "nothing is sent at this step");

    public static string OnRecupere => D("On récupère tes déblocages", "Fetching your unlocks");
    public static string Lecture => D("lecture", "reading");
    public static string EnAttente => D("en attente", "waiting");

    public static string NonLu => D("non lu", "not read");
    public static string ToutCompris(int fait, int total) => D(
        $"Tout compris : {fait} / {total}. Le compte suit la base du classement, comme sur le site : ni boutique, ni limité dans le temps, ni JcJ classé, ni provenance inconnue.",
        $"Everything included: {fait} / {total}. The count follows the ranking base, as on the website: no store, no time-limited items, no ranked PvP, no unknown source.");
    public static string PasEncoreLisible => D(
        "Le plugin ne sait pas encore lire cette collection dans le jeu. Coche-la sur le site en attendant.",
        "The plugin cannot read this collection in game yet. Tick it on the website in the meantime.");
    public static string Relire => D("Relire", "Rescan");

    public static string ATrancher => D("À trancher dans l'application", "To settle in the app");

    public static string PasDePerso => D("Connecte-toi avec un personnage.", "Log in with a character.");
    public static string PasDeJeton => D("aucun jeton pour ce personnage", "no token for this character");

    public static string Langue_ => D("Langue", "Language");
    public static string LangueAuto => D("Celle du jeu", "Game language");

    public static string CatalogueAbsent => D("catalogue absent", "catalogue missing");
    public static string BestiaireNonCharge => D(
        "le jeu n'a pas encore reçu la liste de tes bêtes : ouvre ton bestiaire une fois, puis regarde à nouveau",
        "the game has not received your list of beasts yet: open your bestiary once, then look again");
    public static string PersoNonCharge => D(
        "le jeu n'a pas encore chargé ton personnage : regarde à nouveau dans un instant",
        "the game has not loaded your character yet: look again in a moment");
    public static string RecettesNonRecues => D(
        "le jeu ne marque encore aucune recette pour ce personnage : soit il ne les a pas reçues, soit rien " +
        "n'a encore été fabriqué. Ouvre ton carnet d'artisanat une fois, puis regarde à nouveau",
        "the game marks no recipe for this character yet: either it has not received them, or nothing has " +
        "been crafted so far. Open your crafting log once, then look again");
    public static string CarnetDuPrecedent => D(
        "le jeu montre encore le carnet du personnage précédent : ouvre ton carnet une fois, puis regarde à nouveau",
        "the game still shows the previous character's log: open your log once, then look again");
    public static string RapportEnAttente => D(
        "en attente du serveur : le jeu n'a pas encore reçu ton rapport du front bozjien, regarde à nouveau dans un instant",
        "waiting for the server: the game has not received your Bozjan field records yet, look again in a moment");
    public static string RapportDuPrecedent => D(
        "le jeu montre encore le rapport du front bozjien du personnage précédent : regarde à nouveau après ta prochaine connexion",
        "the game still shows the previous character's field records: look again after your next login");
    public static string RecoltesIllisibles(int n) => n == 1
        ? D("1 entrée du carnet ne se lit pas dans le jeu : coche-la sur le site.",
            "1 log entry cannot be read in game: tick it on the website.")
        : D($"{n} entrées du carnet ne se lisent pas dans le jeu : coche-les sur le site.",
            $"{n} log entries cannot be read in game: tick them on the website.");
    public static string BestiaireLu(int trouves, int total, string noms) => D(
        $"bestiaire : {trouves} bêtes lues sur {total}" + (noms.Length > 0 ? $" : {noms}" : "") +
        ". Le détail est dans le journal Dalamud (/xllog).",
        $"bestiary: {trouves} beasts read out of {total}" + (noms.Length > 0 ? $": {noms}" : "") +
        ". Details are in the Dalamud log (/xllog).");
    public static string OuvreSucces => D(
        "ouvre ton carnet de succès une fois, puis regarde à nouveau",
        "open your achievements log once, then look again");
    public static string OuvrePortraits => D(
        "ouvre l'éditeur de portrait ou celui de ta carte d'aventurier : la lecture se fait à son ouverture",
        "open the portrait editor or your adventurer plate editor: it is read as it opens");
    public static string PortraitsRetenus => D(
        "d'après la dernière ouverture de l'éditeur de portrait : un portrait obtenu depuis apparaîtra à la prochaine",
        "as of the last time the portrait editor was open: a portrait earned since then shows up next time");
    public static string OuvreArmoire => D(
        "ouvre une fois ton armoire chez un rassembleur pour que le jeu la charge",
        "open your armoire at a Calamity Salvager once so the game loads it");
    public static string OuvreCoiffeuse => D(
        "ouvre ta coiffeuse mirage une fois, puis regarde à nouveau : le jeu ne charge son " +
        "contenu qu'à ce moment-là",
        "open your glamour dresser once, then look again: the game only loads its contents then");
    public static string OuvreLesDeux => D(
        "ouvre ta coiffeuse mirage et ton armoire chez un rassembleur, puis regarde à nouveau",
        "open your glamour dresser and your armoire at a Calamity Salvager, then look again");
    public static string TenuesDeduites => D("elles se déduisent des pièces", "derived from the pieces");
    public static string Depots(int coiffeuse, string armoire) =>
        D($"coiffeuse : {coiffeuse} objets, armoire : {armoire}",
            $"dresser: {coiffeuse} items, armoire: {armoire}");
    public static string ArmoireNonChargee => D("non chargée", "not loaded");
    public static string ArmoirePieces(int n) => D($"{n} pièces", $"{n} pieces");

    public static string RienAEnvoyer =>
        D("rien à envoyer : aucune collection n'a pu être lue", "nothing to send: no collection could be read");
    public static string ServeurInjoignable(string quoi) =>
        D("le serveur est injoignable : " + quoi, "the server is unreachable: " + quoi);
    public static string EnvoyeAvecRapport => D(
        "envoyé. Le rapport t'attend dans les notifications de Codex Olympia.",
        "sent. The report is waiting in your Codex Olympia notifications.");
    public static string EnvoyeRienDeNeuf => D(
        "envoyé. Rien de nouveau : l'application savait déjà tout ça.",
        "sent. Nothing new: the app already knew all of it.");
    public static string ReponseIllisible =>
        D("le serveur a répondu quelque chose d'illisible", "the server replied with something unreadable");
    public static string JetonRefuse => D(
        "jeton refusé. Il a peut-être été révoqué : refais-en un dans la page de compte.",
        "token refused. It may have been revoked: make a new one on the account page.");
    public static string PersoNonVerifie => D(
        "le personnage de ce jeton n'est plus vérifié sur ton compte.",
        "this token's character is no longer verified on your account.");
    public static string JetonSansPerso => D(
        "ce jeton date d'avant et ne désigne aucun personnage. Révoque-le et refais-en un.",
        "this token predates the change and names no character. Revoke it and make a new one.");
    public static string TropDEnvois =>
        D("trop d'envois d'affilée. Laisse passer un moment.", "too many sends in a row. Wait a moment.");
    public static string PhotoRefusee(string quoi) =>
        D("photo refusée : " + quoi, "snapshot refused: " + quoi);
    public static string ServeurRepondu(int code) =>
        D($"le serveur a répondu {code}.", $"the server replied {code}.");
    public static string LectureEchouee(string quoi) =>
        D("la lecture du jeu a échoué : " + quoi, "reading the game failed: " + quoi);

    public static string AideCommande =>
        D("Ouvre la fenêtre de Codex Olympia.", "Opens the Codex Olympia window.");

    public static string SoutienAide => D(
        "Le plugin et l'application sont gratuits, et le resteront.",
        "The plugin and the app are free, and will stay that way.");

    public static string NPiecesDeTenue(int n) => D($"{Nb(n)} pièces de tenue", $"{Nb(n)} outfit pieces");
    public static string TenueAvance(string tenue, int n, int total) =>
        D($"{tenue} : {n}/{total}", $"{tenue}: {n}/{total}");
    public static string ADeposer(int n) => n == 1
        ? D("Dépose-la dans ta coiffeuse pour qu'elle compte.", "Put it in your glamour dresser so it counts.")
        : D("Dépose-les dans ta coiffeuse pour qu'elles comptent.", "Put them in your glamour dresser so they count.");

    public static string EtAutres(int n) => D(n == 1 ? "et 1 autre" : $"et {Nb(n)} autres", $"and {Nb(n)} more");

    // (PLG-R41 à R43 : l'état en deux mots, les étapes du geste, les compteurs.)

    // ------------------------------------------------------------- la galerie

    public static string GalerieRechercher => D("Rechercher…", "Search…");
    public static string GalerieAucune => D(
        "Aucune entrée ne correspond à ces filtres.",
        "No entry matches these filters.");

    // ------------------------------------------------ les filtres (PLG-R67)

    public static string Filtres => D("Filtres", "Filters");
    public static string FiltresActifs(int n) => n == 1
        ? D("Un filtre agit sur cette collection", "One filter applies to this collection")
        : D($"{n} filtres agissent sur cette collection", $"{n} filters apply to this collection");
    public static string FiltresNote => D(
        "Les filtres changent ce que la grille montre, jamais les compteurs.",
        "Filters change what the grid shows, never the counters.");
    public static string FiltresCommuns => D("Pour tous les écrans", "On every screen");
    public static string FiltresEcran => D("Sur cet écran", "On this screen");
    public static string FiltresTout => D("Tout", "All");
    public static string FiltresPossedes => D("Possédés", "Owned");
    public static string FiltresManquants => D("Manquants", "Missing");
    public static string FiltresEchange => D("Échange", "Trading");
    public static string FiltresEchangeables => D("Échangeables", "Tradeable");
    public static string FiltresNonEchangeables => D("Non échangeables", "Not tradeable");
    public static string FiltresExtension => D("Extension", "Expansion");
    public static string FiltresToutesExtensions => D("Toutes les extensions", "All expansions");
    public static string FiltresExclure => D("Exclure", "Exclude");
    public static string Exclusion(string motif) => motif switch
    {
        "boutique" => D("La boutique en ligne", "The online store"),
        "limite" => D("Ce qui est limité dans le temps", "Time-limited items"),
        "classe" => D("Le JcJ classé", "Ranked PvP"),
        _ => D("La provenance inconnue", "Unknown sources"),
    };
    public static string FiltresExclureNote => D(
        "Ce que tu possèdes reste, et ce qu'un événement en cours donne aussi.",
        "What you own stays, and so does what a running event gives.");
    public static string FiltresSource => D("Façon d'obtenir", "How to get it");
    public static string FiltresReinitialiser => D("Réinitialiser les filtres", "Reset the filters");
    public static string GalerieToutesSources => D("Toutes les sources", "All sources");
    public static string GaleriePasEncore => D(
        "Cette collection n'est pas encore dans la galerie : le jeu et l'application ne numérotent pas ses entrées pareil.",
        "This collection is not in the gallery yet: the game and the app number its entries differently.");
    public static string GalerieCompte(int fait, int total) => $"{fait} / {total}";
    public static string GalerieObtention => D("Comment l'obtenir", "How to get it");
    public static string GalerieSourceInconnue => D(
        "L'application ne sait pas d'où vient cet objet.",
        "The app does not know where this one comes from.");
    public static string GaleriePatch(string n) => D($"Patch {n}", $"Patch {n}");
    public static string GaleriePlusObtenable => D("Plus obtenable", "No longer obtainable");
    public static string GalerieEvenementEnCours => D("Événement en cours", "Event running");
    public static string GalerieEvenementAVenir => D("Événement à venir", "Upcoming event");
    public static string GalerieEchangeOuvert => D("Échange encore ouvert", "Exchange still open");
    public static string GalerieJusquau(string nom, DateTime fin) =>
        D($"{nom}, jusqu'au {fin.ToLocalTime():d MMMM}", $"{nom}, until {fin.ToLocalTime():d MMMM}");
    public static string GalerieDesLe(string nom, DateTime debut) =>
        D($"{nom}, dès le {debut.ToLocalTime():d MMMM}", $"{nom}, from {debut.ToLocalTime():d MMMM}");
    public static string GalerieJusquauPatch(string nom, string patch) =>
        D($"{nom}, jusqu'au patch {patch}", $"{nom}, until patch {patch}");
    public static string GalerieFermer => D("Fermer", "Close");
    public static string GaleriePieces(int n) => n == 1
        ? D("Une pièce", "One piece")
        : D($"{n} pièces", $"{n} pieces");
    public static string GalerieToutEssayer => D("Tout essayer", "Try the whole set");
    public static string GalerieEssayer => D("Clic : essayer", "Click to try on");
    public static string GalerieClicDroit => D("Clic droit : essayer", "Right-click to try on");
    public static string GalerieVoirCarte => D("Voir sur la carte", "Show on the map");
    public static string GalerieChez(string qui, string ou) =>
        qui.Length > 0 && ou.Length > 0 ? D($"{qui}, {ou}", $"{qui}, {ou}")
        : qui.Length > 0 ? qui
        : ou;
    public static string GalerieEntamee(int fait, int total) =>
        D(fait == 1 ? $"1 pièce sur {total}" : $"{fait} pièces sur {total}", $"{fait} of {total} pieces");

    /// <summary>La famille d'une source, telle que l'application la nomme : les
    /// mêmes mots des deux côtés, pour qu'on s'y retrouve.</summary>
    public static string Famille(string genre) => genre switch
    {
        "Trial" => D("Défi", "Trial"),
        "Raid" => D("Raid", "Raid"),
        "Chaotic Raid" => D("Raid chaotique", "Chaotic Raid"),
        "Dungeon" => D("Donjon", "Dungeon"),
        "V&C Dungeon" => D("Donjon variant/critérié", "V&C Dungeon"),
        "Deep Dungeon" => D("Donjon sans fond", "Deep Dungeon"),
        "Occult Crescent" => D("Île de Lunule", "Occult Crescent"),
        "Bozja" => D("Bozja", "Bozja"),
        "Eureka" => D("Eurêka", "Eureka"),
        "Hunts" => D("Chasses", "Hunts"),
        "FATE" => D("ALÉA", "FATE"),
        "Treasure Hunt" => D("Chasse aux trésors", "Treasure Hunt"),
        "Tribal" => D("Tribus", "Tribal Quests"),
        "Allied Society" => D("Peuples alliés", "Allied Societies"),
        "Quest" => D("Quête", "Quest"),
        "Achievement" => D("Haut fait", "Achievement"),
        "Wondrous Tails" => D("Carnet fabuleux", "Wondrous Tails"),
        "Gold Saucer" => D("Gold Saucer", "Gold Saucer"),
        "PvP" => D("JcJ", "PvP"),
        "Island Sanctuary" => D("Îlot paradisiaque", "Island Sanctuary"),
        "Cosmic Exploration" => D("Exploration cosmique", "Cosmic Exploration"),
        "Skybuilders" => D("Restauration d'Ishgard", "Ishgardian Restoration"),
        "Crafting" => D("Artisanat", "Crafting"),
        "Gathering" => D("Récolte", "Gathering"),
        "Voyages" => D("Expéditions", "Voyages"),
        "Venture" => D("Missions de servant", "Retainer Ventures"),
        "Purchase" => D("Achat", "Purchase"),
        "Premium" => D("Boutique en ligne", "Online Store"),
        "Event" => D("Événement passé", "Past Event"),
        "NPC" => D("Duel de PNJ", "NPC Duel"),
        "Beastmaster" => D("Dresseur", "Beastmaster"),
        "Blue Mage" => D("Mage bleu", "Blue Mage"),
        "Fishing" => D("Pêche", "Fishing"),
        "Spearfishing" => D("Harpon", "Spearfishing"),
        "Sightseeing" => D("Exploration", "Sightseeing"),
        "AetherCurrent" => D("Vent éthéré", "Aether Current"),
        "Other" => D("Autre", "Other"),
        _ => genre,
    };
    public static string Fermer => D("Fermer", "Close");
    public static string Reduire => D("Réduire", "Minimize");
    public static string Deplier => D("Déplier", "Restore");

    public static string EtatPerso => D("Pas de personnage", "No character");
    public static string EtatLecture => D("Lecture en cours", "Reading");

    public static string EtatEnvoi => D("Envoi", "Sending");
    public static string EtatAJour => D("À jour", "Up to date");
    public static string EtatARegarder => D("À regarder", "Not read yet");

    public static string Jamais => D("jamais", "never");
    public static string PasEncoreLues(int n) => n == 1
        ? D("1 entrée que le jeu n'a pas encore chargée : on relit dans un instant.",
            "1 entry the game has not loaded yet: we will read again in a moment.")
        : D($"{n} entrées que le jeu n'a pas encore chargées : on relit dans un instant.",
            $"{n} entries the game has not loaded yet: we will read again in a moment.");
    public static string ToutRenvoyer => D("Tout renvoyer", "Send it all again");
    public static string ToutRenvoyerAide => D(
        "À utiliser si tu as décoché des choses sur le site : le plugin ne voit pas ce que "
        + "tu y changes, et sans ça il croit avoir déjà tout envoyé.",
        "Use this if you unticked things on the site: the plugin cannot see what you change "
        + "there, and without this it believes it already sent everything.");

    /// <summary>Un moment passé, dit en gros : « il y a 2 h ».</summary>
    public static string IlYA(long? quand)
    {
        if (quand is null or <= 0) return Jamais;
        var ecart = TimeSpan.FromMilliseconds(Math.Max(0, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - quand.Value));
        if (ecart.TotalMinutes < 1) return D("à l'instant", "just now");
        if (ecart.TotalHours < 1) return D($"il y a {ecart.TotalMinutes:F0} min", $"{ecart.TotalMinutes:F0} min ago");
        if (ecart.TotalDays < 1) return D($"il y a {ecart.TotalHours:F0} h", $"{ecart.TotalHours:F0} h ago");
        return ecart.TotalDays < 30
            ? D($"il y a {ecart.TotalDays:F0} j", $"{ecart.TotalDays:F0} d ago")
            : D("il y a longtemps", "a long time ago");
    }

    public static string Discord => "Discord";
    public static string Bugs => D("Signaler un bug", "Report a bug");
}
