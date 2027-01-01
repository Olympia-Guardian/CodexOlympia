using System.Numerics;
using CodexOlympia.Ui;
using Dalamud.Bindings.ImGui;

namespace CodexOlympia;

/// <summary>
/// La recherche dans toutes les collections (PLG-R95) : la grille montre ce que
/// la collection ouverte en a, puis ce que les autres en ont. Le texte reste
/// quand on change de collection, et chaque rubrique dit combien elle en
/// trouve.
/// </summary>
public sealed partial class Fenetre
{
    /// <summary>En dessous, trop de noms répondent pour que chercher partout
    /// apprenne quelque chose.</summary>
    private const int LettresPartout = 2;

    private const int TrouvesMontres = 40;

    /// <summary>Une entrée et ses deux noms, prêts à comparer.</summary>
    private sealed record Nommee(Entree Entree, uint Numero, string Nom, string Autre);

    private sealed record Trouve(Declaree Collection, Entree Entree, uint Numero);

    /// <summary>Ce qu'une recherche a donné. <c>ParCle</c> compte tout,
    /// <c>Ailleurs</c> nomme ce qui n'est pas dans la collection
    /// ouverte.</summary>
    private sealed record Resultats(
        IReadOnlyDictionary<string, int> ParCle, List<Trouve> Ailleurs, HashSet<(string Cle, uint Id)> Mien);

    private static readonly Resultats Rien = new(new Dictionary<string, int>(), [], []);

    /// <summary>Les noms de tout ce que la galerie montre : trente mille, mis à
    /// plat une fois, hors du fil du jeu.</summary>
    private Task<Dictionary<string, Nommee[]>>? noms;
    private (Catalogue? Cat, bool Fr) nomsPour;

    private Resultats resultats = Rien;
    private (string Texte, string Cle, int Version, object? Noms) resultatsPour;

    private bool ChercheTout => galerieRecherche.Trim().Length >= LettresPartout;

    /// <summary>Vrai tant que les noms se préparent : une grille vide ne veut pas
    /// encore dire qu'il n'y a rien.</summary>
    private bool ChercheEncore => ChercheTout && noms is not { IsCompleted: true };

    private Dictionary<string, Nommee[]>? Noms()
    {
        var pour = (plugin.Catalogue, Mots.Fr);
        if (noms is null || nomsPour != pour)
        {
            nomsPour = pour;
            // Les numéros se demandent ici : leurs ponts se bâtissent sur le fil
            // du jeu.
            var aPlat = Rubriques.SelectMany(r => r.Membres).Select(m => m.Cle).Distinct()
                .Where(plugin.Tables.ContainsKey)
                .Select(cle => (Cle: cle, Entrees: plugin.Tables[cle].Select(e => (e, plugin.NumeroCatalogue(cle, e.Id))).ToArray()))
                .ToArray();
            var cat = plugin.Catalogue;
            noms = Task.Run(() => aPlat.ToDictionary(x => x.Cle, x => x.Entrees
                .Select(t => new Nommee(t.e, t.Item2, Plat(t.e.Nom), Plat(cat?.AutreNom(x.Cle, t.Item2) ?? string.Empty)))
                .ToArray()));
        }
        return noms is { IsCompletedSuccessfully: true } ? noms.Result : null;
    }

    private Resultats Chercher()
    {
        if (!ChercheTout) return Rien;
        var tous = Noms();
        var pour = (Plat(galerieRecherche.Trim()), galerieCle, versionFiltres, (object?)tous);
        if (tous is null || resultatsPour == pour) return tous is null ? Rien : resultats;
        resultatsPour = pour;
        resultats = Rien;

        var (texte, _, _, _) = pour;
        var f = plugin.Reglages.Filtres;
        var parCle = new Dictionary<string, int>();
        var ailleurs = new List<(bool Debut, Trouve Quoi)>();
        foreach (var c in Rubriques.SelectMany(r => r.Membres))
        {
            if (!tous.TryGetValue(c.Cle, out var liste) || parCle.ContainsKey(c.Cle)) continue;
            var trouves = liste.Where(n => n.Nom.Contains(texte, StringComparison.Ordinal)
                                           || n.Autre.Contains(texte, StringComparison.Ordinal)).ToList();
            if (trouves.Count > 0 && Filtre(f, c.Cle))
            {
                // Les filtres valent pour toutes les collections, comme quand on
                // les ouvre une à une.
                var offerts = Offerts(c.Cle);
                var mien = plugin.Miens(c.Cle, [.. trouves.Select(n => n.Entree)]);
                trouves.RemoveAll(n => !Garde.Garder(f, offerts, plugin.Catalogue, c.Cle, n.Numero, mien.Contains(n.Entree.Id)));
            }
            parCle[c.Cle] = trouves.Count;
            if (c.Cle == galerieCle) continue;
            ailleurs.AddRange(trouves.Select(n => (
                n.Nom.StartsWith(texte, StringComparison.Ordinal) || n.Autre.StartsWith(texte, StringComparison.Ordinal),
                new Trouve(c, n.Entree, n.Numero))));
        }
        var ranges = ailleurs.OrderByDescending(x => x.Debut).Select(x => x.Quoi).ToList();
        var miens = new HashSet<(string, uint)>();
        foreach (var g in ranges.Take(TrouvesMontres).GroupBy(t => t.Collection.Cle))
        {
            var mien = plugin.Miens(g.Key, [.. g.Select(t => t.Entree)]);
            miens.UnionWith(g.Where(t => mien.Contains(t.Entree.Id)).Select(t => (g.Key, t.Entree.Id)));
        }
        return resultats = new Resultats(parCle, ranges, miens);
    }

