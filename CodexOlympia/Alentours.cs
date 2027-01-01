using Dalamud.Plugin.Services;
using Lumina.Data.Files;
using Lumina.Data.Parsing.Layer;
using Lumina.Excel.Sheets;

namespace CodexOlympia;

/// <summary>Ce qu'on peut chercher dans une zone.</summary>
public enum Genre
{
    Vue,
    Vent,
    Peche,
    Recolte,
    Carte,

    /// <summary>Un marchand : la fiche d'un objet y mène, la carte d'une zone ne
    /// le montre pas.</summary>
    Marchand,
}

/// <summary>Ce qu'il faut pour qu'un poisson morde, d'après le guide des poissons
/// du jeu. Il dit qu'il y a une heure ou une météo, jamais laquelle, et d'un gros
/// poisson rien de plus.</summary>
[Flags]
public enum Condition : byte
{
    Aucune = 0,
    Heure = 1,
    Meteo = 2,
    Autre = 4,
    Gros = 8,
}

/// <summary>Une entrée du catalogue, là où elle se trouve.</summary>
public readonly record struct Prise(string Cle, uint Id);

/// <summary>
/// Un endroit du monde où il y a quelque chose à prendre.
/// <c>Nom</c> est son lieu-dit, ou la personne qui s'y tient ; <c>Marque</c>
/// son symbole sur la carte ; <c>Geste</c> l'émote qu'une vue demande.
/// <c>Autrement</c> : le harpon plutôt que la ligne, l'échange plutôt que le
/// duel. <c>Y</c> est sa hauteur, quand le jeu la donne, et <c>Coin</c> le
/// numéro d'un lieu de pêche à la ligne : de quoi s'y faire mener (PLG-R94).
/// <c>Niveau</c> : celui du point de récolte ou du lieu de pêche, zéro sinon.
/// </summary>
public sealed record Endroit(
    string Id,
    Genre Genre,
    uint Territoire,
    float X,
    float Z,
    string Nom,
    IReadOnlyList<Prise> Prises,
    IReadOnlyList<Creneau> Heures,
    uint Marque,
    string Geste = "",
    bool Autrement = false,
    float? Y = null,
    uint Coin = 0,
    int Niveau = 0);

/// <summary>Une zone où il y a quelque chose à chercher, telle qu'elle se
/// choisit dans une liste. <c>Extension</c> : zéro pour le jeu de base, un par
/// extension ensuite.</summary>
public sealed record Destination(uint Territoire, string Nom, int Extension);

/// <summary>
/// Une zone : son nom, son image d'arrivée, son plan, et de quoi passer d'une
/// position du monde à un point du plan.
/// </summary>
public sealed record Zone(
    uint Territoire, uint Carte, string Nom, string? Image, string? Plan,
    float Echelle, int DecalageX, int DecalageZ, uint Ciel)
{
    /// <summary>Le côté du plan, en points.</summary>
    public const float Cote = 2048f;

    /// <summary>Où tombe une position du monde sur le plan, de zéro à un dans
    /// chaque sens.</summary>
    public System.Numerics.Vector2 Placer(float x, float z) => new(
        ((x + DecalageX) * Echelle + Cote / 2f) / Cote,
        ((z + DecalageZ) * Echelle + Cote / 2f) / Cote);

    /// <summary>La position du monde sous un point du plan.</summary>
    public static (float X, float Z) DuPlan(float px, float pz, float echelle, int dx, int dz) =>
        ((px - Cote / 2f) / echelle - dx, (pz - Cote / 2f) / echelle - dz);
}

/// <summary>
/// Tout ce que le jeu sait placer dans le monde, zone par zone (PLG-R83).
///
/// Rien ne vient du réseau : les vues, les lieux de pêche, les points de
/// récolte et les duellistes ont leur position dans les tables du client, et les
/// vents éthérés dans les fichiers de zone. L'index se bâtit une fois, hors du
/// fil du jeu, en une fraction de seconde. Chaque genre se bâtit pour son
/// compte : une table qui change de forme n'emporte que le sien.
///
/// Les numéros sont ceux du catalogue : on sait donc ce que le joueur a déjà.
/// </summary>
public sealed class Alentours(IDataManager donnees, IPluginLog journal)
{
    private static readonly IReadOnlyList<Creneau> TouteHeure = [];

    /// <summary>Ce qu'une carte montre, et ce qu'on peut y couper.</summary>
    public static readonly IReadOnlyList<Genre> Cherchables =
        [Genre.Vue, Genre.Vent, Genre.Peche, Genre.Recolte, Genre.Carte];

