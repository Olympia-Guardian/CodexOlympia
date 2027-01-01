namespace CodexOlympia;

/// <summary>Les textes de la tournée, des courses et des succès à
/// compteur.</summary>
public static partial class Mots
{
    public static string PageTournee => D("Tournée", "Route");

    // ------------------------------------------------------------ le choix

    public static string JAi => D("J'ai", "I have");
    public static string JeCherchePar => D("Je cherche par", "Search by");
    public static string ParExtension => D("Extension", "Expansion");
    public static string ParMetier => D("Métier", "Job");
    public static string LesSucces => D("Succès", "Achievements");
    public static string ParSucces => D("Succès", "Achievement");

    /// <summary>Une durée en minutes, comme on la dit : « 30 min », « 2 h »,
    /// « 1 h 55 ».</summary>
    public static string Temps(int minutes) =>
        minutes < 60 ? $"{minutes} min"
        : minutes % 60 == 0 ? $"{minutes / 60} h"
        : $"{minutes / 60} h {minutes % 60:00}";

    public static string ATrouver(int n) => n == 0 ? ToutEstFait : D($"{Nb(n)} à trouver", $"{Nb(n)} to find");
    public static string NRecettes(int n) => n == 1 ? D("1 recette", "1 recipe") : D($"{Nb(n)} recettes", $"{Nb(n)} recipes");
    public static string NSucces(int n) => n == 1 ? D("1 succès", "1 achievement") : D($"{Nb(n)} succès", $"{Nb(n)} achievements");
    public static string ToutEstFait => D("Tout est fait", "All done");
    public static string PasLu => D("Pas encore lu", "Not read yet");

    public static bool EstUnMetier(string cle) => cle is "mining" or "botany" or "fish" || Tables.CarnetDArtisanat(cle);

    public static string NomMetier(string cle) => cle switch
    {
        "carpenter" => D("Menuisier", "Carpenter"),
        "blacksmith" => D("Forgeron", "Blacksmith"),
        "armorer" => D("Armurier", "Armorer"),
        "goldsmith" => D("Orfèvre", "Goldsmith"),
        "leatherworker" => D("Tanneur", "Leatherworker"),
        "weaver" => D("Couturier", "Weaver"),
        "alchemist" => D("Alchimiste", "Alchemist"),
        "culinarian" => D("Cuisinier", "Culinarian"),
        "mining" => Mineur,
        "botany" => Botaniste,
        _ => D("Pêcheur", "Fisher"),
    };

    public static string EnTemps(string quoi, int minutes) => D($"{quoi} en {Temps(minutes)}", $"{quoi} in {Temps(minutes)}");
    public static string CoursesDe(string cle) => D($"Courses de {NomMetier(cle).ToLower()}", $"{NomMetier(cle)} shopping");
    public static string SuccesDe(string cle) => D($"Succès de {NomMetier(cle).ToLower()}", $"{NomMetier(cle)} achievements");
    public static string BilanTournee(Tournee t, int total) => D(
        $"{Combien(t, total)} : {NArrets(t.Arrets.Count)} dans {NZones(t.Zones)}, environ {Temps(t.Minutes)}",
        $"{Combien(t, total)}: {NArrets(t.Arrets.Count)} in {NZones(t.Zones)}, about {Temps(t.Minutes)}");

    /// <summary>Ce qui est sûr d'abord, et à part ce qui ne mord pas à toute
    /// heure.</summary>
    private static string Combien(Tournee t, int total) => (t.Total, t.SousCondition) switch
    {
        (var n, 0) => D($"Jusqu'à {Nb(n)} sur {Nb(total)}", $"Up to {Nb(n)} of {Nb(total)}"),
        (0, var c) => D($"{SousCondition(c)}, sur {Nb(total)}", $"{SousCondition(c)}, of {Nb(total)}"),
        var (n, c) => D($"Jusqu'à {Nb(n)} sur {Nb(total)}, et {SousCondition(c)}", $"Up to {Nb(n)} of {Nb(total)}, and {SousCondition(c)}"),
    };

    public static string SousCondition(int n) => D($"{Nb(n)} sous condition", $"{Nb(n)} conditional");

