using System.Net.Http;
using System.Text.Json;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.Command;
using Dalamud.Game.Inventory;
using Dalamud.Game.Inventory.InventoryEventArgTypes;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;

namespace CodexOlympia;

/// <summary>
/// Le plugin de synchronisation.
///
/// Il ne surveille rien et n'envoie rien de lui-meme. Il attend qu'on le lui
/// demande, lit le jeu, montre ce qu'il a lu, et n'envoie que si on le lui dit.
/// Le rangement automatique est l'affaire de l'autre plugin, Codex Olympia
/// Automatisation : celui-ci ne fait qu'ajouter un mot dans le journal quand
/// une piece de tenue arrive.
/// </summary>
public sealed partial class Plugin : IDalamudPlugin
{
    private const string Commande = "/codex";

    private readonly IDalamudPluginInterface pi;
    private readonly ICommandManager commandes;
    private readonly IClientState etat;
    private readonly IPlayerState perso;
    private readonly IDataManager donnees;
    private readonly IPluginLog journal;
    private readonly IChatGui discussion;
    private readonly IGameInventory sacs;
    private readonly ICondition condition;
    private readonly IFramework cadre;

    /// <summary>Ce que Dalamud sait dire des déblocages, tenu à jour d'un patch
    /// à l'autre (PLG-R55).</summary>
    private readonly IUnlockState deblocages;

    /// <summary>L'ouverture et la fermeture des fenêtres du jeu.</summary>
    private readonly IAddonLifecycle cycle;

    /// <summary>Le joueur et sa position, pour « Autour de moi ».</summary>
    private readonly IObjectTable objets;
    private readonly IDtrBar barre;
    private readonly INotificationManager avis;
    private readonly Ui.Polices polices;
    public ITextureProvider Textures { get; }

    private readonly WindowSystem fenetres = new("CodexOlympia");
    private readonly Fenetre fenetre;
    private readonly PetitPanneau panneau;
    /// <summary>Le catalogue pèse vingt mégaoctets tel quel, dix fois moins
    /// compressé : sans le demander, le serveur l'envoie entier.</summary>
    private readonly HttpClient http = new(new HttpClientHandler
    {
        AutomaticDecompression = System.Net.DecompressionMethods.All,
    })
    {
        Timeout = TimeSpan.FromSeconds(30),
    };

    public Reglages Reglages { get; }

    /// <summary>Le nom et le visage du personnage, tels que l'application les
    /// montre (PLG-R40). Demandes a l'ouverture de la fenetre, une fois.</summary>
    public Visage Visage { get; }

    public Catalogue? Catalogue { get; private set; }

    /// <summary>Ce qui existe, lu dans les tables du client (PLG-R46). Bati une
    /// fois au demarrage : les tables ne bougent pas d'une session a l'autre.</summary>
    /// <summary>Ce que le jeu répond pour la galerie, collection par collection,
    /// gardé d'une image sur l'autre : la question est brève mais il y en a neuf
    /// cents, et la fenêtre se redessine soixante fois par seconde. Une valeur
    /// nulle dit que le jeu n'a pas de question à numéro pour cette
    /// collection.</summary>
    private readonly Dictionary<string, HashSet<uint>?> galerie = new();

    /// <summary>Ce que la galerie montre d'une collection : les entrées
    /// visibles, et celles que le joueur possède parmi elles.</summary>
    public sealed record VueGalerie(List<Entree> Entrees, HashSet<uint> Mien);

    private readonly Dictionary<string, VueGalerie> vues = new();

    /// <summary>
    /// Ce que la galerie a à montrer pour une collection : tout ce qui existe,
    /// et ce que le joueur en possède. Les filtres n'y touchent pas : la
    /// rangée, le pied et les tuiles comptent la collection, et seule la
    /// grille suit les filtres (PLG-R67).
    /// </summary>
    public VueGalerie Vue(string cle)
    {
        if (vues.TryGetValue(cle, out var deja)) return deja;
        var toutes = Tables.TryGetValue(cle, out var l) ? l : [];
        var vue = new VueGalerie(toutes, GalerieAMoi(cle) ?? DepuisReleve(cle));
        vues[cle] = vue;
        return vue;
    }

    /// <summary>Ce que la dernière lecture a trouvé, pour les collections dont
    /// le jeu n'a pas de question à numéro.</summary>
    private HashSet<uint> DepuisReleve(string cle)
    {
        var r = Releves.FirstOrDefault(x => x.Cle == cle);
        return r is null ? [] : [.. r.Trouves];
    }

    /// <summary>Ce que le joueur possède parmi ce que la galerie montre, ou rien
    /// quand le jeu ne sait pas répondre par numéro.</summary>
    public HashSet<uint>? GalerieAMoi(string cle)
    {
        if (galerie.TryGetValue(cle, out var deja)) return deja;
        var vu = Tables.TryGetValue(cle, out var entrees) ? Photo.Possedes(cle, entrees, Catalogue, donnees, deblocages) : null;
        galerie[cle] = vu;
        return vu;
    }

    /// <summary>
    /// Fait essayer un objet au personnage (PLG-R51).
    ///
    /// Le jeu empile ce qu'on lui donne : rappeler la méthode pièce après
    /// pièce habille la silhouette de toute la tenue. Rien n'est acheté, rien
    /// n'est équipé, et le joueur referme la fenêtre quand il veut.
    /// </summary>
    public void Essayer(uint objet)
    {
        if (objet == 0) return;
        FFXIVClientStructs.FFXIV.Client.UI.Agent.AgentTryon.TryOn(0u, objet, 0, 0, 0, false);
    }