    private volatile Dictionary<uint, List<Endroit>>? index;
    private ILookup<Prise, Endroit>? parPrise;
    private bool lance;

    public bool Pret => index is not null;

    /// <summary>Bâtit l'index s'il ne l'est pas encore.</summary>
    public void Assurer()
    {
        if (lance) return;
        lance = true;
        _ = Task.Run(Batir);
    }

    /// <summary>Ce qu'il y a dans une zone, ou rien.</summary>
    public IReadOnlyList<Endroit> Dans(uint territoire) =>
        index is { } i && i.TryGetValue(territoire, out var l) ? l : [];

    /// <summary>Tous les endroits où se trouve une entrée du catalogue. Une zone
    /// refaite garde ses anciennes versions : la dernière seule compte, quand
    /// l'entrée y est encore.</summary>
    public IReadOnlyList<Endroit> Ou(Prise prise)
    {
        if (index is null || parPrise is not { } l) return [];
        var tous = l[prise].ToList();
        var actuels = tous.Where(e => actuelles.Contains(e.Territoire)).ToList();
        return actuels.Count > 0 ? actuels : tous;
    }

    private HashSet<uint> actuelles = [];

    private Dictionary<uint, Condition> conditions = [];

    /// <summary>Ce qu'il faut pour qu'un poisson morde.</summary>
    public Condition ConditionDe(Prise p) =>
        index is not null && p.Cle == "fish" ? conditions.GetValueOrDefault(p.Id) : Condition.Aucune;

    /// <summary>Les zones où il y a quelque chose à chercher, dans l'ordre où la
    /// carte du jeu les range.</summary>
    public IReadOnlyList<Destination> Destinations { get; private set; } = [];

    internal void Batir()
    {
        var debut = DateTime.UtcNow;
        var tout = new List<Endroit>();
        Essayer("vues", () => Vues(tout));
        Essayer("vents éthérés", () => Vents(tout));
        Essayer("lieux de pêche", () => Peches(tout));
        Essayer("bancs de harpon", () => Harpons(tout));
        Essayer("guide des poissons", () => conditions = Mordre());
        Essayer("points de récolte", () => Recoltes(tout));
        Essayer("duellistes", () => Cartes(tout));
        var parZone = tout.GroupBy(e => e.Territoire).ToDictionary(g => g.Key, g => g.ToList());
        Essayer("zones", () => Destinations = Ranger(parZone.Keys));
        actuelles = [.. Destinations.Select(d => d.Territoire)];
        parPrise = tout.SelectMany(e => e.Prises.Distinct().Select(p => (Prise: p, Endroit: e)))
            .ToLookup(x => x.Prise, x => x.Endroit);
        index = parZone;
        journal.Information("alentours : {0} endroits dans {1} zones, en {2} ms",
            tout.Count, parZone.Count, (int)(DateTime.UtcNow - debut).TotalMilliseconds);
    }

    private List<Destination> Ranger(IEnumerable<uint> territoires)
    {
        const uint Residence = 13;
        var lignes = donnees.GetExcelSheet<TerritoryType>();
        var zones = new List<(TerritoryType Ligne, string Nom, Map Plan)>();
        foreach (var id in territoires)
            if (lignes.GetRowOrDefault(id) is { } t && t.Map.ValueNullable is { SizeFactor: > 0 } plan
                && t.PlaceName.ValueNullable?.Name.ExtractText() is { Length: > 0 } nom)
                zones.Add((t, nom, plan));
        // Un quartier résidentiel n'a pas d'extension à lui : il suit sa région.
        var parRegion = zones.GroupBy(z => z.Ligne.PlaceNameRegion.RowId)
            .ToDictionary(g => g.Key, g => g.Max(z => z.Ligne.ExVersion.RowId));
        return [.. zones
            // Une zone refaite garde ses anciennes versions : on va dans la
            // dernière.
            .GroupBy(z => z.Nom).Select(g => g.MaxBy(z => z.Ligne.RowId))
            // Ce que la carte du jeu ne range pas vient à la fin.
            .OrderBy(z => z.Plan.PriorityUI == 0)
            .ThenBy(z => z.Plan.PriorityCategoryUI).ThenBy(z => z.Plan.PriorityUI).ThenBy(z => z.Ligne.RowId)
            .Select(z => new Destination(z.Ligne.RowId, z.Nom, (int)(z.Ligne.TerritoryIntendedUse.RowId == Residence
                ? parRegion[z.Ligne.PlaceNameRegion.RowId]
                : z.Ligne.ExVersion.RowId)))];
    }