    /// <summary>« 7 poissons et 2 sous condition » : ce qu'une tournée
    /// donne.</summary>
    private static string Butin(int surs, int sousCondition, Genre? genre) =>
        sousCondition == 0 ? NPrises(surs, genre)
        : surs == 0 ? SousCondition(sousCondition)
        : D($"{NPrises(surs, genre)} et {SousCondition(sousCondition)}", $"{NPrises(surs, genre)} and {SousCondition(sousCondition)}");

    /// <summary>Ce qu'un arrêt donne à coup sûr, ou à défaut ce qu'il a sous
    /// condition.</summary>
    public static string Butin(Arret a) => a.Prises.Count(c => c.Sure) is > 0 and var n
        ? NPrises(n, a.Endroit.Genre)
        : SousCondition(a.Prises.Count);

    /// <summary>Ce qu'il faut pour qu'un poisson morde.</summary>
    public static string ConditionDe(Condition c) =>
        c.HasFlag(Condition.Gros) ? D("Gros poisson", "Big fish")
        : c.HasFlag(Condition.Heure | Condition.Meteo) ? D("Heure et météo", "Time and weather")
        : c.HasFlag(Condition.Heure) ? D("Selon l'heure", "Time of day")
        : c.HasFlag(Condition.Meteo) ? D("Selon la météo", "Weather")
        : D("Sous condition", "Conditional");

    /// <summary>Le nom d'une prise, et dessous ce qu'elle demande.</summary>
    public static string NomEtCondition(Chose c) => c.Sure ? c.Nom : $"{c.Nom}\n{ConditionDe(c.Condition)}";
    public static string BilanCourses(int n) => n == 1
        ? D("Tout ce qu'il faut pour ta recette", "Everything your recipe needs")
        : D($"Tout ce qu'il faut pour tes {Nb(n)} recettes", $"Everything your {Nb(n)} recipes need");
    public static string BilanSucces(int n) => D($"{Nb(n)} à compteur, par tranche de niveaux", $"{Nb(n)} with a counter, by level range");
    public static string RienDePlusIci => D("Il ne te manque plus rien ici", "You have everything here");
    public static string RienDansCeTemps => D("Rien ne tient dans ce temps", "Nothing fits in that time");

    public static string NArrets(int n) => n == 1 ? D("1 arrêt", "1 stop") : D($"{Nb(n)} arrêts", $"{Nb(n)} stops");
    public static string NZones(int n) => n == 1 ? D("1 zone", "1 zone") : D($"{Nb(n)} zones", $"{Nb(n)} zones");

    public static string VoirLaTournee => D("Voir la tournée", "View route");
    public static string VoirLesCourses => D("Voir les courses", "View shopping list");
    public static string VoirLesSucces => D("Voir les succès", "View achievements");

    // ------------------------------------------------- prête, puis en route

    public static string RevenirAuxCourses => D("Revenir aux courses", "Back to shopping");
    public static string RevenirAuxSucces => D("Revenir aux succès", "Back to achievements");
    public static string ChangerDeTournee => D("Changer de tournée", "Change route");
    public static string Partir => D("Partir", "Start");
    public static string Retirer => D("Retirer", "Remove");

    /// <summary>« 7 poissons », « 3 objets » : ce qu'un arrêt donne, selon ce
    /// qu'on y fait. <paramref name="genre"/> : rien quand la tournée
    /// mêle.</summary>
    public static string NPrises(int n, Genre? genre) => genre switch
    {
        Genre.Peche => n == 1 ? D("1 poisson", "1 fish") : D($"{Nb(n)} poissons", $"{Nb(n)} fish"),
        Genre.Carte => n == 1 ? D("1 carte", "1 card") : D($"{Nb(n)} cartes", $"{Nb(n)} cards"),
        Genre.Recolte => n == 1 ? D("1 objet", "1 item") : D($"{Nb(n)} objets", $"{Nb(n)} items"),
        _ => n == 1 ? D("1 chose", "1 thing") : D($"{Nb(n)} choses", $"{Nb(n)} things"),
    };

    public static string ResumeTournee(Tournee t, Genre? genre) => D(
        $"{NArrets(t.Arrets.Count)}, {(t.Total > 0 ? "jusqu'à " : "")}{Butin(t.Total, t.SousCondition, genre)}, environ {Temps(t.Minutes)}",
        $"{NArrets(t.Arrets.Count)}, {(t.Total > 0 ? "up to " : "")}{Butin(t.Total, t.SousCondition, genre)}, about {Temps(t.Minutes)}");