    /// <summary>Après une lecture, ce qui était gardé ne vaut plus.</summary>
    public void OublierGalerie()
    {
        galerie.Clear();
        vues.Clear();
        pontLunettes = null;
        pontCoiffures = null;
        OublierEnvirons();
        fenetre?.OublierGalerie();
    }

    /// <summary>Du numéro de modèle de lunettes vers le numéro du catalogue.</summary>
    private Dictionary<uint, uint>? pontLunettes;

    /// <summary>
    /// Le numéro du catalogue pour une entrée de la galerie.
    ///
    /// Les deux numérotations coïncident partout, sauf pour les lunettes : le
    /// catalogue les numérote à sa façon, la galerie par la ligne du modèle
    /// dans la table du jeu. Sans ce pont, la fiche d'une paire de lunettes
    /// n'aurait ni patch ni source.
    /// </summary>
    public uint NumeroCatalogue(string cle, uint id)
    {
        if (cle == "facewear")
        {
            pontLunettes ??= BatirPontLunettes();
            return pontLunettes.GetValueOrDefault(id, id);
        }
        if (cle == "hairstyles")
        {
            pontCoiffures ??= BatirPontCoiffures();
            return pontCoiffures.GetValueOrDefault(id, id);
        }
        return id;
    }

    /// <summary>Du numero de brochure vers le numero du catalogue.</summary>
    private Dictionary<uint, uint>? pontCoiffures;

    private Dictionary<uint, uint> BatirPontCoiffures()
    {
        var pont = new Dictionary<uint, uint>();
        if (Catalogue is not { } cat || !cat.Objets.TryGetValue("hairstyles", out var liens)) return pont;
        foreach (var (idCatalogue, objet) in liens)
            if (objet != 0) pont[objet] = idCatalogue;
        return pont;
    }

    private Dictionary<uint, uint> BatirPontLunettes()
    {
        var pont = new Dictionary<uint, uint>();
        if (Catalogue is not { } cat || !cat.Objets.TryGetValue("facewear", out var liens)) return pont;
        var objets = donnees.GetExcelSheet<Item>();
        foreach (var (idCatalogue, objet) in liens)
        {
            if (objet == 0) continue;
            var numero = objets.GetRowOrDefault(objet)?.AdditionalData.RowId ?? 0;
            if (numero != 0) pont[numero] = idCatalogue;
        }
        return pont;
    }

    /// <summary>Où se trouve ce qui s'obtient, quand le jeu le sait (PLG-R50).</summary>
    public Lieux Lieux { get; }

    /// <summary>Ce que les tables du client savent dire.</summary>
    public Jeu Jeu { get; private set; } = new(
        new Dictionary<string, List<Entree>>(),
        new Dictionary<uint, uint[]>(),
        new Dictionary<uint, Entree>(),
        new Dictionary<uint, uint>());

    public IReadOnlyDictionary<string, List<Entree>> Tables { get; private set; } =
        new Dictionary<string, List<Entree>>();
    public List<Releve> Releves { get; private set; } = [];

    /// <summary>Le personnage que <see cref="Releves"/> decrit (PLG-R79).</summary>
    private ulong relevesPour;

    /// <summary>Vrai quand la passe en cours appartient a la chaine de
    /// revérification, faux pour une collection relue a la demande.</summary>
    private bool passeDeChaine;

    /// <summary>Ce que la derniere lecture a vu dans les depots.</summary>
    public Coffre? Coffre { get; private set; }

    /// <summary>Les depots tels que la derniere photo les a vus, relus des
    /// reglages pour le personnage connecte : la memoire qui survit a la
    /// session. L'avis en jeu s'en sert tant qu'aucune photo n'a ete reprise.</summary>
    private Coffre? depotsRetenus;

    /// <summary>Le personnage pour lequel <see cref="depotsRetenus"/> a ete relu.</summary>
    private ulong depotsPour;

    /// <summary>Les etapes qui restent a lire. La lecture complete y met tout
    /// Photo.Ordre ; une relecture ciblee n'y met qu'une collection et ce qui
    /// depend d'elle.</summary>
    private readonly Queue<string> file = new();

    /// <summary>
    /// La boîte aux lettres du fil du jeu : un fil de fond ne touche jamais au
    /// plugin ni au jeu, il dépose ici et <see cref="Tour"/> exécute à l'image
    /// suivante. Dalamud n'accepte le journal de discussion que de là.
    /// </summary>
    private readonly System.Collections.Concurrent.ConcurrentQueue<System.Action> boite = new();

    /// <summary>Fait faire ceci au prochain tour, sur le fil du jeu.</summary>
    private void SurLeFilDuJeu(System.Action quoi) => boite.Enqueue(quoi);

    /// <summary>Combien d'etapes la lecture en cours a franchies, et sur combien.
    /// Zero sur zero quand rien n'est en cours.</summary>
    public int Faites { get; private set; }
    public int AFaire { get; private set; }
    public bool LectureEnCours => file.Count > 0;
    /// <summary>L'etape en train d'etre lue, ou rien.</summary>
    public string? EnCours => file.Count > 0 ? file.Peek() : null;

