using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Services;

namespace CodexOlympia.Ui;

/// <summary>
/// Les images de l'interface, toutes prises dans le jeu (PLG-R82) : ses icônes,
/// ses vues de zone, ses cartes. La seule que le plugin apporte est la sienne,
/// le livre du Codex.
/// </summary>
internal static class Images
{
    /// <summary>Les icônes que l'interface emploie, sous leur numéro dans le
    /// jeu.</summary>
    public const uint Accueil = 1, Collections = 21, Reglages = 29, Autour = 55;
    public const uint Vue = 60429, Vent = 60033, Peche = 60465, Botaniste = 60433, Mineur = 60438;
    public const uint TripleTriade = 27661, Joueur = 60443, Marchand = 60412;
    public const uint Synchro = 84, Horloge = 43, Tenue = 32, Jeton = 65, Coller = 47, Lire = 46;

    private static ITextureProvider? textures;

    public static void Poser(ITextureProvider t) => textures = t;

    public static IDalamudTextureWrap? Icone(uint id) =>
        id != 0 && textures is not null && textures.TryGetFromGameIcon(new GameIconLookup(id), out var t)
            ? t.GetWrapOrDefault()
            : null;

    /// <summary>Une image du jeu par son chemin, quand il existe.</summary>
    public static IDalamudTextureWrap? DuJeu(string? chemin) =>
        string.IsNullOrEmpty(chemin) ? null : textures?.GetFromGame(chemin).GetWrapOrDefault();

    public static IDalamudTextureWrap? Livre() =>
        textures?.GetFromManifestResource(Assembly.GetExecutingAssembly(), "CodexOlympia.Images.codex.png")
            .GetWrapOrDefault();

    /// <summary>Les symboles de carte se dessinent plus petits que leur image :
    /// une marge vide les entoure. On les agrandit pour qu'ils pèsent autant que
    /// les autres.</summary>
    public static bool Symbole(uint id) => id is Vue or Peche or Botaniste or Mineur or Marchand;

    /// <summary>Dessine une icône du jeu dans un carré. Faux tant que l'image
    /// n'est pas arrivée : la place reste, vide.</summary>
    public static bool Poser(ImDrawListPtr dl, uint id, Vector2 ou, float cote, float force = 1f, float rond = 5f)
    {
        if (Icone(id) is not { } image) return false;
        if (Symbole(id))
        {
            ou -= new Vector2(cote * 0.25f);
            cote *= 1.5f;
            rond = 0f;
        }
        Peinture.Image(dl, image, ou, ou + new Vector2(cote), Vector2.Zero, Vector2.One,
            new Vector4(1f, 1f, 1f, force), rond * Peinture.Echelle);
        return true;
    }
}