    private void Essayer(string quoi, System.Action faire)
    {
        try
        {
            faire();
        }
        catch (Exception e)
        {
            journal.Warning("alentours : {0} illisibles : {1}", quoi, e.Message);
        }
    }

    // ------------------------------------------------------- l'exploration

    private void Vues(List<Endroit> ou)
    {
        foreach (var r in donnees.GetExcelSheet<Adventure>())
        {
            var nom = r.Name.ExtractText();
            if (r.RowId < Photo.PremiereVue || nom.Length == 0) continue;
            if (r.Level.ValueNullable is not { } position || position.Territory.RowId == 0) continue;
            // La fin est la dernière minute où la vue s'ouvre, pas la première
            // où elle ne s'ouvre plus. Deux zéros : à toute heure.
            IReadOnlyList<Creneau> heures = r.MinTime == 0 && r.MaxTime == 0
                ? TouteHeure
                : [Creneau.Entre(r.MinTime, r.MaxTime + 1)];
            ou.Add(new Endroit(
                $"vue{r.RowId}", Genre.Vue, position.Territory.RowId, position.X, position.Z, nom,
                [new Prise("exploration", r.RowId - Photo.PremiereVue + 1)], heures, Ui.Images.Vue,
                r.Emote.ValueNullable?.Name.ExtractText() ?? string.Empty, Y: position.Y));
        }
    }

    /// <summary>Les vents du terrain : l'objet du monde qui porte la ligne du
    /// vent, dans le fichier de sa zone. Ceux qu'une quête donne n'ont pas de
    /// lieu.</summary>
    private void Vents(List<Endroit> ou)
    {
        const uint Etendue = 4096;
        var parObjet = new Dictionary<uint, uint>();
        foreach (var o in donnees.GetExcelSheet<EObj>())
            if (o.Data.RowId >= Photo.PremierCourant && o.Data.RowId < Photo.PremierCourant + Etendue)
                parObjet[o.RowId] = o.Data.RowId;

        foreach (var t in donnees.GetExcelSheet<TerritoryType>())
        {
            const uint MondeOuvert = 1;
            var bg = t.Bg.ExtractText();
            if (bg.Length == 0 || t.Map.RowId == 0 || t.TerritoryIntendedUse.RowId != MondeOuvert) continue;
            LgbFile? fichier;
            try
            {
                fichier = donnees.GetFile<LgbFile>("bg/" + bg[..(bg.LastIndexOf('/') + 1)] + "planevent.lgb");
            }
            catch
            {
                continue;
            }
            if (fichier is null) continue;
            foreach (var couche in fichier.Layers)
                foreach (var o in couche.InstanceObjects)
                {
                    if (o.AssetType != LayerEntryType.EventObject) continue;
                    var id = ((LayerCommon.EventInstanceObject)o.Object).ParentData.BaseId;
                    if (!parObjet.TryGetValue(id, out var ligne)) continue;
                    ou.Add(new Endroit(
                        $"vent{ligne}", Genre.Vent, t.RowId, o.Transform.Translation.X, o.Transform.Translation.Z,
                        string.Empty, [new Prise("exploration", ligne - Photo.PremierCourant + Photo.IdCourants)],
                        TouteHeure, Ui.Images.Vent, Y: o.Transform.Translation.Y));
                }
        }
    }

    // ------------------------------------------------------------ la pêche

    private void Peches(List<Endroit> ou)
    {
        var parObjet = new Dictionary<uint, uint>();
        foreach (var r in donnees.GetExcelSheet<FishParameter>())
            if (r.RowId != 0 && r.RowId < Photo.PremierHarpon && r.IsInLog && r.Item.Is<Item>())
                parObjet.TryAdd(r.Item.RowId, r.RowId);

        foreach (var r in donnees.GetExcelSheet<FishingSpot>())
        {
            if (r.X == 0 && r.Z == 0) continue;
            if (r.TerritoryType.ValueNullable is not { } t || t.Map.ValueNullable is not { } plan) continue;
            var prises = new List<Prise>();
            foreach (var objet in r.Item)
                if (objet.RowId != 0 && parObjet.TryGetValue(objet.RowId, out var id))
                    prises.Add(new Prise("fish", id));
            if (prises.Count == 0) continue;
            var (x, z) = Zone.DuPlan(r.X, r.Z, plan.SizeFactor / 100f, plan.OffsetX, plan.OffsetY);
            ou.Add(new Endroit(
                $"peche{r.RowId}", Genre.Peche, t.RowId, x, z, Lieudit(r.PlaceName.ValueNullable),
                prises, TouteHeure, Ui.Images.Peche, Coin: r.RowId, Niveau: r.GatheringLevel));
        }
    }