    /// <summary>L'etape qui lira cette collection : les tenues et les pieces
    /// sortent de l'etape « outfitpieces », tout le reste porte son nom.</summary>
    public static string EtapeDe(string cle) => cle == "outfits" ? "outfitpieces" : cle;

    /// <summary>Ce qu'une etape produit comme releves : c'est ce qu'il faut
    /// retirer avant de la rejouer, sans toucher au reste.</summary>
    private static string[] EmisPar(string etape) =>
        etape == "outfitpieces" ? ["outfitpieces", "outfits"] : [etape];

    /// <summary>Vrai si cette collection attend son tour dans la file.</summary>
    public bool EnFile(string cle) => file.Contains(EtapeDe(cle));

    /// <summary>Quand la revérification doit partir, en secondes de jeu. Zéro :
    /// aucune n'est due.</summary>
    private double reverifieA;

    /// <summary>Le délai entre deux relectures : assez pour que le jeu ait fini
    /// de charger ce qu'il chargeait, assez court pour qu'on ne l'attende pas.</summary>
    private const double DelaiReverification = 2.0;

    /// <summary>Combien de relectures avant de conclure que zéro est la vraie
    /// réponse. Un personnage qui n'a aucune barde renverra zéro pour toujours,
    /// et rien ne distingue ce zéro-là d'une table pas encore chargée : sans
    /// plafond, on relirait jusqu'à la déconnexion.</summary>
    private const int MaxRelectures = 8;

    /// <summary>Relectures automatiques faites depuis la dernière lecture complète.</summary>
    private int relectures;

    /// <summary>L'empreinte de la passe précédente : ce que chaque collection
    /// douteuse avait trouvé, regardé, et n'avait pas su lire. Vide avant la
    /// première passe.</summary>
    private string empreinte = string.Empty;

    /// <summary>Vrai tant que la chaîne de revérification n'a pas conclu : rien ne
    /// part pendant ce temps, un relevé à zéro pourrait être un relevé en retard.</summary>
    public bool EnVerification { get; private set; }

    /// <summary>Calculées une fois par passe : le tri compare des listes de
    /// milliers d'entrées, et la fenêtre le demande pour chaque tuile et à
    /// chaque image.</summary>
    private readonly HashSet<string> douteuses = [];

    public bool Douteuse(string cle) => douteuses.Contains(cle);

    /// <summary>Refait le tri, à la fin d'une passe de lecture.</summary>
    private void RecalculerDouteuses()
    {
        douteuses.Clear();
        // Une étape par relevé qu'elle porte en propre : les tenues, que l'étape
        // des pièces émet en plus, se jugent avec elle.
        foreach (var r in Releves)
            if (EtapeDe(r.Cle) == r.Cle && SentLeRetard(r.Cle))
                douteuses.Add(r.Cle);
    }

    /// <summary>Trois signes de retard : une collection lue entièrement vide
    /// (PLG-R33), une portée effondrée (PLG-R44), ou ce qui est déjà parti qui
    /// ne se retrouve pas (PLG-R45).</summary>
    private bool SentLeRetard(string cle)
    {
        var r = Releves.FirstOrDefault(x => x.Cle == cle);
        if (r is null || r.Empeche is not null || r.Total == 0) return false;
        // Une entrée que le jeu n'a pas su donner : lecture en retard (PLG-R44).
        if (r.NonLues > 0) return true;
        // Vide alors que le catalogue en connaît : une liste pas encore
        // remplie répond zéro quelle que soit la question.
        if (r.Trouves.Count == 0) return true;
        // Et, pour toutes : ce qui est déjà parti doit se retrouver (PLG-R45).
        return PerdDuDejaEnvoye(r);
    }

    /// <summary>
    /// La lecture retrouve-t-elle ce qui est déjà parti (PLG-R45) ? Un
    /// déverrouillage acquis le reste.
    ///
    /// Trois garde-fous : une entrée hors de la portée déclarée ne prouve rien,
    /// une entrée retirée du catalogue entre deux patchs ferait douter pour
    /// toujours, et ce qu'une lecture fausse avait envoyé ne compte plus une
    /// fois la lecture corrigée (PLG-R64).
    /// </summary>
    private bool PerdDuDejaEnvoye(Releve r)
    {
        if (ContentId == 0 || DejaEnvoye(ContentId, r) is not { Count: > 0 } envoyes) return false;
        if (Catalogue is null || !Catalogue.Ids.TryGetValue(r.Cle, out var connus)) return false;

        var catalogue = new HashSet<uint>(connus);
        var vus = new HashSet<uint>(r.Trouves);
        var portee = r.Portee is null ? null : new HashSet<uint>(r.Portee);
        foreach (var id in envoyes)
        {
            if (vus.Contains(id)) continue;
            if (!catalogue.Contains(id)) continue;
            if (portee is not null && !portee.Contains(id)) continue;
            return true;
        }
        return false;
    }

    public Retour? Dernier { get; private set; }
    public bool EnvoiEnCours { get; private set; }

    /// <summary>Zero tant qu'aucun personnage n'est connecte.</summary>
    public ulong ContentId => etat.IsLoggedIn ? perso.ContentId : 0;

    /// <summary>Le jeton du personnage connecte, ou rien.</summary>
    public string Jeton =>
        ContentId != 0 && Reglages.Jetons.TryGetValue(ContentId, out var j) ? j : string.Empty;