    /// <summary>Vrai quand un filtre peut agir sur une collection.</summary>
    private static bool Filtre(FiltresGalerie f, string cle) =>
        f.Possession != "tout" || f.Echange != "tout" || f.Extension is not null || f.Exclure.Count > 0
        || f.Source.GetValueOrDefault(cle) is { Length: > 0 };

    /// <summary>Combien une rubrique en trouve, ou rien hors d'une
    /// recherche.</summary>
    private int? TrouvesDans(Rubrique r, Resultats res) =>
        ChercheTout && !ChercheEncore ? r.Membres.Sum(m => res.ParCle.GetValueOrDefault(m.Cle)) : null;

    /// <summary>La collection à ouvrir d'une rubrique : pendant une recherche, la
    /// première qui en a trouvé.</summary>
    private string PremiereDe(Rubrique r, Resultats res) =>
        (r.Membres.FirstOrDefault(m => res.ParCle.GetValueOrDefault(m.Cle) > 0) ?? r.Membres[0]).Cle;

    /// <summary>Ce que les autres collections ont trouvé, sous la grille. Rend la
    /// hauteur où la liste finit.</summary>
    private float Ailleurs(ImDrawListPtr dl, Resultats res, Vector2 ou, float large)
    {
        const float H = 44f, Ecart = 5f;
        var y = ou.Y;
        Texte.TitreCourt(Mots.DansLesAutres, new Vector2(ou.X, y), large, Teintes.Encre, 18);
        y += Texte.Hauteur(Police.Titre(18)) + 6f * E;
        var colonnes = Math.Max(1, (int)((large + Ecart * E) / ((250f + Ecart) * E)));
        var l = (large - Ecart * E * (colonnes - 1)) / colonnes;
        var montres = Math.Min(TrouvesMontres, res.Ailleurs.Count);
        for (var i = 0; i < montres; i++)
        {
            var t = res.Ailleurs[i];
            var a = new Vector2(ou.X + i % colonnes * (l + Ecart * E), y + i / colonnes * (H + Ecart) * E);
            var b = a + new Vector2(l, H * E);
            var id = $"##trouve-{t.Collection.Cle}-{t.Entree.Id}";
            var g = Pieces.Zone(id, a, b - a);
            var chaud = Mouvement.Survol(id + "#survol", g.Dessus);
            Peinture.Carte(dl, a, b, Teintes.RondTuile * E, Teintes.Eclaircir(Teintes.Puits, chaud * 0.05f),
                Vector4.Lerp(Teintes.Filet, Teintes.Bronze, chaud));
            // Quelques succès cachés n'ont pas d'icône.
            Images.Poser(dl, t.Entree.Icone != 0 ? t.Entree.Icone : t.Collection.Icone, a + new Vector2(6f * E), 32f * E);
            var bout = b.X - 10f * E;
            if (res.Mien.Contains((t.Collection.Cle, t.Entree.Id)))
            {
                var c = new Vector2(bout - 8.5f * E, (a.Y + b.Y) * 0.5f);
                Peinture.Plein(dl, c - new Vector2(8.5f * E), c + new Vector2(8.5f * E), Teintes.Bronze, 4f * E);
                Peinture.Coche(dl, c, 11f * E, Teintes.SurBronze);
                bout -= 25f * E;
            }
            var x = a.X + 48f * E;
            var p1 = Police.Demi(13);
            var p2 = Police.Normal(12);
            var h1 = Texte.Hauteur(p1);
            var haut = a.Y + (H * E - h1 - Texte.Hauteur(p2) + 3f * E) * 0.5f;
            var nom = plugin.Catalogue?.NomsDe(t.Collection.Cle, t.Numero, t.Entree.Nom).Nom ?? t.Entree.Nom;
            Texte.Court(nom, new Vector2(x, haut), bout - x, Teintes.Encre, p1);
            Texte.Court(t.Collection.NomUn, new Vector2(x, haut + h1 - 3f * E), bout - x, Teintes.Discret, p2);
            if (g.Clic)
            {
                Choisir(t.Collection.Cle);
                galerieChoisi = t.Entree.Id;
                galerieViser = true;
            }
        }
        y += (montres + colonnes - 1) / colonnes * (H + Ecart) * E;
        if (res.Ailleurs.Count > montres)
        {
            Texte.A(Mots.EtAutres(res.Ailleurs.Count - montres), new Vector2(ou.X, y + 2f * E), Teintes.Discret, Police.Normal(13));
            y += Texte.Hauteur(Police.Normal(13)) + 6f * E;
        }
        return y;
    }
}