    private void Harpons(List<Endroit> ou)
    {
        foreach (var r in donnees.GetExcelSheet<SpearfishingNotebook>())
        {
            if (r.X == 0 && r.Y == 0) continue;
            if (r.TerritoryType.ValueNullable is not { } t || t.Map.ValueNullable is not { } plan) continue;
            if (r.GatheringPointBase.ValueNullable is not { } b) continue;
            var prises = new List<Prise>();
            foreach (var p in b.Item)
                if (p.RowId >= Photo.PremierHarpon)
                    prises.Add(new Prise("fish", p.RowId));
            if (prises.Count == 0) continue;
            var (x, z) = Zone.DuPlan(r.X, r.Y, plan.SizeFactor / 100f, plan.OffsetX, plan.OffsetY);
            ou.Add(new Endroit(
                $"harpon{r.RowId}", Genre.Peche, t.RowId, x, z, Lieudit(r.PlaceName.ValueNullable),
                prises, TouteHeure, Ui.Images.Peche, Autrement: true, Niveau: b.GatheringLevel));
        }
    }

    /// <summary>Les poissons qui ne mordent pas à coup sûr. Une ligne du guide
    /// porte le numéro du poisson ; un y dit qu'il y a une condition, et deux que
    /// le jeu la cache.</summary>
    private Dictionary<uint, Condition> Mordre()
    {
        const byte Dite = 1;
        var lignes = donnees.GetExcelSheet<FishParameter>();
        var sortie = new Dictionary<uint, Condition>();
        foreach (var r in donnees.GetExcelSheet<FishingNoteInfo>())
        {
            var c = Condition.Aucune;
            if (r.TimeRestriction == Dite) c |= Condition.Heure;
            if (r.WeatherRestriction == Dite) c |= Condition.Meteo;
            if (r.SpecialConditions != 0 || r.TimeRestriction > Dite || r.WeatherRestriction > Dite) c |= Condition.Autre;
            if (r.RowId < Photo.PremierHarpon && lignes.GetRowOrDefault(r.RowId) is { AchievementCredit: > 0 }) c |= Condition.Gros;
            if (c != Condition.Aucune) sortie[r.RowId] = c;
        }
        return sortie;
    }

    // ---------------------------------------------------------- la récolte

    private void Recoltes(List<Endroit> ou)
    {
        // Les deux premiers types sont ceux du mineur, les deux suivants ceux du
        // botaniste ; les autres sont des bancs de harpon.
        const uint DernierDuMineur = 1, DernierDuBotaniste = 3;
        var places = donnees.GetExcelSheet<ExportedGatheringPoint>();
        var moments = donnees.GetExcelSheet<GatheringPointTransient>();
        var vus = new HashSet<(uint Base, uint Territoire)>();
        foreach (var p in donnees.GetExcelSheet<GatheringPoint>())
        {
            if (p.TerritoryType.RowId <= 1 || p.GatheringPointBase.ValueNullable is not { } b) continue;
            var type = b.GatheringType.RowId;
            if (type > DernierDuBotaniste || !vus.Add((b.RowId, p.TerritoryType.RowId))) continue;
            if (places.GetRowOrDefault(b.RowId) is not { } place || (place.X == 0 && place.Y == 0)) continue;
            string cle;
            uint marque;
            switch (type)
            {
                case <= DernierDuMineur:
                    (cle, marque) = ("mining", Ui.Images.Mineur);
                    break;
                default:
                    (cle, marque) = ("botany", Ui.Images.Botaniste);
                    break;
            }
            var prises = new List<Prise>();
            foreach (var objet in b.Item)
                if (objet.RowId != 0)
                    prises.Add(new Prise(cle, objet.RowId));
            if (prises.Count == 0) continue;
            ou.Add(new Endroit(
                $"recolte{b.RowId}", Genre.Recolte, p.TerritoryType.RowId, place.X, place.Y,
                Lieudit(p.PlaceName.ValueNullable), prises, Heures(p, moments), marque, Niveau: b.GatheringLevel));
        }
    }

