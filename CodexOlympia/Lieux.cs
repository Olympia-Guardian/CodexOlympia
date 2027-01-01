using System.Collections.Concurrent;
using System.Numerics;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina.Data.Files;
using Lumina.Data.Parsing.Layer;
using Lumina.Excel.Sheets;

namespace CodexOlympia;

/// <summary>
/// Chez quel marchand s'obtient un objet, et où il se tient (PLG-R50).
///
/// Tout est dans le client. Un objet vendu contre des gils ou échangé mène à la
/// boutique, la boutique au marchand, et le marchand à sa position : la table
/// des positions en connaît moins de la moitié, les fichiers de zone presque
/// tous. Les autres endroits du monde sont dans <see cref="Alentours"/>.
///
/// L'index se bâtit une fois, à la première ouverture de la galerie et en
/// arrière-plan, parce qu'il lit un fichier par zone : deux secondes, que le
/// joueur ne doit pas sentir.
/// </summary>
public sealed class Lieux
{
    /// <summary>L'icône du drapeau que le jeu pose sur la carte.</summary>
    private const uint Drapeau = 60561;

    /// <summary>Le type d'une ligne de position qui désigne un personnage.</summary>
    private const byte PositionDePersonnage = 8;

    private readonly IDataManager donnees;
    private readonly IPluginLog journal;

    /// <summary>De l'objet vers les marchands qui le vendent ou l'échangent.</summary>
    private readonly ConcurrentDictionary<uint, List<uint>> marchands = new();

    /// <summary>De l'objet vers ceux qui le vendent contre des gils, et les
    /// quêtes que chacun demande d'avoir faites.</summary>
    private readonly ConcurrentDictionary<uint, Dictionary<uint, uint[]>> contreGils = new();

    /// <summary>Du marchand vers sa position dans le monde.</summary>
    private readonly ConcurrentDictionary<uint, (uint Territoire, uint Carte, Vector3 Ou)> positions = new();

    /// <summary>Les fêtes d'un personnage qui n'est là que pour elles. Le reste
    /// de l'année, sa place est vide.</summary>
    private readonly ConcurrentDictionary<uint, HashSet<ushort>> fetes = new();

    /// <summary>Vrai quand une de ces fêtes a lieu en ce moment.</summary>
    internal Func<HashSet<ushort>, bool> EnFete { get; set; } = FeteOuverte;

    private volatile bool pret;

    public Lieux(IDataManager donnees, IPluginLog journal)
    {
        this.donnees = donnees;
        this.journal = journal;
    }

    /// <summary>Vrai quand l'index des marchands est bâti.</summary>
    public bool Pret => pret;

    private bool lance;

    /// <summary>Bâtit l'index des marchands s'il ne l'est pas encore. Seule la
    /// galerie s'en sert : elle le demande en s'ouvrant, et le jeu ne lit plus
    /// toutes les zones à chaque lancement pour qui n'y va pas.</summary>
    public void Assurer()
    {
        if (lance) return;
        lance = true;
        Batir();
    }

    /// <summary>L'index se bâtit hors du fil du jeu.</summary>
    private void Batir() => _ = Task.Run(() =>
    {
        try
        {
            var debut = DateTime.UtcNow;
            Boutiques();
            Personnages();
            pret = true;
            journal.Information(
                "lieux : {0} objets chez un marchand, {1} marchands placés, en {2} ms",
                marchands.Count, positions.Count, (int)(DateTime.UtcNow - debut).TotalMilliseconds);
        }
        catch (Exception e)
        {
            journal.Warning("lieux : index des marchands incomplet : {0}", e.Message);
            pret = true;
        }
    });

    /// <summary>Un marchand, et le plan où il se tient. <c>DeFete</c> : il n'est
    /// là que le temps d'une fête.</summary>
    public sealed record Marchand(Endroit Endroit, uint Carte, bool DeFete);

    /// <summary>Les marchands placés qui vendent ou échangent un objet, dans
    /// l'ordre du jeu.</summary>
    public IReadOnlyList<Marchand> Chez(uint objet)
    {
        if (objet == 0 || !pret || !marchands.TryGetValue(objet, out var vendeurs)) return [];
        var noms = donnees.GetExcelSheet<ENpcResident>();
        var sortie = new List<Marchand>();
        foreach (var vendeur in vendeurs.Distinct())
            if (Situer(vendeur, noms) is { } m) sortie.Add(m);
        return sortie;
    }

    /// <summary>Un marchand par son numéro, ou rien quand il n'est pas là.</summary>
    public Marchand? Situer(uint vendeur) => pret ? Situer(vendeur, donnees.GetExcelSheet<ENpcResident>()) : null;