    /// <summary>Ce qui est pris. Un poisson sous condition qui a mordu s'ajoute,
    /// et ceux qui n'ont pas mordu ne manquent pas.</summary>
    public static string PrisesSur(Tournee t, Genre? genre)
    {
        var (surs, autres) = (t.Pris(true), t.Pris(false));
        if (t.Total == 0) return D($"{Nb(autres)} sur {SousCondition(t.SousCondition)}", $"{Nb(autres)} of {SousCondition(t.SousCondition)}");
        var mot = D($"{NPrises(surs, genre)} sur {Nb(t.Total)}", $"{NPrises(surs, genre)} of {Nb(t.Total)}");
        return autres == 0 ? mot : D($"{mot}, et {SousCondition(autres)}", $"{mot}, and {SousCondition(autres)}");
    }

    public static string Niveau(int n) => n == 0 ? string.Empty : D($"Niveau {n}", $"Level {n}");

    public static string ArretN(int n, int total) => D($"Tournée, arrêt {n} sur {total}", $"Route, stop {n} of {total}");
    public static string BarreTournee(int n, int total) => D($"Codex : arrêt {n} sur {total}", $"Codex: stop {n} of {total}");
    public static string NSur(int n, int total) => D($"{Nb(n)} sur {Nb(total)}", $"{Nb(n)} of {Nb(total)}");
    public static string ArreterLaTournee => D("Arrêter la tournée", "End route");
    public static string EncoreMot => D("Encore", "Left");
    public static string EncoreTemps(double secondes) => D($"encore {TempsRond(secondes)}", $"{TempsRond(secondes)} left");

    /// <summary>Un temps qui reste, à la minute : il s'agit d'une
    /// estimation.</summary>
    public static string TempsRond(double secondes) => Temps(Math.Max(1, (int)Math.Ceiling(secondes / 60)));

    public static string ArretSuivant => D("Arrêt suivant", "Next stop");
    public static string Finir => D("Finir", "Finish");
    public static string TourneeFinie => D("Tournée finie", "Route complete");
    public static string EnRefaireUne => D("En refaire une", "Plan another");
    public static string EnRouteArret(int n, int total) => D($"En route, arrêt {n} sur {total}", $"On the way, stop {n} of {total}");
    public static string ArretSeul(int n, int total) => D($"Arrêt {n} sur {total}", $"Stop {n} of {total}");
    public static string EnsuiteN(string quoi) => quoi.Length == 0 ? D("Ensuite", "Next") : D($"Ensuite, {quoi}", $"Next, {quoi}");
    public static string ObtenuReste(int n) => D($"Obtenu, plus que {Nb(n)} ici", $"Got it, {Nb(n)} left here");
    public static string ObtenuFini(int sousCondition) => sousCondition == 0
        ? D("Obtenu, tout est pris ici", "Got it, nothing left here")
        : D($"Obtenu, plus que {SousCondition(sousCondition)} ici", $"Got it, {SousCondition(sousCondition)} left here");

    // --------------------------------------------------------- les courses

    public static string LesCourses => D("Courses", "Shopping");
    public static string Tous => D("Tous", "All");
    public static string ToutesLesExtensions => D("Toutes les extensions", "All expansions");
    public static string ToutFabriquer => D("Tout fabriquer", "Craft everything");
    public static string AcheterLesComposants => D("Acheter les composants", "Buy components");
    public static string ChezLesMarchands => D("Chez les marchands", "At the merchants");
    public static string Gils(double n) => D($"{Nb((int)Math.Round(n))} gils", $"{Nb((int)Math.Round(n))} gil");
    public static string GilsPiece(uint n) => D($"{Nb((int)n)} gils pièce", $"{Nb((int)n)} gil each");

    public static string NomRayon(Provenance p) => p switch
    {
        Provenance.Marchand => D("Marchands", "Merchants"),
        Provenance.Comptoir => D("Comptoir", "Market"),
        Provenance.Recolte => D("À récolter", "To gather"),
        _ => D("Cristaux", "Crystals"),
    };