    /// <summary>Le reglage d'accessibilite de Dalamud, lu par le dessin, qui
    /// n'a pas acces au plugin (PLG-R41).</summary>
    public static bool MoinsDeMouvement { get; private set; }

    public Plugin(
        IDalamudPluginInterface pi,
        ICommandManager commandes,
        IClientState etat,
        IPlayerState perso,
        IDataManager donnees,
        IPluginLog journal,
        IChatGui discussion,
        IGameInventory sacs,
        ITextureProvider textures,
        ICondition condition,
        IFramework cadre,
        IUnlockState deblocages,
        IAddonLifecycle cycle,
        ISigScanner signatures,
        IObjectTable objets,
        IDtrBar barre,
        INotificationManager avis)
    {
        Textures = textures;
        this.deblocages = deblocages;
        this.cycle = cycle;
        this.objets = objets;
        this.barre = barre;
        this.avis = avis;
        Ui.Images.Poser(textures);
        // Ce que le client ne garde qu'avec une fenêtre ouverte se relit à son
        // ouverture (PLG-R65).
        foreach (var (_, noms) in Photo.RelireALOuverture)
            cycle.RegisterListener(AddonEvent.PostSetup, noms, SurFenetreOuverte);
        this.pi = pi;
        this.commandes = commandes;
        this.etat = etat;
        this.perso = perso;
        this.donnees = donnees;
        this.journal = journal;
        this.discussion = discussion;
        this.sacs = sacs;
        this.condition = condition;
        this.cadre = cadre;

        Reglages = pi.GetPluginConfig() as Reglages ?? new Reglages();
        // Une configuration d'avant les filtres passe à la forme du jour (PLG-R67).
        if (Reglages.Passer()) pi.SavePluginConfig(Reglages);
        Mots.Choisir(Reglages.Langue, etat.ClientLanguage);
        MoinsDeMouvement = pi.UiBuilder.ShouldUseReducedMotion;

        Visage = new Visage(http, textures, journal, SurLeFilDuJeu);
        Lieux = new Lieux(donnees, journal);
        Alentours = new Alentours(donnees, journal);
        polices = new Ui.Polices(pi.UiBuilder, journal, etat.ClientLanguage == Dalamud.Game.ClientLanguage.Japanese);
        // Le rapport du front bozjien vit là où FFXIVClientStructs ne décrit
        // rien : ses deux places se cherchent une fois, par leurs signatures
        // (PLG-R78).
        Bozja.Trouver(signatures, journal);
        try
        {
            // Chaque collection se batit pour son compte : une table que le
            // client ne decrit plus pareil ne doit emporter qu'elle (PLG-R59).
            Jeu = CodexOlympia.Tables.Batir(donnees, journal);
            Tables = Jeu.Collections;
        }
        catch (Exception e)
        {
            // Le filet de securite : meme un echec que la construction n'a pas
            // su rattraper n'empeche pas la synchronisation.
            journal.Error(e, "tables du jeu illisibles");
        }
        fenetre = new Fenetre(this);
        fenetres.AddWindow(fenetre);
        panneau = new PetitPanneau(this);
        fenetres.AddWindow(panneau);

        pi.UiBuilder.Draw += fenetres.Draw;
        pi.UiBuilder.OpenMainUi += Ouvrir;
        pi.UiBuilder.OpenConfigUi += Ouvrir;
        sacs.ItemAdded += PieceArrivee;
        // La lecture avance fenetre ouverte ou non : la synchro automatique
        // ne peut pas dependre d'une fenetre qu'on n'ouvre plus.
        cadre.Update += Tour;
        etat.Login += SurConnexion;
        etat.Logout += SurDeconnexion;
        etat.TerritoryChanged += SurZone;
        if (etat.IsLoggedIn) SurConnexion();

        commandes.AddHandler(Commande, new CommandInfo((_, args) => Commander(args))
        {
            HelpMessage = Mots.AideCommande,
        });

        RechargerCatalogue();
    }

    public void Dispose()
    {
        cycle.UnregisterListener(SurFenetreOuverte);
        cadre.Update -= Tour;
        etat.Login -= SurConnexion;
        etat.Logout -= SurDeconnexion;
        etat.TerritoryChanged -= SurZone;
        sacs.ItemAdded -= PieceArrivee;
        commandes.RemoveHandler(Commande);
        pi.UiBuilder.Draw -= fenetres.Draw;
        pi.UiBuilder.OpenMainUi -= Ouvrir;
        pi.UiBuilder.OpenConfigUi -= Ouvrir;
        fenetres.RemoveAllWindows();
        RetirerLaLigne();
        fenetre.Dispose();
        polices.Dispose();
        Visage.Dispose();
        http.Dispose();
    }

    private void Ouvrir()
    {
        RetenirLeNom();
        fenetre.IsOpen = true;
        // Réduite, elle revient entière : /codex sert aussi à la retrouver.
        fenetre.Deplier();
    }

    /// <summary>Ouvre la fenêtre sur « Autour de moi ».</summary>
    public void OuvrirAutour()
    {
        Ouvrir();
        fenetre.AllerAutour();
    }

    /// <summary>/codex ouvre la fenetre ; /codex bestiaire ecrit la lecture du
    /// bestiaire dans le journal de discussion, et son detail brut dans le
    /// journal Dalamud. C'est le geste qui sert a confirmer, en jeu, la forme
    /// du module que FFXIVClientStructs ne decrit pas encore.</summary>
    private void Commander(string args)
    {
        if (args.Trim().Equals("bestiaire", StringComparison.OrdinalIgnoreCase))
        {
            DiagnostiquerBestiaire();
            return;
        }
        Ouvrir();
    }

