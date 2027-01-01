using Dalamud.Bindings.ImGui;
using Dalamud.Game.Gui.Dtr;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Interface.ImGuiNotification;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace CodexOlympia;

/// <summary>
/// Ce que le plugin montre fenêtre fermée : la ligne de la barre d'infos
/// (PLG-R87), le petit panneau (PLG-R88) et l'avis d'un envoi (PLG-R89) ; celui
/// d'une pièce de tenue (PLG-R93) est dans Plugin.Pieces.cs. Et ce
/// qu'il fait à la place du joueur : ouvrir une fenêtre du jeu, relire ce que le
/// jeu vient de charger (PLG-R90).
/// </summary>
public sealed partial class Plugin
{
    private const string NomDeLigne = "Codex Olympia";

    private IDtrBarEntry? ligne;
    private (string Texte, ushort Couleur) ligneDite;
    private double prochaineLigne;

    /// <summary>Quand chaque collection a été lue pour la dernière fois, en
    /// millisecondes. Rien ne s'en garde : une session neuve relit.</summary>
    private readonly Dictionary<string, long> lues = new();

    /// <summary>Le moment de la dernière lecture d'une collection, ou
    /// zéro.</summary>
    public long LueA(string cle) => lues.GetValueOrDefault(cle);

    /// <summary>Ce que le dernier envoi de la session a porté de neuf, pour le
    /// personnage connecté.</summary>
    public IReadOnlyList<Chose> DernierEnvoi { get; private set; } = [];

    /// <summary>Combien il en portait en tout : seules les premières se
    /// retiennent par leur nom.</summary>
    public int DernierEnvoiTotal { get; private set; }

    // ------------------------------------------------- la barre d'infos

    /// <summary>Met à jour la ligne de la barre d'infos, une fois par
    /// seconde.</summary>
    private void TenirLaLigne(double maintenant)
    {
        if (maintenant < prochaineLigne) return;
        prochaineLigne = maintenant + 1;
        var t = EnTournee is { Finie: false } enRoute ? enRoute : null;
        var montrer = Reglages.LigneInfos && ContentId != 0 && (Jeton.Length > 0 || t is not null);
        if (!montrer)
        {
            if (ligne is { Shown: true }) ligne.Shown = false;
            return;
        }
        if (ligne is null)
        {
            try
            {
                ligne = barre.Get(NomDeLigne);
            }
            catch (Exception e)
            {
                // Le titre est déjà pris : l'ancienne version finit de partir.
                journal.Debug("barre d'infos indisponible : {0}", e.Message);
                return;
            }
            ligne.OnClick = _ => Ouvrir();
        }
        const ushort Vert = 45, Ambre = 540, Gris = 0;
        var neuf = Releves.Count == 0 || LectureEnCours ? 0 : Nouveautes().Sum(n => n.Ids.Count);
        var dit = t is not null ? (Mots.BarreTournee(t.Rang + 1, t.Arrets.Count), Ambre)
            : LectureEnCours ? (Mots.BarreLecture, Gris)
            : neuf > 0 ? (Mots.BarreNeuf(neuf), Ambre)
            : Releves.Count > 0 ? (Mots.BarreAJour, Vert)
            : ("Codex", Gris);
        if (dit != ligneDite)
        {
            ligneDite = dit;
            ligne.Text = dit.Item2 == Gris
                ? new SeStringBuilder().AddText(dit.Item1).Build()
                : new SeStringBuilder().AddUiForeground(dit.Item1, dit.Item2).Build();
            ligne.Tooltip = new SeStringBuilder().AddText(Mots.BarreAide).Build();
        }
        if (!ligne.Shown) ligne.Shown = true;
    }

    private void RetirerLaLigne()
    {
        ligne?.Remove();
        ligne = null;
    }

    // ------------------------------------------------------ l'avis d'un envoi

    /// <summary>Nomme ce qui part, avant que l'envoi n'en fasse la
    /// référence.</summary>
    private List<Chose> Nommer(IReadOnlyList<(string Cle, List<uint> Ids)> neuf, int combien)
    {
        var sortie = new List<Chose>();
        foreach (var (cle, ids) in neuf)
            foreach (var id in ids)
            {
                if (sortie.Count >= combien) return sortie;
                sortie.Add(Decrire(cle, id));
            }
        return sortie;
    }

    /// <summary>Les premières nouveautés, avec leur nom et leur image.</summary>
    public IReadOnlyList<Chose> Neuves(int combien)
    {
        var neuf = Nouveautes();
        if (ReferenceEquals(neuvesPour, neuf) && neuvesTables == Tables.Count) return neuves;
        neuvesPour = neuf;
        neuvesTables = Tables.Count;
        return neuves = Nommer(neuf, combien);
    }

    private List<Chose> neuves = [];
    private object? neuvesPour;
    private int neuvesTables;

