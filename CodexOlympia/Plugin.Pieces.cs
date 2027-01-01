using Dalamud.Game.Inventory;
using Dalamud.Game.Inventory.InventoryEventArgTypes;
using Dalamud.Interface.ImGuiNotification;
using Lumina.Excel.Sheets;

namespace CodexOlympia;

/// <summary>
/// Une notification quand une pièce de tenue arrive dans les sacs (PLG-R93).
///
/// Elle n'est pas cochée pour autant : un objet qui traîne peut se vendre ou se
/// jeter. La notification dit où la mettre pour qu'elle compte, et se tait pour
/// ce qui est déjà rangé.
/// </summary>
public sealed partial class Plugin
{
    /// <summary>Les conteneurs où un objet « arrive » vraiment chez le joueur :
    /// ses sacs et son arsenal. Les autres (coffre de compagnie, servants,
    /// cabas) lèvent le même événement quand ils se CHARGENT, en faisant
    /// défiler tout leur contenu comme autant d'arrivées : ouvrir le coffre de
    /// la compagnie libre en début de session conseillait de déposer des pièces
    /// qui n'ont jamais quitté sa page.</summary>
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

    /// <summary>À la connexion, les sacs se chargent de la même façon : ce
    /// qu'ils contenaient déjà n'arrive pas.</summary>
    private const double DelaiSacs = 10;

    /// <summary>Un coffre ou un échange donne plusieurs pièces d'un coup : elles
    /// se disent ensemble.</summary>
    private const double Regroupement = 1;

    private readonly List<uint> arrivees = [];
    private double arriveesDes;
    private double direLesPieces;

    private static uint SansQualite(uint id) => id >= 1_000_000 ? id - 1_000_000 : id;

    private static bool Deposee(Coffre? c, uint id) =>
        c is not null && (c.Coiffeuse.Contains(id) || c.Armoire.Contains(id));

    /// <summary>Déjà déposée, d'après la photo de cette session si elle existe,
    /// et d'après la mémoire des sessions passées pour ce qu'elle n'a pas pu
    /// voir.</summary>
    private bool DejaRangee(uint id) => Deposee(Coffre, id) || Deposee(DepotsRetenus(), id);

    private void PieceArrivee(GameInventoryEvent quoi, InventoryEventArgs e)
    {
        if (!Reglages.AvisEnJeu || !SacsDuJoueur.Contains(e.Item.ContainerType)) return;
        Arriver(SansQualite(e.Item.ItemId), chrono.Elapsed.TotalSeconds);
    }

    private void Arriver(uint id, double maintenant)
    {
        if (id == 0 || ContentId == 0 || maintenant < arriveesDes || arrivees.Contains(id)) return;
        if (Catalogue is not { Pret: true } cat || TenueDe(cat, id) is null || DejaRangee(id)) return;
        if (arrivees.Count == 0) direLesPieces = maintenant + Regroupement;
        arrivees.Add(id);
    }

    private static Tenue? TenueDe(Catalogue cat, uint id)
    {
        foreach (var t in cat.Tenues)
            foreach (var p in t.Pieces)
                if (p.Objet == id)
                    return t;
        return null;
    }

    /// <summary>Dit ce qui vient d'arriver, une fois le groupe complet.</summary>
    private void DireLesPieces(double maintenant)
    {
        if (arrivees.Count == 0 || maintenant < direLesPieces) return;
        List<uint> ids = [.. arrivees];
        arrivees.Clear();
        if (ContentId == 0 || Catalogue is not { Pret: true } cat) return;

        var portees = Portees();
        var tenues = ids.Select(id => TenueDe(cat, id)).OfType<Tenue>().Distinct().ToList();
        if (tenues.Count == 0) return;
        var lignes = tenues.Select(t => Avance(t, portees)).ToList();

        const int Montrees = 3;
        var texte = string.Join("\n", lignes.Take(Montrees))
                    + (lignes.Count > Montrees ? "\n" + Mots.EtAutres(lignes.Count - Montrees) : string.Empty)
                    + "\n" + Mots.ADeposer(ids.Count);
        var titre = ids.Count == 1
            ? cat.Tenues.SelectMany(t => t.Pieces).First(p => p.Objet == ids[0]).Nom
            : Mots.NPiecesDeTenue(ids.Count);
        var icone = donnees.GetExcelSheet<Item>().GetRowOrDefault(ids[0])?.Icon ?? 0;
        // La fiche de la tenue montre toutes ses pièces ; la cabine du jeu
        // empile ce qu'on lui donne.
        Prevenir(titre, texte, icone, NotificationType.Info, 10, Mots.VoirLaTenue(tenues.Count),
            () => OuvrirEntree("outfits", tenues[0].Id),
            () => ids.ForEach(Essayer));
    }

    /// <summary>Une tenue et ce que le joueur en a réuni, rangé ou sur lui. Tant
    /// que sa coiffeuse n'a jamais été lue, le compte serait faux : il ne se dit
    /// pas.</summary>
    private string Avance(Tenue t, HashSet<uint> portees)
    {
        var lue = Coffre is { Coiffeuse.Count: > 0 } || DepotsRetenus() is { Coiffeuse.Count: > 0 };
        if (!lue) return t.Nom;
        return Mots.TenueAvance(t.Nom, t.Pieces.Count(p => portees.Contains(p.Objet) || DejaRangee(p.Objet)), t.Pieces.Count);
    }

    /// <summary>Ce que le joueur a sur lui : sacs, arsenal et équipement.</summary>
    private HashSet<uint> Portees()
    {
        var sortie = new HashSet<uint>();
        foreach (var ou in SacsDuJoueur.Append(GameInventoryType.EquippedItems))
            foreach (var objet in sacs.GetInventoryItems(ou))
                if (objet.ItemId != 0)
                    sortie.Add(SansQualite(objet.ItemId));
        return sortie;
    }
}