    private void DiagnostiquerBestiaire()
    {
        var cat = Catalogue;
        if (cat is null)
        {
            discussion.Print("[Codex Olympia] " + Mots.CatalogueAbsent);
            return;
        }
        journal.Information("bestiaire :\n" + Photo.DiagnosticBestiaire(cat));
        discussion.Print("[Codex Olympia] " + Photo.ResumeBestiaire(cat));
    }

    public void Enregistrer() => pi.SavePluginConfig(Reglages);

    /// <summary>Change la langue de la fenetre et s'en souvient.</summary>
    public void ChoisirLangue(Langue l)
    {
        Reglages.Langue = l;
        Mots.Choisir(l, etat.ClientLanguage);
        // Ce qui se gardait sous ses noms d'avant se refait dans la langue
        // choisie.
        neuvesPour = null;
        ligneDite = default;
        fenetre.OublierGalerie();
        Enregistrer();
    }

    /// <summary>Le nom du personnage sert d'etiquette, rien de plus.</summary>
    private void RetenirLeNom()
    {
        var id = ContentId;
        if (id == 0) return;
        var monde = perso.HomeWorld.ValueNullable?.Name.ExtractText() ?? "?";
        var nom = $"{perso.CharacterName} ({monde})";
        if (Reglages.Noms.TryGetValue(id, out var vieux) && vieux == nom) return;
        Reglages.Noms[id] = nom;
        Enregistrer();
    }

    /// <summary>Range le jeton du personnage connecte. Vide = on l'oublie.</summary>
    public void PoserJeton(string valeur)
    {
        if (ContentId == 0) return;
        var net = valeur.Trim();
        if (net.Length == 0) Reglages.Jetons.Remove(ContentId);
        else Reglages.Jetons[ContentId] = net;
        Enregistrer();
    }

    public void RechargerCatalogue()
    {
        var cache = Path.Combine(pi.GetPluginConfigDirectory(), "catalogue");
        var jeu = Jeu;
        _ = Task.Run(async () =>
        {
            try
            {
                var neuf = await Catalogue.Charger(http, Site.Catalogue, cache,
                    cle => CodexOlympia.Tables.EnGalerie(jeu, cle));
                SurLeFilDuJeu(() =>
                {
                    Catalogue = neuf;
                    // Ce que les tables du jeu n'ont pas su batir, le catalogue
                    // le complete maintenant qu'il est la.
                    Tables = CodexOlympia.Tables.Completer(Jeu.Collections, neuf);
                    journal.Information("catalogue charge ({0})", neuf.Date);
                });
            }
            catch (Exception e)
            {
                journal.Error(e, "catalogue illisible");
            }
        });
    }

    /// <summary>La date du catalogue chez l'application, ou rien si le reseau
    /// manque : dans ce cas on garde ce qu'on a.</summary>
    private async Task<string> DateDistante()
    {
        try
        {
            using var doc = JsonDocument.Parse(await http.GetStringAsync($"{Site.Catalogue}/meta.json"));
            return doc.RootElement.GetProperty("updatedAt").GetString() ?? "";
        }
        catch
        {
            return "";
        }
    }

    /// <summary>Vrai le temps de verifier la date du catalogue avant une lecture.</summary>
    private bool rafraichit;

    /// <summary>Relit le catalogue s'il a change chez l'application, puis
    /// regarde. La date de meta.json d'abord, le catalogue entier seulement si
    /// elle a bouge : une ronde de nuit passee pendant la session laisserait
    /// sinon lire le jeu avec la liste de la veille.</summary>
    public void RegarderAJour()
    {
        if (LectureEnCours || rafraichit) return;
        rafraichit = true;
        var jeu = Jeu;
        _ = Task.Run(async () =>
        {
            try
            {
                var cat = Catalogue;
                var distante = await DateDistante();
                if (cat is null || !cat.Pret || (distante.Length > 0 && distante != cat.Date))
                {
                    var cache = Path.Combine(pi.GetPluginConfigDirectory(), "catalogue");
                    var neuf = await Catalogue.Charger(http, Site.Catalogue, cache,
                        cle => CodexOlympia.Tables.EnGalerie(jeu, cle));
                    SurLeFilDuJeu(() =>
                    {
                        Catalogue = neuf;
                        Tables = CodexOlympia.Tables.Completer(jeu.Collections, neuf);
                        journal.Information("catalogue relu avant lecture ({0})", neuf.Date);
                    });
                }
            }
            catch (Exception e)
            {
                journal.Error(e, "catalogue illisible");
            }
            finally
            {
                SurLeFilDuJeu(() =>
                {
                    rafraichit = false;
                    Regarder();
                });
            }
        });
    }

    /// <summary>Ouvre une lecture complete. Rien ne part : on montre d'abord.</summary>
    public void Regarder()
    {
        var cat = Catalogue;
        if (cat is null || !cat.Pret || LectureEnCours) return;
        Dernier = null;
        Releves = [];
        relevesPour = ContentId;
        Coffre = null;
        evalue = false;
        passeDeChaine = true;
        file.Clear();
        foreach (var cle in Photo.Ordre(cat)) file.Enqueue(cle);
        Faites = 0;
        AFaire = file.Count;
        prochaine = 0;
        relectures = 0;
        empreinte = string.Empty;
        EnVerification = true;
        reverifieA = -1; // a programmer quand la lecture aura fini
    }