    private Marchand? Situer(uint vendeur, Lumina.Excel.ExcelSheet<ENpcResident> noms)
    {
        if (!positions.TryGetValue(vendeur, out var p)) return null;
        var deFete = fetes.TryGetValue(vendeur, out var siennes);
        if (deFete && !EnFete(siennes!)) return null;
        var carte = p.Carte != 0 ? p.Carte
            : donnees.GetExcelSheet<TerritoryType>().GetRowOrDefault(p.Territoire)?.Map.RowId ?? 0;
        if (carte == 0) return null;
        return new Marchand(new Endroit(
            $"marchand{vendeur}", Genre.Marchand, p.Territoire, p.Ou.X, p.Ou.Z,
            Majuscule(noms.GetRowOrDefault(vendeur)?.Singular.ExtractText() ?? string.Empty),
            [], [], Ui.Images.Marchand, Y: p.Ou.Y), carte, deFete);
    }

    /// <summary>Qui vend un objet contre des gils, toute l'année et dans une zone
    /// où l'on va à pied, avec les quêtes que chacun demande (PLG-R98).</summary>
    public IReadOnlyDictionary<uint, uint[]> ContreGils(uint objet) =>
        pret && contreGils.TryGetValue(objet, out var vendeurs) ? vendeurs : SansVendeur;

    private static readonly Dictionary<uint, uint[]> SansVendeur = [];

    /// <summary>La zone d'un marchand, zéro quand il n'a pas de place.</summary>
    public uint ZoneDe(uint vendeur) => positions.TryGetValue(vendeur, out var p) ? p.Territoire : 0;

    /// <summary>Pose le drapeau, sans ouvrir la carte : il se voit aussi sur la
    /// petite carte du jeu. Le jeu n'en tient qu'un, et le précédent s'en va
    /// (PLG-R86).</summary>
    public static unsafe void PoserDrapeau(uint territoire, uint carte, float x, float z)
    {
        var agent = FFXIVClientStructs.FFXIV.Client.UI.Agent.AgentMap.Instance();
        if (agent is null) return;
        agent->SetFlagMapMarker(territoire, carte, new System.Numerics.Vector3(x, 0f, z), Drapeau);
    }

    /// <summary>Ouvre la carte du jeu sur une zone.</summary>
    public static unsafe void Ouvrir(uint territoire, uint carte)
    {
        var agent = FFXIVClientStructs.FFXIV.Client.UI.Agent.AgentMap.Instance();
        if (agent is null) return;
        agent->OpenMapByMapId(carte, territoire, true);
    }

    // ---------------------------------------------------- les marchands

    /// <summary>De l'objet vers les boutiques, puis des boutiques vers les
    /// marchands. Une boutique et le marchand qui la tient portent le même
    /// numéro dans la table des personnages : c'est ce numéro qu'on suit.</summary>
    private void Boutiques()
    {
        var parBoutique = new Dictionary<uint, List<uint>>();

        var gils = new Dictionary<uint, List<(uint Objet, uint[] Quetes)>>();
        var etals = donnees.GetExcelSheet<GilShop>();
        foreach (var boutique in donnees.GetSubrowExcelSheet<GilShopItem>())
        {
            var etal = etals.GetRowOrDefault(boutique.RowId);
            foreach (var article in boutique)
            {
                Ajouter(parBoutique, boutique.RowId, article.Item.RowId);
                // Un article réservé à un succès, ou à une fête, n'est pas à
                // vendre pour tout le monde.
                if (article.Item.RowId == 0 || article.AchievementRequired.RowId != 0 || etal is { FestivalId: not 0 }) continue;
                var quetes = article.QuestRequired.Select(q => q.RowId).Append(etal?.Quest.RowId ?? 0)
                    .Where(q => q != 0).Distinct().ToArray();
                if (!gils.TryGetValue(boutique.RowId, out var liste)) gils[boutique.RowId] = liste = [];
                liste.Add((article.Item.RowId, quetes));
            }
        }

        foreach (var boutique in donnees.GetExcelSheet<SpecialShop>())
            foreach (var article in boutique.Item)
                foreach (var recu in article.ReceiveItems)
                    Ajouter(parBoutique, boutique.RowId, recu.Item.RowId);

        foreach (var personnage in donnees.GetExcelSheet<ENpcBase>())
        {
            foreach (var donnee in personnage.ENpcData)
            {
                if (gils.TryGetValue(donnee.RowId, out var etal))
                    foreach (var (objet, quetes) in etal)
                    {
                        var vendeurs = contreGils.GetOrAdd(objet, _ => []);
                        // Chez le même, l'étal le moins exigeant.
                        if (!vendeurs.TryGetValue(personnage.RowId, out var deja) || quetes.Length < deja.Length)
                            vendeurs[personnage.RowId] = quetes;
                    }
                if (!parBoutique.TryGetValue(donnee.RowId, out var objets)) continue;
                foreach (var objet in objets)
                    marchands.GetOrAdd(objet, _ => []).Add(personnage.RowId);
            }
        }
    }

    private static void Ajouter(Dictionary<uint, List<uint>> ou, uint boutique, uint objet)
    {
        if (objet == 0) return;
        if (!ou.TryGetValue(boutique, out var liste)) ou[boutique] = liste = [];
        liste.Add(objet);
    }

