using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Plugin.Services;

namespace CodexOlympia.Ui;

internal enum Graisse
{
    Normal,
    Demi,
    Gras,
    /// <summary>La capitale étroite des titres.</summary>
    Titre,
}

/// <summary>Une police à une taille. La taille est celle du cadratin, en pixels
/// à l'échelle un, comme on la donne à une page web.</summary>
internal readonly record struct Police(Graisse Graisse, int Px)
{
    public static Police Normal(int px) => new(Graisse.Normal, px);
    public static Police Demi(int px) => new(Graisse.Demi, px);
    public static Police Gras(int px) => new(Graisse.Gras, px);
    public static Police Titre(int px) => new(Graisse.Titre, px);

    /// <summary>La police de tout ce qui n'en demande pas une autre.</summary>
    public static readonly Police Corps = Normal(14);
}

/// <summary>
/// Les polices du plugin (PLG-R81) : League Gothic pour les titres, Source Sans
/// pour le reste, livrées dans la DLL.
///
/// Elles se bâtissent à côté, sans bloquer le jeu : tant qu'elles ne sont pas
/// prêtes, ou si le jeu les refuse, la fenêtre s'écrit dans la police de
/// Dalamud. Elles ne connaissent que l'alphabet latin : la police du jeu vient
/// derrière pour les signes qu'elles n'ont pas, et pour les noms japonais.
/// </summary>
internal sealed class Polices : IDisposable
{
    /// <summary>Les tailles que l'interface emploie. Une police s'inscrit ici
    /// avant de servir : l'atlas se bâtit d'un coup.</summary>
    private static readonly Police[] Toutes =
    [
        Police.Normal(12), Police.Normal(13), Police.Normal(14), Police.Normal(15), Police.Normal(18),
        Police.Demi(12), Police.Demi(13), Police.Demi(14), Police.Demi(15), Police.Demi(18),
        Police.Gras(12), Police.Gras(13), Police.Gras(14), Police.Gras(15),
        Police.Titre(18), Police.Titre(20), Police.Titre(22), Police.Titre(24), Police.Titre(26),
        Police.Titre(28), Police.Titre(30), Police.Titre(36), Police.Titre(38), Police.Titre(52),
    ];

    /// <summary>L'espacement des titres, en part de cadratin.</summary>
    private const float EspaceTitre = 0.05f;

    /// <summary>Ce qui met une police en place, le temps d'un dessin. Rien tant
    /// qu'aucune n'est posée : on écrit alors dans la police du moment.</summary>
    private static Func<Police, IDisposable?>? poser;

    private readonly IFontAtlas atlas;
    private readonly Dictionary<Police, IFontHandle> poignees = new();

    public Polices(Dalamud.Interface.IUiBuilder ui, IPluginLog journal, bool japonais)
    {
        atlas = ui.CreateFontAtlas(FontAtlasAutoRebuildMode.Async, isGlobalScaled: true, "CodexOlympia");
        try
        {
            using (atlas.SuppressAutoRebuild())
                foreach (var p in Toutes)
                {
                    var voulue = p;
                    poignees[p] = atlas.NewDelegateFontHandle(etape =>
                        etape.OnPreBuild(outil => Batir(outil, voulue, japonais, journal)));
                }
        }
        catch (Exception e)
        {
            journal.Warning("polices indisponibles : {0}", e.Message);
        }
        poser = Poser;
    }

    public void Dispose()
    {
        poser = null;
        foreach (var p in poignees.Values) p.Dispose();
        poignees.Clear();
        atlas.Dispose();
    }

    /// <summary>Met une police en place jusqu'à la fin du bloc.</summary>
    public static Pose Avec(Police p) => new(poser?.Invoke(p));

    private IDisposable? Poser(Police p) =>
        poignees.TryGetValue(p, out var poignee) && poignee.Available ? poignee.Push() : null;

    internal readonly struct Pose(IDisposable? fin) : IDisposable
    {
        public void Dispose() => fin?.Dispose();
    }

    /// <summary>La hauteur que le moteur demande pour un cadratin donné : du
    /// plus haut au plus bas de la police, pas le cadratin lui-même.</summary>
    internal static float Hauteur(Police p) => p.Px * (p.Graisse == Graisse.Titre ? 1.2f : 1.424f);

    internal static string Fichier(Graisse g) => g switch
    {
        Graisse.Titre => "LeagueGothic-Regular.ttf",
        Graisse.Gras => "SourceSans3-Bold.ttf",
        Graisse.Demi => "SourceSans3-SemiBold.ttf",
        _ => "SourceSans3-Regular.ttf",
    };

    private static readonly Dictionary<Graisse, byte[]> octets = new();

    private static byte[] Octets(Graisse g)
    {
        lock (octets)
        {
            if (octets.TryGetValue(g, out var deja)) return deja;
            var asm = Assembly.GetExecutingAssembly();
            using var flux = asm.GetManifestResourceStream("CodexOlympia.Polices." + Fichier(g))
                             ?? throw new InvalidOperationException("police absente : " + Fichier(g));
            using var copie = new MemoryStream();
            flux.CopyTo(copie);
            return octets[g] = copie.ToArray();
        }
    }

    /// <summary>Le latin et la ponctuation, que les deux polices ont.</summary>
    private static readonly ushort[] Latin =
    [
        0x0020, 0x024F, 0x1E00, 0x1EFF, 0x2010, 0x2027, 0x2030, 0x203A, 0x2044, 0x2044,
        0x2070, 0x209F, 0x20AC, 0x20AC, 0x2122, 0x2122, 0,
    ];

    /// <summary>Les signes que le jeu écrit et qu'elles n'ont pas : lettres
    /// grecques, flèches, formes, notes de musique, et ses propres
    /// symboles.</summary>
    private static readonly ushort[] Signes =
    [
        0x0370, 0x03FF, 0x203B, 0x203B, 0x2190, 0x27BF, 0xE020, 0xE0DB, 0xFF00, 0xFFEF, 0,
    ];

    private static readonly ushort[] SignesEtJaponais =
    [
        0x0370, 0x03FF, 0x203B, 0x203B, 0x2190, 0x27BF, 0x3000, 0x30FF, 0x4E00, 0x9FFF,
        0xE020, 0xE0DB, 0xFF00, 0xFFEF, 0,
    ];

    private static void Batir(IFontAtlasBuildToolkitPreBuild outil, Police p, bool japonais, IPluginLog journal)
    {
        var reglage = new SafeFontConfig { SizePx = Hauteur(p), GlyphRanges = Latin };
        if (p.Graisse == Graisse.Titre)
            reglage.GlyphExtraSpacing = new System.Numerics.Vector2(EspaceTitre * p.Px * outil.Scale, 0f);
        var police = outil.AddFontFromMemory(Octets(p.Graisse), reglage, Fichier(p.Graisse));
        outil.Font = police;
        try
        {
            outil.AddGameGlyphs(
                new GameFontStyle(GameFontFamily.Axis, p.Px), japonais ? SignesEtJaponais : Signes, police);
            outil.AttachExtraGlyphsForDalamudLanguage(
                new SafeFontConfig { SizePx = Hauteur(p), MergeFont = police });
        }
        catch (Exception e)
        {
            // Sans la police du jeu, il manque des signes, pas la fenêtre.
            journal.Debug("signes du jeu absents d'une police : {0}", e.Message);
        }
    }
}