    /// <summary>
    /// Oublie la lecture en cours et ce qu'elle a rapporte (PLG-R79). Une photo
    /// ne dit pas de qui elle est : c'est le jeton qui le dit. Gardee au
    /// changement de personnage, celle du precedent partait donc sur la fiche
    /// du suivant, et un envoi ne se reprend pas.
    /// </summary>
    private void OublierLecture()
    {
        file.Clear();
        Faites = 0;
        AFaire = 0;
        Releves = [];
        relevesPour = 0;
        Coffre = null;
        Dernier = null;
        DernierEnvoi = [];
        lues.Clear();
        relancees.Clear();
        luEnArrivant = 0;
        douteuses.Clear();
        EnVerification = false;
        reverifieA = 0;
        evalue = true;
        nouveautes = null;
        OublierGalerie();
    }

    /// <summary>
    /// La fin d'une passe : la chaine conclut, ou programme une relecture.
    ///
    /// Elle s'arrete aussi quand une passe ne change rien (PLG-R56). Une
    /// revérification attend que le jeu finisse de charger ; deux passes qui
    /// disent la meme chose, a deux secondes d'intervalle, disent qu'il ne
    /// charge plus rien, et une troisieme ferait attendre le joueur pour la
    /// meme reponse. Le plafond reste, pour ce qui changerait a chaque fois
    /// sans jamais se stabiliser.
    ///
    /// Elle conclut tout de suite : l'attente separe deux lectures, et il n'y a
    /// rien a attendre quand aucune autre ne suit.
    /// </summary>
    private void FinirLaPasse()
    {
        RecalculerDouteuses();
        if (!EnVerification) return;
        // Une collection relue a la demande pendant l'attente n'est pas une
        // passe de la chaine : la comparer conclurait sans avoir rien relu.
        if (!passeDeChaine && douteuses.Count > 0)
        {
            reverifieA = -1;
            return;
        }
        var maintenant = Empreinte();
        var fige = douteuses.Count > 0 && maintenant == empreinte;
        empreinte = maintenant;

        if (douteuses.Count == 0 || fige || relectures >= MaxRelectures)
        {
            // Plus rien a relire, plus rien qui bouge, ou plus le droit : la
            // chaine conclut.
            if (douteuses.Count > 0)
                journal.Information("revérification : lecture tenue pour bonne après {0} relectures ({1}){2}",
                    relectures, string.Join(", ", douteuses), fige ? ", plus rien ne bougeait" : "");
            EnVerification = false;
            return;
        }
        reverifieA = -1; // a programmer au prochain tour
    }

    /// <summary>Relit sans geste ce qui sent le retard. Sur toutes les
    /// collections : le retard n'est pas une affaire de collection mais de
    /// moment.</summary>
    private void Reverifier()
    {
        relectures++;
        passeDeChaine = true;
        foreach (var cle in douteuses) file.Enqueue(cle);
        Faites = 0;
        AFaire = file.Count;
        prochaine = 0;
        journal.Information("revérification {0}/{1} : {2}", relectures, MaxRelectures, string.Join(", ", douteuses));
    }

    /// <summary>Ce que les collections douteuses disent en ce moment : de quoi
    /// reconnaitre une passe qui n'a rien appris.</summary>
    private string Empreinte() =>
        string.Join(";", Releves
            .Where(r => douteuses.Contains(r.Cle))
            .OrderBy(r => r.Cle, StringComparer.Ordinal)
            .Select(r => $"{r.Cle}:{r.Trouves.Count}:{r.NonLues}:{r.Portee?.Count ?? -1}"));

    /// <summary>Relit UNE collection, pour celles que le jeu ne charge qu'a
    /// l'ouverture de leur fenetre. L'armoire, les pieces et les tenues se
    /// relisent ensemble : les trois sortent du meme coffre.</summary>
    /// <summary>Une fenêtre qui garde une collection vient de s'ouvrir : on la
    /// relit tant que le jeu l'a (PLG-R65).</summary>
    private void SurFenetreOuverte(AddonEvent type, AddonArgs args)
    {
        foreach (var (etape, noms) in Photo.RelireALOuverture)
            if (noms.Contains(args.AddonName))
                Relire(etape);
    }

    public void Relire(string cle)
    {
        var cat = Catalogue;
        if (cat is null || !cat.Pret || LectureEnCours) return;
        Dernier = null;
        evalue = false;
        passeDeChaine = false;
        if (Releves.Count == 0) relevesPour = ContentId;
        var etape = EtapeDe(cle);
        if (etape is "armoires" or "outfitpieces")
        {
            file.Enqueue("armoires");
            file.Enqueue("outfitpieces");
        }
        else
        {
            file.Enqueue(etape);
        }
        Faites = 0;
        AFaire = file.Count;
        prochaine = 0;
    }

    /// <summary>Quand la prochaine etape a le droit de partir, en secondes.</summary>
    private double prochaine;

    /// <summary>Le temps qu'on laisse a chaque collection.
    ///
    ///  La lecture est bien plus rapide que ca : quatorze collections seraient
    ///  lues en un battement de cil, et le tableau apparaitrait tout fait sans
    ///  qu'on ait rien vu se passer. Une cadence lisible vaut mieux qu'une
    ///  vitesse dont personne ne profite. </summary>
    private const double Cadence = 0.11;