    /// <summary>Les fêtes ouvertes, telles que le jeu les tient. Sans réponse,
    /// aucune : mieux vaut taire un marchand que mener à une place vide.</summary>
    private static unsafe bool FeteOuverte(HashSet<ushort> lesquelles)
    {
        try
        {
            var jeu = GameMain.Instance();
            if (jeu is null) return false;
            foreach (var f in jeu->ActiveFestivals)
                if (f.Id != 0 && lesquelles.Contains(f.Id)) return true;
        }
        catch (InvalidOperationException)
        {
            // L'adresse a bougé avec un patch du jeu.
        }
        return false;
    }

    /// <summary>La position des marchands : d'abord la table des positions, puis
    /// les fichiers de zone pour ceux qu'elle ne connaît pas. Eux seuls disent
    /// qui n'est là que pour une fête, et qui n'est plus nulle part : la table
    /// garde la place des marchands des vieilles fêtes.</summary>
    private void Personnages()
    {
        var vendeurs = marchands.Values.SelectMany(v => v).ToHashSet();
        foreach (var ligne in donnees.GetExcelSheet<Level>())
        {
            if (ligne.Type != PositionDePersonnage || ligne.Territory.RowId == 0 || !vendeurs.Contains(ligne.Object.RowId)) continue;
            positions.TryAdd(ligne.Object.RowId, (ligne.Territory.RowId, ligne.Map.RowId, new Vector3(ligne.X, ligne.Y, ligne.Z)));
        }

        var toujours = new HashSet<uint>();
        var enFete = new List<(uint Id, (uint, uint, Vector3) Ou)>();
        var dossiers = new Dictionary<uint, string>();
        foreach (var territoire in donnees.GetExcelSheet<TerritoryType>())
        {
            var bg = territoire.Bg.ExtractText();
            if (bg.Length == 0 || territoire.Map.RowId == 0) continue;
            var dossier = dossiers[territoire.RowId] = "bg/" + bg[..(bg.LastIndexOf('/') + 1)];
            foreach (var (fete, id, t) in DansLaZone(dossier + "planevent.lgb", vendeurs))
            {
                var ou = (territoire.RowId, territoire.Map.RowId, t);
                if (fete == 0)
                {
                    toujours.Add(id);
                    positions.TryAdd(id, ou);
                    continue;
                }
                fetes.GetOrAdd(id, _ => []).Add(fete);
                enFete.Add((id, ou));
            }
        }

        // Quelques marchands de ville ne sont que dans deux autres fichiers. Ils
        // sont longs à lire : on ne les ouvre que là où il reste un doute.
        var douteux = positions.Where(p => !toujours.Contains(p.Key) && !fetes.ContainsKey(p.Key)).ToList();
        foreach (var zone in douteux.Select(p => p.Value.Territoire).Distinct())
            if (dossiers.TryGetValue(zone, out var dossier))
                foreach (var autre in new[] { "planner.lgb", "planmap.lgb" })
                    toujours.UnionWith(DansLaZone(dossier + autre, vendeurs).Where(x => x.Fete == 0).Select(x => x.Id));
        foreach (var (id, _) in douteux)
            if (!toujours.Contains(id)) positions.TryRemove(id, out _);

        foreach (var id in toujours) fetes.TryRemove(id, out _);
        foreach (var (id, ou) in enFete) positions.TryAdd(id, ou);

        // Pour les courses, seuls restent ceux qu'on trouve toute l'année.
        foreach (var chez in contreGils.Values)
            foreach (var id in chez.Keys.Where(id => fetes.ContainsKey(id) || !AccessibleAPied(ZoneDe(id))).ToList())
                chez.Remove(id);
    }

    /// <summary>Une ville, une zone ouverte ou le Gold Saucer : on y va quand on
    /// veut. Ailleurs, un quartier, une opération, une île à part.</summary>
    public bool AccessibleAPied(uint territoire)
    {
        const uint Ville = 0, MondeOuvert = 1, GoldSaucer = 23;
        return territoire != 0 && donnees.GetExcelSheet<TerritoryType>().GetRowOrDefault(territoire)?.TerritoryIntendedUse.RowId
            is Ville or MondeOuvert or GoldSaucer;
    }

    /// <summary>Les marchands d'un fichier de zone : la fête de leur couche,
    /// zéro pour toute l'année, leur numéro et leur place.</summary>
    private List<(ushort Fete, uint Id, Vector3 Ou)> DansLaZone(string chemin, HashSet<uint> vendeurs)
    {
        var sortie = new List<(ushort, uint, Vector3)>();
        LgbFile? fichier;
        try
        {
            fichier = donnees.GetFile<LgbFile>(chemin);
        }
        catch
        {
            return sortie;
        }
        foreach (var couche in fichier?.Layers ?? [])
            foreach (var o in couche.InstanceObjects)
            {
                if (o.AssetType != LayerEntryType.EventNPC) continue;
                var id = ((LayerCommon.ENPCInstanceObject)o.Object).ParentData.ParentData.BaseId;
                if (!vendeurs.Contains(id)) continue;
                var t = o.Transform.Translation;
                sortie.Add((couche.FestivalID, id, new Vector3(t.X, t.Y, t.Z)));
            }
        return sortie;
    }

    private static string Majuscule(string t) =>
        t.Length == 0 ? t : char.ToUpper(t[0]) + t[1..];
}
