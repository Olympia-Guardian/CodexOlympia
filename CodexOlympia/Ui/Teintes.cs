using System.Numerics;

namespace CodexOlympia.Ui;

/// <summary>
/// Les couleurs de l'interface (PLG-R41) : le fond sombre du jeu, le bronze de
/// ses cadres, et rien d'autre qui brille.
///
/// Le bronze habille ce qui agit et ce qui est choisi. Le vert dit « c'est
/// fini », le rouge dit « ça ne va pas durer ». Aucune couleur ne porte seule
/// une information : un mot, une coche ou un nombre l'accompagne (PLG-R43).
/// </summary>
internal static class Teintes
{
    private static Vector4 Hex(uint rvb, float a = 1f) => new(
        ((rvb >> 16) & 0xFF) / 255f,
        ((rvb >> 8) & 0xFF) / 255f,
        (rvb & 0xFF) / 255f,
        a);

    /// <summary>Le fond des bandeaux : barre de titre, rail, en-têtes.</summary>
    public static readonly Vector4 Bandeau = Hex(0x2A2A29);
    public static readonly Vector4 Fond = Hex(0x222222);
    /// <summary>Le creux : ce qui se pose sur le fond, cartes et champs.</summary>
    public static readonly Vector4 Puits = Hex(0x1B1B1B);
    /// <summary>La piste d'une jauge ou d'un interrupteur éteint.</summary>
    public static readonly Vector4 Piste = Hex(0x0F0F0F);
    /// <summary>Le voile posé sur une image pour qu'on lise par-dessus.</summary>
    public static readonly Vector4 Voile = Hex(0x161616);

    public static readonly Vector4 Encre = Hex(0xF0EEEA);
    public static readonly Vector4 Encre2 = Hex(0xC9C5BD);
    public static readonly Vector4 Discret = Hex(0xA8A39A);

    public static readonly Vector4 Bronze = Hex(0x9C7443);
    public static readonly Vector4 BronzeHaut = Hex(0xCFA56A);
    public static readonly Vector4 BronzeBas = Hex(0x553D22);
    public static readonly Vector4 Filet = Hex(0xCFA56A, 0.22f);

    /// <summary>Le fond de ce qui est choisi, et l'encre qui va dessus.</summary>
    public static readonly Vector4 Onglet = Hex(0x46423B);
    public static readonly Vector4 SurOnglet = Hex(0xFFF8EA);
    /// <summary>L'encre posée sur le bronze ou sur le vert.</summary>
    public static readonly Vector4 SurBronze = Hex(0x0E0E0E);

    public static readonly Vector4 Bien = Hex(0x8FC46A);
    public static readonly Vector4 Alerte = Hex(0xE0775E);

    /// <summary>La teinte qui passe la carte du jeu, bleue, au parchemin
    /// sombre : elle se multiplie avec l'image.</summary>
    public static readonly Vector4 Carte = Hex(0x92805F);

    public const float RondFenetre = 6f;
    public const float RondBloc = 5f;
    public const float RondTuile = 4f;

    public static Vector4 Alpha(Vector4 c, float a) => c with { W = a };

    /// <summary>La même couleur, plus effacée, sans perdre la transparence
    /// qu'elle avait déjà.</summary>
    public static Vector4 Attenuer(Vector4 c, float part) => c with { W = c.W * part };

    public static Vector4 Eclaircir(Vector4 c, float t) => Vector4.Lerp(c, Vector4.One, t) with { W = c.W };

    /// <summary>La couleur d'un avancement : fini en vert, sinon le
    /// bronze.</summary>
    public static Vector4 Avancement(int fait, int total) => total > 0 && fait >= total ? Bien : Bronze;
}