    /// <summary>Avance la lecture d'au plus une etape. Appelee a chaque image,
    /// depuis le fil du jeu : c'est le seul endroit d'ou la memoire du jeu se
    /// lit sans risque.</summary>
    public void Avancer(double maintenant)
    {
        if (!LectureEnCours)
        {
            if (!EnVerification) return;
            // Une passe vient de finir : la suivante part dans un instant.
            if (reverifieA < 0) reverifieA = maintenant + DelaiReverification;
            else if (reverifieA > 0 && maintenant >= reverifieA)
            {
                reverifieA = 0;
                Reverifier();
            }
            return;
        }
        if (maintenant < prochaine) return;
        prochaine = maintenant + Cadence;

        var cat = Catalogue;
        if (cat is null || !cat.Pret)
        {
            file.Clear();
            AFaire = 0;
            reverifieA = 0;
            EnVerification = false;
            return;
        }
        var cle = file.Peek();
        // Au début d'une passe qui lit le rapport du front bozjien, sa demande
        // au serveur, s'il le faut : ici, sur le fil du jeu, et jamais pendant
        // le dessin de la fenêtre (PLG-R78). Elle ne lève jamais.
        if (Faites == 0 && file.Contains(Bozja.Cle)) Bozja.Demander(journal);
        try
        {
            var coffre = Coffre;
            // Les portraits se lisent avec ce que les éditeurs ont déjà montré
            // à ce personnage, et l'enrichissent (PLG-R65).
            var memoire = cle == "frames" ? MemoirePortraits() : null;
            var avant = memoire?.ToDictionary(p => p.Key, p => p.Value);
            var produits = Photo.Etape(
                cle,
                cat,
                donnees.GetExcelSheet<AozAction>(),
                donnees.GetExcelSheet<MirageStoreSetItem>(),
                donnees.GetExcelSheet<Item>(),
                donnees.GetExcelSheet<BuddyEquip>(),
                donnees.GetExcelSheet<BannerCondition>(),
                Photo.Feuille<MKDLore>(donnees),
                deblocages,
                memoire,
                ref coffre,
                journal);
            if (memoire is not null && avant is not null &&
                (avant.Count != memoire.Count || avant.Any(p => memoire[p.Key] != p.Value)))
                Enregistrer();
            // Une relecture remplace ce que l'etape avait produit la premiere
            // fois : deux releves de la meme collection seraient un mensonge.
            var anciens = EmisPar(cle);
            Releves.RemoveAll(r => anciens.Contains(r.Cle));
            Releves.AddRange(produits);
            var instant = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            foreach (var p in produits)
                if (p.Empeche is null) lues[p.Cle] = instant;
            // La liste reste la meme et son contenu change : le neuf compte
            // avant cette etape ne vaut plus.
            nouveautes = null;
            Coffre = coffre;
            if (cle == "armoires" && coffre is not null) RetenirDepots(coffre);
            file.Dequeue();
            Faites++;
            if (file.Count == 0)
            {
                OublierGalerie();
                FinirLaPasse();
            }
        }
        catch (Exception e)
        {
            journal.Error(e, "lecture du jeu impossible ({0})", cle);
            Releves = [];
            file.Clear();
            AFaire = 0;
            reverifieA = 0;
            EnVerification = false;
            Dernier = new Retour(false, Mots.LectureEchouee(e.Message), [], []);
        }
    }

    /// <summary>Combien de nouveautés se retiennent par leur nom après un
    /// envoi : assez pour une rangée de l'accueil sur un grand écran.</summary>
    private const int NommeesAuPlus = 8;

    public void Envoyer()
    {
        if (EnvoiEnCours || Releves.Count == 0 || relevesPour != ContentId) return;
        var jeton = Jeton;
        if (jeton.Length == 0) return;

        EnvoiEnCours = true;
        var aEnvoyer = Releves;
        var pour = ContentId;
        // Le premier envoi porte toute la vie du personnage : ce n'est pas du
        // neuf à annoncer.
        var neuf = JamaisEnvoye ? [] : Nouveautes();
        var combien = neuf.Sum(n => n.Ids.Count);
        var parties = Nommer(neuf, NommeesAuPlus);
        _ = Task.Run(async () =>
        {
            Retour retour;
            try
            {
                retour = await Envoi.Deposer(http, jeton, aEnvoyer);
            }
            catch (Exception e)
            {
                journal.Error(e, "envoi impossible");
                retour = new Retour(false, Mots.ServeurInjoignable(e.Message), [], []);
            }
            // Le fil reseau ne touche a rien : il rapporte, et le fil du jeu
            // range. Le journal de discussion, surtout, ne s'ecrit que d'ici.
            SurLeFilDuJeu(() =>
            {
                EnvoiEnCours = false;
                Dernier = retour;
                if (!retour.Ok) return;
                discussion.Print("[Codex Olympia] " + retour.Message);
                if (pour == ContentId)
                {
                    if (parties.Count > 0) (DernierEnvoi, DernierEnvoiTotal) = (parties, combien);
                    DireLEnvoi(parties, combien);
                }
                // Ce qui vient de partir devient la reference du neuf.
                Retenir(pour, Photographie(aEnvoyer));
            });
        });
    }