    /// <summary>Quand un point de récolte se montre. Un point éphémère a une
    /// plage, un point intact ou légendaire une table d'heures ; les autres sont
    /// toujours là. La même lecture que le catalogue du site.</summary>
    private static IReadOnlyList<Creneau> Heures(GatheringPoint p, Lumina.Excel.ExcelSheet<GatheringPointTransient> moments)
    {
        const int Vide = 65535;
        if (moments.GetRowOrDefault(p.RowId) is not { } m) return TouteHeure;
        switch (p.Type)
        {
            case 4 or 8:
                if (m.EphemeralStartTime == Vide || m.EphemeralStartTime == m.EphemeralEndTime) return TouteHeure;
                return [Creneau.Entre(m.EphemeralStartTime, m.EphemeralEndTime)];
            case 2 or 5:
            {
                if (m.GatheringRarePopTimeTable.RowId == 0
                    || m.GatheringRarePopTimeTable.ValueNullable is not { } table) return TouteHeure;
                var heures = new List<Creneau>();
                for (var i = 0; i < table.StartTime.Count && i < table.Duration.Count; i++)
                {
                    var debut = table.StartTime[i];
                    var duree = Creneau.Minutes(table.Duration[i]);
                    if (debut == Vide || duree <= 0) continue;
                    heures.Add(new Creneau(Creneau.Minutes(debut) % Creneau.Journee, duree));
                }
                return heures;
            }
            default:
                return TouteHeure;
        }
    }

    // ----------------------------------------------------------- les cartes

    /// <summary>Les cartes qu'une personne donne : gagnées en duel contre elle,
    /// ou échangées chez elle. Une personne qui en a plusieurs ne fait qu'un
    /// endroit.</summary>
    private void Cartes(List<Endroit> ou)
    {
        const uint Duel = 6, Echange = 10;
        var positions = donnees.GetExcelSheet<Level>();
        var personnes = donnees.GetExcelSheet<ENpcResident>();
        foreach (var groupe in donnees.GetExcelSheet<TripleTriadCardResident>()
                     .Where(c => c.AcquisitionType.RowId is Duel or Echange)
                     .GroupBy(c => (Facon: c.AcquisitionType.RowId, Qui: c.Acquisition.RowId, Ou: c.Location.RowId)))
        {
            if (positions.GetRowOrDefault(groupe.Key.Ou) is not { } p || p.Territory.RowId == 0) continue;
            var qui = personnes.GetRowOrDefault(groupe.Key.Qui)?.Singular.ExtractText() ?? string.Empty;
            ou.Add(new Endroit(
                $"carte{groupe.Key.Facon}-{groupe.Key.Qui}-{groupe.Key.Ou}", Genre.Carte,
                p.Territory.RowId, p.X, p.Z, Majuscule(qui),
                [.. groupe.Select(c => new Prise("cards", c.RowId))], TouteHeure, Ui.Images.TripleTriade,
                Autrement: groupe.Key.Facon == Echange, Y: p.Y));
        }
    }

    // ------------------------------------------------------------- la zone

    private readonly Dictionary<(uint Territoire, uint Carte), Zone?> zones = new();

    /// <summary>Une zone et son plan, ou rien quand le jeu n'en donne pas. Une
    /// carte à zéro : le plan principal de la zone.</summary>
    public Zone? ZoneDe(uint territoire, uint carte)
    {
        if (zones.TryGetValue((territoire, carte), out var deja)) return deja;
        return zones[(territoire, carte)] = Lire(territoire, carte);
    }

    private Zone? Lire(uint territoire, uint carte)
    {
        if (territoire == 0 || donnees.GetExcelSheet<TerritoryType>().GetRowOrDefault(territoire) is not { } t) return null;
        var plan = donnees.GetExcelSheet<Map>().GetRowOrDefault(carte) is { } m && carte != 0 ? m : t.Map.ValueNullable;
        if (plan is not { } p || p.SizeFactor == 0) return null;
        var id = p.Id.ExtractText();
        var nom = t.PlaceName.ValueNullable?.Name.ExtractText() ?? string.Empty;
        return new Zone(
            territoire, p.RowId, nom, ImageDe(t),
            id.Length == 0 ? null : Existe($"ui/map/{id}/{id.Replace("/", string.Empty)}", "_m.tex"),
            p.SizeFactor / 100f, p.OffsetX, p.OffsetY, t.WeatherRate.RowId);
    }

    private readonly Dictionary<uint, IReadOnlyList<System.Numerics.Vector2>> etherites = new();