    /// <summary>Le nom et l'image d'une entrée du catalogue. L'image vient de la
    /// table du jeu, retrouvée par le numéro du catalogue ; à défaut, celle de sa
    /// collection.</summary>
    private Chose Decrire(string cle, uint id)
    {
        var cat = Catalogue;
        var nom = cat?.Nom(cle, id) ?? $"#{id}";
        if (cle == "exploration")
            return new Chose(cle, id, nom, id >= Photo.IdCourants ? Ui.Images.Vent : Ui.Images.Vue);
        var icone = Tables.TryGetValue(cle, out var entrees)
            ? entrees.FirstOrDefault(e => NumeroCatalogue(cle, e.Id) == id)?.Icone ?? 0
            : 0;
        return new Chose(cle, id, nom, icone != 0 ? icone : cat?.Declaration(cle)?.Icone ?? 0);
    }

    /// <summary>Un mot à l'écran quand l'envoi est parti tout seul : la fenêtre
    /// est fermée, et rien d'autre ne le dirait.</summary>
    private void DireLEnvoi(IReadOnlyList<Chose> parties, int combien)
    {
        if (fenetre.IsOpen || combien == 0 || parties.Count == 0) return;
        var premiere = parties[0];
        var titre = combien == 1 ? Mots.Obtenu(premiere.Nom) : Mots.NObtenus(combien);
        var texte = combien == 1
            ? Mots.CocheDansCodex
            : string.Join(", ", parties.Take(3).Select(p => p.Nom))
              + (combien > 3 ? " " + Mots.EtAutres(combien - 3) : string.Empty) + "\n" + Mots.CocheDansCodex;
        // Seule, elle mène à sa fiche ; à plusieurs, à l'accueil, qui les liste.
        System.Action voir = combien == 1 ? () => OuvrirEntree(premiere.Cle, premiere.Id) : OuvrirAccueil;
        Prevenir(titre, texte, premiere.Icone, NotificationType.Success, 8, Mots.Voir, voir);
    }

    // ------------------------------------------------------------ y aller

    /// <summary>Le trajet vers un endroit, confié à un autre plugin.</summary>
    public Trajet Trajet { get; }

    /// <summary>Vrai quand partir a un sens : un personnage en jeu, ni en combat
    /// ni en mission.</summary>
    public bool PeutPartir => ContentId != 0 && !Occupe;

    /// <summary>Un trajet qui finit bien se voit tout seul ; celui qui s'arrête
    /// avant se dit, avec la carte à portée de clic.</summary>
    private void DireLeTrajet(Trajet.Demande d, Arrivee fin)
    {
        if (fin == Arrivee.Arrive) return;
        var rate = fin == Arrivee.Impossible;
        Prevenir(
            rate ? Mots.TrajetImpossible(d.Nom) : Mots.TrajetAuPlusPres(d.Nom),
            rate ? Mots.TrajetImpossibleDetail : Mots.TrajetAuPlusPresDetail,
            d.Endroit.Marque, rate ? NotificationType.Warning : NotificationType.Info, 8,
            Mots.OuvrirLaCarte, () => Lieux.Ouvrir(d.Endroit.Territoire, d.Carte));
    }

    /// <summary>Ouvre la fenêtre sur la fiche d'une entrée du catalogue.</summary>
    private void OuvrirEntree(string cle, uint numero)
    {
        Ouvrir();
        fenetre.Montrer(cle, numero);
    }

    private void OuvrirAccueil()
    {
        Ouvrir();
        fenetre.AllerAccueil();
    }

    /// <summary>Une notification à l'écran, avec une image du jeu. Un clic,
    /// dessus ou sur son premier bouton, ouvre ce dont elle parle et la referme ;
    /// un équipement s'essaie d'un second bouton.</summary>
    private void Prevenir(string titre, string texte, uint icone, NotificationType genre, int secondes,
        string motVoir, System.Action voir, System.Action? essayer = null)
    {
        var dite = avis.AddNotification(new Notification
        {
            Title = titre,
            Content = texte,
            Type = genre,
            IconTexture = Textures.TryGetFromGameIcon(
                new Dalamud.Interface.Textures.GameIconLookup(icone), out var image) ? image : null,
            Minimized = false,
            InitialDuration = TimeSpan.FromSeconds(secondes),
        });
        // Un clic sur un bouton est à lui seul : il ne vaut pas un clic sur la
        // notification.
        var surUnBouton = false;
        dite.Click += _ =>
        {
            if (!surUnBouton) Voir();
        };
        dite.DrawActions += _ =>
        {
            if (ImGui.Button(motVoir)) Voir();
            surUnBouton = ImGui.IsItemHovered();
            if (essayer is null) return;
            ImGui.SameLine();
            if (ImGui.Button(Mots.Essayer)) essayer();
            surUnBouton |= ImGui.IsItemHovered();
        };
        return;

        void Voir()
        {
            voir();
            dite.DismissNow();
        }
    }