    /// <summary>Les conteneurs ou un objet « arrive » vraiment chez le joueur :
    /// ses sacs et son arsenal. Les autres (coffre de compagnie, servants,
    /// cabas) levent le meme evenement quand ils se CHARGENT, en faisant
    /// defiler tout leur contenu comme autant d'arrivees : ouvrir le coffre de
    /// la compagnie libre en debut de session conseillait de deposer des pieces
    /// qui n'ont jamais quitte sa page.</summary>
    private static readonly HashSet<GameInventoryType> SacsDuJoueur =
    [
        GameInventoryType.Inventory1,
        GameInventoryType.Inventory2,
        GameInventoryType.Inventory3,
        GameInventoryType.Inventory4,
        GameInventoryType.ArmoryMainHand,
        GameInventoryType.ArmoryOffHand,
        GameInventoryType.ArmoryHead,
        GameInventoryType.ArmoryBody,
        GameInventoryType.ArmoryHands,
        GameInventoryType.ArmoryLegs,
        GameInventoryType.ArmoryFeets,
        GameInventoryType.ArmoryEar,
        GameInventoryType.ArmoryNeck,
        GameInventoryType.ArmoryWrist,
        GameInventoryType.ArmoryRings,
    ];

    /// <summary>Retient ce que la photo vient de voir dans les depots, pour le
    /// personnage connecte. Un depot que le jeu n'avait pas charge ne remplace
    /// jamais ce qu'on en savait : la coiffeuse se lit vide tant qu'elle n'a pas
    /// ete ouverte (la lecture tient deja ce vide pour « pas ouverte »), et une
    /// memoire effacee par une lecture a vide serait exactement le bug qu'on
    /// corrige.</summary>
    private void RetenirDepots(Coffre coffre)
    {
        var id = ContentId;
        if (id == 0) return;
        if (!Reglages.Depots.TryGetValue(id, out var d)) Reglages.Depots[id] = d = new Depots();
        // Rien ne s'ecrit si rien n'a bouge : les reglages pesent plusieurs
        // centaines de kilo-octets, s'ecrivent sur le fil du jeu, et la synchro
        // automatique passe ici toutes les cinq minutes.
        var change = false;
        if (coffre.Coiffeuse.Count > 0 && !coffre.Coiffeuse.SetEquals(d.Coiffeuse))
        {
            d.Coiffeuse = [.. coffre.Coiffeuse];
            change = true;
        }
        if (coffre.ArmoireLue && !coffre.Armoire.SetEquals(d.Armoire))
        {
            d.Armoire = [.. coffre.Armoire];
            change = true;
        }
        if (!change) return;
        depotsRetenus = new Coffre([.. d.Coiffeuse], [.. d.Armoire], true);
        depotsPour = id;
        Enregistrer();
    }

    /// <summary>La mémoire des portraits du personnage connecté (PLG-R65), ou
    /// rien sans personnage. Elle se remplit à chaque lecture en direct, éditeur
    /// ouvert, et se garde dans les réglages.</summary>
    private Dictionary<uint, bool>? MemoirePortraits()
    {
        var id = ContentId;
        if (id == 0) return null;
        if (!Reglages.Portraits.TryGetValue(id, out var m)) Reglages.Portraits[id] = m = new Dictionary<uint, bool>();
        return m;
    }

    /// <summary>La memoire des depots du personnage connecte, ou rien. Relue
    /// des reglages quand le personnage change : pas besoin d'ecouter la
    /// connexion, l'identifiant suffit.</summary>
    private Coffre? DepotsRetenus()
    {
        var id = ContentId;
        if (id == 0) return null;
        if (depotsPour != id)
        {
            depotsRetenus = Reglages.Depots.TryGetValue(id, out var d)
                ? new Coffre([.. d.Coiffeuse], [.. d.Armoire], true)
                : null;
            depotsPour = id;
        }
        return depotsRetenus;
    }

    private static bool Deposee(Coffre? c, uint id) =>
        c is not null && (c.Coiffeuse.Contains(id) || c.Armoire.Contains(id));

    /// <summary>
    /// Un mot quand une piece de tenue arrive dans les sacs.
    ///
    /// Elle n'est pas cochee pour autant : un objet qui traine peut se vendre ou
    /// se jeter. Le message dit ou la mettre pour qu'elle compte, et rien de
    /// plus. Il se tait pour ce que la derniere photo, de cette session ou d'une
    /// precedente, a deja vu range.
    /// </summary>
    private void PieceArrivee(GameInventoryEvent quoi, InventoryEventArgs e)
    {
        if (!Reglages.AvisEnJeu) return;
        if (!SacsDuJoueur.Contains(e.Item.ContainerType)) return;
        var cat = Catalogue;
        if (cat is null || !cat.Pret) return;
        var id = e.Item.ItemId >= 1_000_000 ? e.Item.ItemId - 1_000_000 : e.Item.ItemId;
        if (id == 0) return;
        // Deja depose : il n'y a rien a aller ranger. La photo de cette session
        // fait foi si elle existe, et la memoire des sessions passees repond
        // pour ce qu'elle n'a pas pu voir.
        if (Deposee(Coffre, id) || Deposee(DepotsRetenus(), id)) return;

        foreach (var t in cat.Tenues)
        {
            foreach (var p in t.Pieces)
            {
                if (p.Objet != id) continue;
                discussion.Print("[Codex Olympia] " + Mots.AvisPiece(p.Nom, t.Nom));
                return;
            }
        }
    }
}