    /// <summary>Les éthérites d'une zone, sur son plan de zéro à un : c'est de là
    /// qu'on part en y arrivant.</summary>
    public IReadOnlyList<System.Numerics.Vector2> Etherites(uint territoire)
    {
        const byte Etherite = 3;
        if (etherites.TryGetValue(territoire, out var deja)) return deja;
        var sortie = new List<System.Numerics.Vector2>();
        if (donnees.GetExcelSheet<TerritoryType>().GetRowOrDefault(territoire)?.Map.ValueNullable is { MapMarkerRange: > 0 } plan
            && donnees.GetSubrowExcelSheet<MapMarker>().TryGetRow(plan.MapMarkerRange, out var marques))
            foreach (var m in marques)
                if (m.DataType == Etherite)
                    sortie.Add(new System.Numerics.Vector2(m.X / Zone.Cote, m.Y / Zone.Cote));
        return etherites[territoire] = sortie;
    }

    private string? ImageDe(TerritoryType t) =>
        Existe("ui/loadingimage/" + (t.LoadingImage.ValueNullable?.FileName.ExtractText() ?? string.Empty), "_hr1.tex", ".tex");

    private string? parDefaut;

    /// <summary>L'image d'une zone que tout le monde a, pour les endroits que le
    /// jeu ne montre pas en arrivant.</summary>
    public string? ImageParDefaut()
    {
        const uint Thavnair = 957;
        return parDefaut ??= donnees.GetExcelSheet<TerritoryType>().GetRowOrDefault(Thavnair) is { } t ? ImageDe(t) : null;
    }

    private string? Existe(string debut, params string[] fins)
    {
        if (debut.EndsWith('/')) return null;
        foreach (var fin in fins)
            if (donnees.FileExists(debut + fin))
                return debut + fin;
        return null;
    }

    // -------------------------------------------------------------- le ciel

    /// <summary>Le nom et l'icône d'un temps, dans la langue du jeu.</summary>
    public (string Nom, uint Icone)? Temps(uint ciel) =>
        ciel != 0 && donnees.GetExcelSheet<Weather>().GetRowOrDefault(ciel) is { } r && r.Icon > 0
            ? (r.Name.ExtractText(), (uint)r.Icon)
            : null;

    /// <summary>Le temps qu'il fera dans une zone à un instant, zéro si ses
    /// tables ne le disent pas.</summary>
    public uint Ciel(uint taux, double unix)
    {
        if (taux == 0 || donnees.GetExcelSheet<WeatherRate>().GetRowOrDefault(taux) is not { } r) return 0;
        var tirage = Eorzea.Tirage(unix);
        var somme = 0;
        for (var i = 0; i < r.Weather.Count && i < r.Rate.Count; i++)
        {
            somme += r.Rate[i];
            if (tirage < somme) return r.Weather[i].RowId;
        }
        return 0;
    }

    private Dictionary<string, HashSet<uint>>? ciels;

    /// <summary>Les temps du jeu qui portent un de ces noms, écrits en anglais
    /// au catalogue : plusieurs lignes ont le même.</summary>
    public HashSet<uint> CielsNommes(IReadOnlyList<string> noms)
    {
        if (ciels is null)
        {
            ciels = new Dictionary<string, HashSet<uint>>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in donnees.GetExcelSheet<Weather>(Dalamud.Game.ClientLanguage.English))
            {
                var nom = r.Name.ExtractText();
                if (nom.Length == 0) continue;
                if (!ciels.TryGetValue(nom, out var l)) ciels[nom] = l = [];
                l.Add(r.RowId);
            }
        }
        var trouves = new HashSet<uint>();
        foreach (var n in noms)
            if (ciels.TryGetValue(n, out var l)) trouves.UnionWith(l);
        return trouves;
    }

    /// <summary>Les mêmes temps, dans la langue du jeu.</summary>
    public IReadOnlyList<string> Traduire(IReadOnlyList<string> noms)
    {
        if (noms.Count == 0) return [];
        var temps = donnees.GetExcelSheet<Weather>();
        return [.. noms
            .Select(n => CielsNommes([n]).Select(id => temps.GetRowOrDefault(id)?.Name.ExtractText() ?? string.Empty)
                .FirstOrDefault(t => t.Length > 0) ?? n)
            .Distinct()];
    }

    private static string Lieudit(PlaceName? lieu) => Majuscule(lieu?.Name.ExtractText() ?? string.Empty);

    private static string Majuscule(string t) => t.Length == 0 ? t : char.ToUpper(t[0]) + t[1..];
}