    public static string TitreRayon(Provenance p) => p == Provenance.Comptoir ? D("Comptoir de vente", "Market board") : NomRayon(p);
    public static string IngredientsPour(int n, int recettes) => D(
        $"{Nb(n)} {(n == 1 ? "ingrédient" : "ingrédients")} pour {NRecettes(recettes)}",
        $"{Nb(n)} {(n == 1 ? "ingredient" : "ingredients")} for {NRecettes(recettes)}");
    public static string CopierLaListe => D("Copier la liste", "Copy list");
    public static string Copiee => D("Copiée", "Copied");
    public static string EnFaireUneTournee => D("En faire une tournée", "Plan a route");
    public static string DansTesSacs(int n) => n == 0 ? D("Aucun dans tes sacs", "None in your bags") : D($"{Nb(n)} dans tes sacs", $"{Nb(n)} in your bags");
    public static string Fois(int n) => $"× {Nb(n)}";
    public static string Pret => D("Prêt", "Ready");
    public static string RienAAcheter => D("Aucune recette ne te manque ici.", "You are not missing any recipe here.");
    public static string CoursesPasPretes => D("Un instant, je fais ta liste.", "One moment, writing your list.");

    // ---------------------------------------------------------- les succès

    /// <summary>Un nombre de ce que le succès d'un métier compte.</summary>
    public static string NUnites(string cle, int n) => Nb(n) + " " + cle switch
    {
        "fish" => n == 1 ? D("pêche", "catch") : D("pêches", "catches"),
        "mining" or "botany" => n == 1 ? D("récolte", "gathering") : D("récoltes", "gatherings"),
        _ => n == 1 ? D("synthèse", "synthesis") : D("synthèses", "syntheses"),
    };

    public static string Sur(int n, int total) => $"{Nb(n)} / {Nb(total)}";

    public static string CeQuiReste(Compteur c, int n, bool connu) => connu
        ? D($"Encore {NUnites(c.Cle, n)}, niveau {c.De} à {c.A}", $"{NUnites(c.Cle, n)} left, level {c.De} to {c.A}")
        : D($"{NUnites(c.Cle, n)}, niveau {c.De} à {c.A}", $"{NUnites(c.Cle, n)}, level {c.De} to {c.A}");

    public static string LeMoinsCher => D("Le moins cher à refaire", "Cheapest to repeat");
    public static string NiveauCourt(int n) => D($"Niv. {n}", $"Lv. {n}");
    public static string NiveauCourtManque(int n) => D($"Niv. {n}, te manque", $"Lv. {n}, missing");
    public static string AFabriquer => D("À fabriquer", "To craft");
    public static string NARecolter(int n) => D($"{Nb(n)} à récolter", $"{Nb(n)} to gather");
    public static string NAuComptoir(int n) => D($"{Nb(n)} au comptoir", $"{Nb(n)} at the market");
    public static string LaSynthese(double gils, int marchands, string chez)
    {
        var prix = gils == Math.Floor(gils) ? Gils(gils) : D($"{gils:0.0} gils".Replace('.', ','), $"{gils:0.0} gil");
        var ou = marchands switch
        {
            0 => string.Empty,
            1 => D($", chez {chez}", $", at {chez}"),
            _ => D($", chez {marchands} marchands", $", at {marchands} merchants"),
        };
        return D($"{prix} la synthèse{ou}", $"{prix} per synthesis{ou}");
    }
    public static string NTeManquent(int n) => n == 1
        ? D("1 recette te manque", "1 recipe missing")
        : D($"{Nb(n)} recettes te manquent", $"{Nb(n)} recipes missing");
    public static string UneSyntheseChacune(int n) => n == 1 ? D("Une synthèse", "One synthesis") : D("Une synthèse chacune", "One synthesis each");
    public static string ZonesPossibles(int n) => n == 1 ? D("1 zone possible", "1 possible zone") : D($"{Nb(n)} zones possibles", $"{Nb(n)} possible zones");
    public static string Points(int n, int de, int a)
    {
        var points = n == 1 ? D("1 point", "1 spot") : D($"{Nb(n)} points", $"{Nb(n)} spots");
        return de == a ? D($"{points}, niv. {de}", $"{points}, lv. {de}") : D($"{points}, niv. {de} à {a}", $"{points}, lv. {de} to {a}");
    }
    public static string AucunSucces => D("Tous les succès de ce métier sont faits.", "Every achievement of this job is done.");
}
