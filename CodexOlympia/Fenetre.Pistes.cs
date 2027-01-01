using System.Numerics;
using CodexOlympia.Ui;
using Dalamud.Bindings.ImGui;

namespace CodexOlympia;

/// <summary>
/// Dans une fiche, les endroits où l'entrée s'obtient (PLG-R50) : chacun sur sa
/// ligne, le premier choisi d'office, et le geste au pied de la fiche y mène.
/// </summary>
public sealed partial class Fenetre
{
    /// <summary>Au-delà, la fiche ne serait plus qu'une liste.</summary>
    private const int PistesMontrees = 4;

    /// <summary>L'endroit choisi, pour l'entrée qu'on regarde : il ne change pas
    /// de lui-même quand le joueur marche, seulement quand il change de
    /// zone.</summary>
    private (string Cle, uint Id, uint Ici) pistePour;
    private (uint Territoire, string Id) pisteChoisie;
    private bool pistesToutes;

    private static (uint, string) Nom(Piste p) =>
        (p.Endroit.Territoire, p.Endroit.Nom.Length > 0 ? p.Endroit.Nom : p.Endroit.Id);

    private Piste? PisteChoisie(IReadOnlyList<Piste> pistes)
    {
        if (pistePour != (galerieCle, galerieChoisi, plugin.Territoire))
        {
            if (pistePour.Cle != galerieCle || pistePour.Id != galerieChoisi) pistesToutes = false;
            pistePour = (galerieCle, galerieChoisi, plugin.Territoire);
            pisteChoisie = default;
        }
        if (pistes.Count == 0) return null;
        // En route, c'est là qu'on va : le bouton qui arrête reste sous les yeux.
        var p = pistes.FirstOrDefault(x => plugin.Trajet.Vers(x.Endroit))
                ?? pistes.FirstOrDefault(x => Nom(x) == pisteChoisie)
                ?? pistes[0];
        pisteChoisie = Nom(p);
        return p;
    }

    /// <summary>Le geste au pied de la fiche : s'y faire mener, ou voir la
    /// carte.</summary>
    private void GestesDePiste(Piste p, Entree entree, Vector2 ou, Vector2 taille)
    {
        var e = p.Endroit;
        bool clic;
        if (plugin.PeutMener(e))
        {
            var moitie = new Vector2(MathF.Floor((taille.X - 8f * E) * 0.46f), taille.Y);
            // Une vue porte déjà le nom de l'entrée ; ailleurs, c'est elle qu'on
            // va chercher.
            BoutonAller(plugin, "##piste", e, p.Carte, entree.Nom.Length > 0 ? entree.Nom : TitreDePiste(p), ou, moitie);
            var decale = moitie.X + 8f * E;
            clic = Pieces.BoutonFantome("##voir-carte", Mots.OuvrirLaCarte, ou + new Vector2(decale, 0f),
                taille with { X = taille.X - decale }, 13);
        }
        else
        {
            clic = Pieces.BoutonOr("##voir-carte", Mots.GalerieVoirCarte, ou, taille);
        }
        if (!clic) return;
        Lieux.PoserDrapeau(e.Territoire, p.Carte, e.X, e.Z);
        Lieux.Ouvrir(e.Territoire, p.Carte);
    }

    /// <summary>Le nom d'un endroit dans une fiche : le lieu-dit ou la personne ;
    /// une vue et un vent n'ont que leur zone à dire.</summary>
    private static string TitreDePiste(Piste p)
    {
        var e = p.Endroit;
        return e.Genre switch
        {
            Genre.Vue or Genre.Vent => p.Zone,
            Genre.Carte when e.Nom.Length > 0 => e.Autrement ? e.Nom : Mots.DuelContre(e.Nom),
            _ => e.Nom.Length > 0 ? e.Nom : p.Zone,
        };
    }