    // ------------------------------------------------- les fenêtres du jeu

    /// <summary>Le numéro, dans le menu du jeu, de la fenêtre qui charge une
    /// collection ; zéro quand elle ne s'ouvre pas de là.</summary>
    private static uint CommandeDe(string cle)
    {
        const uint Succes = 6, Portraits = 92, Bestiaire = 100, Artisanat = 9;
        switch (cle)
        {
            case "achievements":
                return Succes;
            case "frames":
                return Portraits;
            case "beastmaster":
                return Bestiaire;
            default:
                return CodexOlympia.Tables.CarnetDArtisanat(cle) ? Artisanat : 0;
        }
    }

    /// <summary>Vrai quand le jeu sait ouvrir la fenêtre de cette collection
    /// d'ici.</summary>
    public static unsafe bool SOuvre(string cle)
    {
        var commande = CommandeDe(cle);
        if (commande == 0) return false;
        try
        {
            var ui = UIModule.Instance();
            return ui is not null && ui->IsMainCommandUnlocked(commande);
        }
        catch (InvalidOperationException)
        {
            // Un patch a déplacé la fonction : il reste l'indication écrite.
            return false;
        }
    }

    /// <summary>Ouvre la fenêtre du jeu qui charge cette collection, comme le
    /// ferait son menu.</summary>
    public void OuvrirEnJeu(string cle) => SurLeFilDuJeu(() => Executer(CommandeDe(cle)));

    private static unsafe void Executer(uint commande)
    {
        var ui = UIModule.Instance();
        if (commande == 0 || ui is null || !ui->IsMainCommandUnlocked(commande)) return;
        ui->ExecuteMainCommand(commande);
    }

    private readonly Dictionary<string, double> relancees = new();
    private double prochainGuet;

    /// <summary>
    /// Relit tout seul ce que le jeu vient de charger (PLG-R90) : le joueur ouvre
    /// ses succès ou sa coiffeuse, et la collection se remplit sans qu'il
    /// revienne cliquer. Une relecture qui ne donne rien attend avant la
    /// suivante.
    /// </summary>
    private void GuetterCeQuiArrive(double maintenant)
    {
        const double Pas = 1, Attente = 15;
        if (LectureEnCours || Releves.Count == 0 || maintenant < prochainGuet || Occupe) return;
        prochainGuet = maintenant + Pas;
        foreach (var r in Releves)
        {
            if (r.Empeche is null || r.Illisible) continue;
            var etape = EtapeDe(r.Cle);
            if (!Photo.Arrivee(etape)) continue;
            if (relancees.TryGetValue(etape, out var quand) && maintenant - quand < Attente) continue;
            relancees[etape] = maintenant;
            Relire(r.Cle);
            return;
        }
    }

    // --------------------------------------------------- la première lecture

    private ulong luEnArrivant;

    /// <summary>Lit le jeu quand la fenêtre s'ouvre et que rien n'a encore été
    /// lu pour ce personnage (PLG-R91). Lire ne part nulle part : l'envoi reste
    /// un geste, ou l'accord donné dans les réglages.</summary>
    public void LireEnArrivant()
    {
        var id = ContentId;
        if (id == 0 || luEnArrivant == id || Releves.Count > 0 || LectureEnCours) return;
        if (Catalogue?.Pret != true || Occupe) return;
        luEnArrivant = id;
        RegarderAJour();
    }

    /// <summary>Le personnage connecté, tel que le jeu le nomme.</summary>
    public (string Nom, string Monde) Personnage => ContentId == 0
        ? (string.Empty, string.Empty)
        : (perso.CharacterName, perso.HomeWorld.ValueNullable?.Name.ExtractText() ?? string.Empty);

    /// <summary>Le nom que l'application donne au personnage du jeton, quand ce
    /// n'est pas celui qui est connecté : rien ne le prouve faux, mais le joueur
    /// doit le savoir avant d'envoyer.</summary>
    public string? JetonDUnAutre =>
        Visage.Pour == ContentId && Visage.Qui is { Nom.Length: > 0 } q
        && !q.Nom.Equals(perso.CharacterName, StringComparison.OrdinalIgnoreCase)
            ? q.Nom
            : null;

    /// <summary>La zone où se trouve le joueur, ou rien.</summary>
    public Zone? Ici => ContentId == 0 ? null : Alentours.ZoneDe(etat.TerritoryType, etat.MapId);

    /// <summary>Vrai quand le petit panneau a sa place à l'écran : personnage en
    /// jeu, et rien qui réclame son attention.</summary>
    public bool PanneauVisible =>
        (Reglages.PetitPanneau || EnTournee is { Finie: false, PanneauFerme: false }) && ContentId != 0 && !fenetre.IsOpen && !Occupe;
}