    private float LesPistes(IReadOnlyList<Piste> pistes, Piste choisie, Vector2 ou, float dedans)
    {
        const float H = 42f;
        var dl = ImGui.GetWindowDrawList();
        var y = ou.Y + 2f * E;
        var combien = pistesToutes || pistes.Count <= PistesMontrees + 1 ? pistes.Count : PistesMontrees;
        foreach (var p in pistes.Take(combien))
        {
            var a = ou with { Y = y };
            var b = new Vector2(ou.X + dedans, y + H * E);
            var id = $"##piste-{p.Endroit.Territoire}-{p.Endroit.Id}";
            var seule = pistes.Count == 1;
            var oui = ReferenceEquals(p, choisie);
            var g = seule ? default : Pieces.Zone(id, a, b - a);
            var chaud = Mouvement.Survol(id + "#survol", g.Dessus);
            Peinture.Plein(dl, a, b, Teintes.Alpha(Teintes.Onglet, oui && !seule ? 0.55f : 0.25f + 0.3f * chaud), Teintes.RondTuile * E);
            Peinture.Contour(dl, a, b, oui && !seule ? Teintes.Bronze : Teintes.Filet, Teintes.RondTuile * E);
            if (g.Clic) pisteChoisie = Nom(p);
            LignePiste(dl, p, a, b);
            y = b.Y + 5f * E;
        }
        if (combien < pistes.Count)
        {
            if (Pieces.Lien("##toutes-les-pistes", Mots.EtAutres(pistes.Count - combien), ou with { Y = y + 1f * E }, Police.Normal(13)))
                pistesToutes = true;
            y += Texte.Hauteur(Police.Normal(13)) + 6f * E;
        }
        // Une vue demande un geste et parfois une heure : on le dit avant d'y être.
        if (choisie.Endroit.Genre == Genre.Vue || choisie.Endroit.Heures.Count > 0)
            y += Texte.Replie(NoteDe(choisie.Endroit, choisie.Ciels), ou with { Y = y + 3f * E }, dedans,
                Teintes.Encre2, Police.Normal(13)) + 9f * E;
        return y;
    }

    private static void LignePiste(ImDrawListPtr dl, Piste p, Vector2 a, Vector2 b)
    {
        var haut = b.Y - a.Y;
        var cote = 26f * E;
        Images.Poser(dl, p.Endroit.Marque, a + new Vector2(6f * E, (haut - cote) * 0.5f), cote);
        var x = a.X + 39f * E;
        var bout = b.X - 8f * E;
        var p1 = Police.Demi(13);
        var p2 = Police.Normal(12);
        var h1 = Texte.Hauteur(p1);
        var y = a.Y + (haut - h1 - Texte.Hauteur(p2) + 3f * E) * 0.5f;
        var titre = TitreDePiste(p);
        var loin = p.Metres is { } m ? Metres(m) : string.Empty;
        var temps = TempsDe(p.Moment, p.Bascule);
        Texte.Court(titre, new Vector2(x, y), bout - x, Teintes.Encre, p1);
        // À droite, ce qui décide : le temps qui reste ou l'attente ; sinon la
        // distance.
        var dit = temps.Length > 0 ? temps : loin;
        var l = dit.Length == 0 ? 0f
            : Texte.ADroite(dit, new Vector2(bout, y + h1 - 3f * E), p.Moment == Moment.Bref ? Teintes.Alerte : Teintes.Encre2, p2) + 8f * E;
        var dessous = titre == p.Zone ? p.Endroit.Genre == Genre.Vue ? Mots.VueUne : p.Endroit.Genre == Genre.Vent ? Mots.VentUn : string.Empty : p.Zone;
        Texte.Court(dessous, new Vector2(x, y + h1 - 3f * E), bout - l - x, Teintes.Discret, p2);
    }

    /// <summary>Vrai quand une source ne dit que le nom des endroits déjà listés :
    /// « Martelterre, Roncenoire ». Comparée dans les deux langues, car le jeu et
    /// le plugin n'ont pas toujours la même.</summary>
    private static bool DejaDite(Source src, IReadOnlyList<Piste> pistes)
    {
        if (pistes.Count == 0 || src.Genre is not ("Fishing" or "Spearfishing" or "Gathering" or "Sightseeing" or "AetherCurrent" or "NPC"))
            return false;
        return Tous(src.Fr) || Tous(src.En);

        bool Tous(string t) => t.Length > 0 && t.Split(", ").All(n => pistes.Any(p =>
            n.Equals(p.Endroit.Nom, StringComparison.OrdinalIgnoreCase) || n.Equals(p.Zone, StringComparison.OrdinalIgnoreCase)));
    }
}
