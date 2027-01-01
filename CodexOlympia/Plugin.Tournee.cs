using Dalamud.Game.Inventory;
using Dalamud.Interface.ImGuiNotification;

namespace CodexOlympia;

/// <summary>
/// La tournée (PLG-R96, PLG-R97) : ce que le joueur peut ramasser dans le temps
/// qu'il a, puis l'arrêt où il en est.
///
/// Rien ne part sans un clic : « Partir », « Arrêt suivant » et « Y aller »
/// demandent le trajet, et rien d'autre. Ce qui est obtenu se lit dans le jeu,
/// comme pour la galerie ; la tournée ne s'écrit pas et n'envoie rien. Seul le
/// temps de chaque arrêt se retient (PLG-R100).
/// </summary>
public sealed partial class Plugin
{
    /// <summary>Les recettes et les courses.</summary>
    public Atelier Atelier { get; }

    /// <summary>Les succès à compteur des métiers.</summary>
    public Compteurs Compteurs { get; }

    /// <summary>Les trois récolteurs, dans l'ordre du jeu.</summary>
    public static readonly IReadOnlyList<string> Recolteurs = ["mining", "botany", "fish"];

    /// <summary>La clé d'un objet qu'une liste de courses demande : il se compte
    /// dans les sacs, pas dans un carnet.</summary>
    private const string CleObjet = "objet";

    private Tournee? tournee;

    /// <summary>La tournée en route de ce personnage, ou rien.</summary>
    public Tournee? EnTournee => tournee is { } t && t.Perso != 0 && t.Perso == ContentId ? t : null;

    /// <summary>Ce qui compte les secondes d'une tournée.</summary>
    public double Instant => chrono.Elapsed.TotalSeconds;

    // ------------------------------------------------------ ce qui manque

    /// <summary>Tout ce qui manque et qui a un lieu où l'on va à pied, et le
    /// total de chaque extension.</summary>
    private sealed record Manques(
        Dictionary<Prise, Chose> Choses, List<(Destination Zone, IReadOnlyList<Endroit> Endroits)> Zones, int[] ParExtension);

    private const double RegardDesManques = 5;
    private Manques? manques;
    private double manquesA = double.MinValue;
    private readonly Dictionary<string, List<uint>?> manquantes = new();

    /// <summary>Change quand ce qui manque change : ce qui en découle se
    /// recalcule alors.</summary>
    public int VersionDesManques { get; private set; }

    /// <summary>Bâtit ce dont la tournée a besoin. Vrai quand tout est
    /// là.</summary>
    public bool TourneePrete()
    {
        Alentours.Assurer();
        Compteurs.Assurer();
        if (Catalogue is not { Pret: true }) return false;
        Atelier.Assurer(Carnet);
        return Alentours.Pret && Compteurs.Pret && Atelier.Pret;
    }

    private Dictionary<string, HashSet<uint>> Carnet() =>
        Atelier.Metiers.ToDictionary(c => c, c => Tables.TryGetValue(c, out var l) ? l.Select(x => x.Id).ToHashSet() : []);

    private Manques? Manquants()
    {
        var instant = Instant;
        if (instant - manquesA < RegardDesManques) return manques;
        manquesA = instant;
        manquantes.Clear();
        succesLus = false;
        var avant = manques;
        var neuf = LireLesManques();
        if (avant is null || neuf is null || avant.Choses.Count != neuf.Choses.Count || !neuf.Choses.Keys.All(avant.Choses.ContainsKey))
            VersionDesManques++;
        return manques = neuf;
    }

    private Manques? LireLesManques()
    {
        if (ContentId == 0 || Catalogue is not { Pret: true } cat || !Alentours.Pret) return null;
        var zones = Alentours.Destinations.Where(d => Lieux.AccessibleAPied(d.Territoire))
            .Select(d => (d, Alentours.Dans(d.Territoire))).ToList();
        var choses = Manquent(cat, [.. zones.SelectMany(z => z.Item2)]);
        foreach (var p in choses.Keys.Where(p => !Photo.SeMarque(p.Cle, p.Id)).ToList()) choses.Remove(p);
        var par = new int[Garde.Extensions.Length];
        foreach (var g in zones.GroupBy(z => z.d.Extension))
            if (g.Key >= 0 && g.Key < par.Length)
                par[g.Key] = g.SelectMany(z => z.Item2).SelectMany(e => e.Prises).Where(choses.ContainsKey).Distinct().Count();
        return new Manques(choses, zones, par);
    }

    /// <summary>Combien de choses restent à trouver dans une extension.</summary>
    public int ATrouver(int extension) =>
        Manquants() is { } m && extension >= 0 && extension < m.ParExtension.Length ? m.ParExtension[extension] : 0;

    /// <summary>Ce qui manque au carnet d'un métier, ou rien tant que le jeu ne
    /// l'a pas dit : ni lu, ni jamais envoyé.</summary>
    public IReadOnlyList<uint>? ManquantesDe(string cle)
    {
        Manquants();
        if (manquantes.TryGetValue(cle, out var deja)) return deja;
        List<uint>? sortie = null;
        if (Catalogue is { Pret: true } cat && cat.Ids.TryGetValue(cle, out var ids) && Tables.TryGetValue(cle, out var table)
            && Possedees(cle, table) is { } miennes)
        {
            var connues = ids.ToHashSet();
            sortie = [.. table.Where(x => connues.Contains(x.Id) && !miennes.Contains(x.Id) && Photo.SeMarque(cle, x.Id)
                                          && !cat.Inobtenable(cle, x.Id)).Select(x => x.Id)];
        }
        return manquantes[cle] = sortie;
    }

    /// <summary>Ce que le joueur possède d'une collection : ce que le jeu répond,
    /// sinon la dernière lecture, sinon ce qui est déjà parti d'ici. Rien quand
    /// aucun des trois ne sait.</summary>
    private HashSet<uint>? Possedees(string cle, IReadOnlyList<Entree> entrees)
    {
        try
        {
            if (Photo.Possedes(cle, entrees, Catalogue, donnees, deblocages) is { } dit) return dit;
        }
        catch (Exception e)
        {
            journal.Debug("possession de {0} illisible : {1}", cle, e.Message);
        }
        if (Releves.FirstOrDefault(r => r.Cle == cle) is { Empeche: null } lu) return [.. lu.Trouves];
        return Reglages.Envoyes.TryGetValue(ContentId, out var envoyes) && envoyes.TryGetValue(cle, out var l) ? [.. l] : null;
    }

    /// <summary>L'extension d'une recette : celle du patch qui l'a
    /// apportée, ou rien quand le catalogue ne le dit pas.</summary>
    public int? ExtensionDe(string cle, uint id) =>
        Garde.ExtensionDe(Catalogue?.Detail(cle, id)?.Patch) is { } majeur ? majeur - 2 : null;

    // ------------------------------------------------------------ préparer

    /// <summary>La tournée qui répond à une demande, ou rien quand il n'y a rien
    /// à trouver. <paramref name="aRecolter"/> : les matières d'une liste de
    /// courses.</summary>
    public Tournee? Preparer(Visee pour, int minutes, IReadOnlyList<Article>? aRecolter = null)
    {
        if (!TourneePrete() || Manquants() is not { } m) return null;
        List<Candidat> choisis;
        switch (pour.Cible)
        {
            case Cible.Succes:
                // On y revient autant de fois qu'il faut : pas de durée, les
                // points de la zone à la suite.
                const int Points = 8;
                if (Compteurs.Tous.FirstOrDefault(c => c.Id == pour.Numero) is not { } compteur) return null;
                choisis = [.. PointsDe(compteur).Where(e => e.Territoire == pour.Zone).Take(Points).Select(e => new Candidat(e, []))];
                return choisis.Count == 0 ? null : new Tournee(pour, 0, Itineraire.Ranger(choisis, Alentours, Territoire, Reglages.Rythme));
            case Cible.Courses:
                besoins = (aRecolter ?? []).ToDictionary(a => a.Matiere.Id, a => a.Nombre);
                choisis = Itineraire.Choisir(PourRecolter(m, aRecolter ?? [], minutes), minutes, Reglages.Rythme);
                break;
            default:
                choisis = Itineraire.Choisir(PourTrouver(m, pour, minutes), minutes, Reglages.Rythme);
                break;
        }
        return choisis.Count == 0 ? null : new Tournee(pour, minutes, Itineraire.Ranger(choisis, Alentours, Territoire, Reglages.Rythme));
    }

    /// <summary>La même tournée sans un de ses arrêts. Ce qu'il donnait et qu'un
    /// autre donne aussi passe à cet autre ; aucun nouvel arrêt ne prend sa
    /// place.</summary>
    public Tournee? Retirer(Tournee t, Arret arret)
    {
        var restent = t.Arrets.Where(a => !ReferenceEquals(a, arret)).Select(a => (a.Endroit, Reste: a.Prises.ToList())).ToList();
        foreach (var c in arret.Prises)
            restent.FirstOrDefault(a => a.Endroit.Prises.Contains(new Prise(c.Cle, c.Id))).Reste?.Add(c);
        if (restent.Count == 0) return null;
        return new Tournee(t.Pour, t.Duree,
            Itineraire.Ranger([.. restent.Select(a => new Candidat(a.Endroit, a.Reste))], Alentours, Territoire, Reglages.Rythme));
    }

    private List<Candidat> PourTrouver(Manques m, Visee pour, int minutes)
    {
        var sortie = new List<Candidat>();
        foreach (var (zone, endroits) in m.Zones)
        {
            if (pour.Cible == Cible.Extension && zone.Extension != pour.Extension) continue;
            foreach (var e in endroits)
            {
                var reste = new List<Chose>();
                foreach (var p in e.Prises)
                    if ((pour.Cible != Cible.Metier || p.Cle == pour.Cle) && m.Choses.TryGetValue(p, out var chose)
                        && !reste.Contains(chose))
                        reste.Add(chose);
                if (reste.Count > 0 && AttenteDe(e, minutes) is { } attente) sortie.Add(new Candidat(e, reste, attente));
            }
        }
        return sortie;
    }

    private List<Candidat> PourRecolter(Manques m, IReadOnlyList<Article> articles, int minutes)
    {
        var par = new Dictionary<Prise, Chose>();
        foreach (var a in articles)
            foreach (var cle in new[] { "mining", "botany" })
                if (a.Matiere.Recolte != 0)
                    par[new Prise(cle, a.Matiere.Recolte)] = new Chose(CleObjet, a.Matiere.Id, a.Matiere.Nom, a.Matiere.Icone);
        var sortie = new List<Candidat>();
        foreach (var (_, endroits) in m.Zones)
            foreach (var e in endroits)
            {
                if (e.Genre != Genre.Recolte) continue;
                var reste = e.Prises.Distinct().Where(par.ContainsKey).Select(p => par[p]).Distinct().ToList();
                if (reste.Count > 0 && AttenteDe(e, minutes) is { } attente) sortie.Add(new Candidat(e, reste, attente));
            }
        return sortie;
    }

    /// <summary>Faux quand l'endroit est là à toute heure, vrai quand il a la
    /// sienne, et rien quand elle ne viendra pas dans le temps donné : ce n'est
    /// alors pas un arrêt.</summary>
    private bool? AttenteDe(Endroit e, int minutes)
    {
        var (moment, bascule) = MomentDe(e);
        return moment switch
        {
            Moment.Toujours => false,
            Moment.Bref => true,
            _ => bascule > 0 && bascule - Maintenant < minutes * 60 ? true : null,
        };
    }

    /// <summary>Si un endroit se fait à cet instant, et quand cela
    /// change.</summary>
    public (Moment Moment, double Bascule) MomentDe(Endroit e)
    {
        var noms = e.Genre == Genre.Vue && Catalogue is { } cat && cat.Ciels.TryGetValue(e.Prises[0].Id, out var c) ? c : [];
        if (e.Heures.Count == 0 && noms.Length == 0) return (Moment.Toujours, 0);
        if (Alentours.ZoneDe(e.Territoire, 0) is not { } zone) return (Moment.PlusTard, 0);
        var juste = PrevisionJuste();
        var ciel = e.Territoire == Territoire ? CielDuJeu() : juste ? Alentours.Ciel(zone.Ciel, Maintenant) : 0;
        return Quand(e, noms, zone, Maintenant, ciel, juste && ciel != 0);
    }

    // ------------------------------------------------- les succès à compteur

    /// <summary>Les succès à compteur d'un métier que le joueur n'a pas.</summary>
    public IReadOnlyList<Compteur> CompteursDe(string cle)
    {
        Manquants();
        if (!succesLus)
        {
            succesLus = true;
            succesAcquis = Tables.TryGetValue("achievements", out var table) ? Possedees("achievements", table) ?? [] : [];
        }
        // Le jeu peut dire un compte plein avant de dire le succès obtenu, et la
        // liste des succès ne se lit pas toujours.
        return [.. Compteurs.Tous.Where(c => c.Cle == cle && !succesAcquis.Contains(c.Id)
                                             && Compteurs.De(c.Id) is not { Plein: true })];
    }

    private bool succesLus;
    private HashSet<uint> succesAcquis = [];

    /// <summary>Les points où un succès avance, toute la journée et dans une zone
    /// où l'on va à pied.</summary>
    public IEnumerable<Endroit> PointsDe(Compteur c)
    {
        // Les points de ce niveau posés dans une autre extension, et ceux dont
        // rien n'est au carnet, ne servent qu'à une livraison ou à une quête :
        // qui ne l'a pas ne les voit pas.
        var extension = Math.Max(0, (c.De - 1) / 10 - 4);
        var connus = Tables.TryGetValue(c.Cle, out var table) ? table.Select(x => x.Id).ToHashSet() : [];
        return Alentours.Destinations
            .Where(d => d.Extension == extension && Lieux.AccessibleAPied(d.Territoire))
            .SelectMany(d => Alentours.Dans(d.Territoire))
            .Where(e => e.Heures.Count == 0 && c.Compte(e, Compteurs.RegionDe(e.Territoire))
                        && e.Prises.Any(p => p.Cle == c.Cle && connus.Contains(p.Id)));
    }

    /// <summary>Le succès à compteur qu'un arrêt fait avancer, ou rien.</summary>
    public Compteur? CompteurDe(Tournee t, Arret a)
    {
        if (t.Pour.Cible == Cible.Succes) return Compteurs.Tous.FirstOrDefault(c => c.Id == t.Pour.Numero);
        var cle = Compteur.CleDe(a.Endroit);
        if (cle.Length == 0 || a.Endroit.Niveau == 0) return null;
        var region = Compteurs.RegionDe(a.Endroit.Territoire);
        return CompteursDe(cle).FirstOrDefault(c => c.Compte(a.Endroit, region));
    }

    // ------------------------------------------------------------ les sacs

    private Dictionary<uint, int> sacsLus = [];
    private double sacsLusA = double.MinValue;

    /// <summary>Change quand le contenu des sacs change.</summary>
    public int VersionDesSacs { get; private set; }

    /// <summary>Ce que le joueur a sur lui, par objet, toutes qualités
    /// confondues, cristaux compris.</summary>
    public IReadOnlyDictionary<uint, int> Sacs()
    {
        var instant = Instant;
        if (instant - sacsLusA < 1) return sacsLus;
        sacsLusA = instant;
        var neufs = new Dictionary<uint, int>();
        foreach (var ou in SacsDuJoueur.Append(GameInventoryType.Crystals))
            foreach (var objet in sacs.GetInventoryItems(ou))
            {
                if (objet.ItemId == 0) continue;
                var id = SansQualite(objet.ItemId);
                neufs[id] = neufs.GetValueOrDefault(id) + objet.Quantity;
            }
        if (neufs.Count == sacsLus.Count && neufs.All(x => sacsLus.TryGetValue(x.Key, out var n) && n == x.Value)) return sacsLus;
        VersionDesSacs++;
        return sacsLus = neufs;
    }

    private Dictionary<uint, int> besoins = [];

    // ------------------------------------------------------------- en route

    /// <summary>Part pour une tournée, et se fait mener au premier
    /// arrêt.</summary>
    public void Partir(Tournee t)
    {
        if (ContentId == 0 || t.Arrets.Count == 0) return;
        t.Perso = ContentId;
        t.Rang = 0;
        t.PanneauFerme = false;
        t.Obtenues.Clear();
        Entamer(t);
        tournee = t;
        prochainRegardTournee = 0;
        Mener(t.Arrets[0]);
    }

    /// <summary>Passe à l'arrêt suivant, et s'y fait mener. Après le dernier, la
    /// tournée est finie.</summary>
    public void ArretSuivant()
    {
        if (EnTournee is not { Finie: false } t) return;
        RetenirLeTemps(t, t.EnCours!);
        t.Rang++;
        Entamer(t);
        if (t.EnCours is { } a) Mener(a);
        else ArreterLeTrajet(t);
    }

    /// <summary>Un arrêt commence maintenant, parfois dans la zone où l'on est
    /// déjà.</summary>
    private void Entamer(Tournee t)
    {
        t.DebutArret = Instant;
        t.ArriveeZone = t.EnCours?.Endroit.Territoire == Territoire ? t.DebutArret : null;
    }

    /// <summary>Met fin à la tournée, et au trajet qu'elle avait
    /// demandé.</summary>
    public void FinirTournee()
    {
        if (tournee is not { } t) return;
        ArreterLeTrajet(t);
        tournee = null;
    }

    private void ArreterLeTrajet(Tournee t)
    {
        if (Trajet.But is { } but && t.Arrets.Any(a => a.Endroit.Id == but.Id && a.Endroit.Territoire == but.Territoire)) Trajet.Arreter();
    }

    /// <summary>Mène à un arrêt quand le plugin qui sait le faire est là ; sinon,
    /// pose le drapeau.</summary>
    private void Mener(Arret a)
    {
        if (PeutMener(a.Endroit) && PeutPartir && Trajet.Pret) Trajet.Partir(a.Endroit, a.Carte, NomDe(a));
        else Lieux.PoserDrapeau(a.Endroit.Territoire, a.Carte, a.Endroit.X, a.Endroit.Z);
    }

    /// <summary>Le nom d'un arrêt : son lieu-dit, ou à défaut ce qu'on y
    /// trouve.</summary>
    public static string NomDe(Arret a) =>
        a.Endroit.Genre == Genre.Vent ? Mots.VentUn
        : a.Endroit.Nom.Length > 0 ? a.Endroit.Nom
        : a.Prises.Count > 0 ? a.Prises[0].Nom : a.Zone;

    private double prochainRegardTournee;

    /// <summary>Coche ce qui vient d'être obtenu, et le dit fenêtre
    /// fermée.</summary>
    private void SuivreLaTournee(double maintenant)
    {
        if (maintenant < prochainRegardTournee || EnTournee is not { Finie: false } t) return;
        var premier = prochainRegardTournee <= 0;
        prochainRegardTournee = maintenant + 1;
        if (t.ArriveeZone is null && t.EnCours!.Endroit.Territoire == Territoire) t.ArriveeZone = Instant;
        if (Catalogue is not { Pret: true } cat) return;

        var carnet = t.Arrets.SelectMany(a => a.Prises).Where(c => c.Cle != CleObjet).ToList();
        HashSet<Prise> restent = [];
        if (carnet.Count > 0)
        {
            try
            {
                restent = [.. Manquent(cat, [.. t.Arrets.Select(a => a.Endroit)]).Keys];
            }
            catch (Exception e)
            {
                journal.Debug("tournée : ce qui manque est illisible : {0}", e.Message);
                return;
            }
        }
        var aMoi = Sacs();
        var neuves = new List<Chose>();
        foreach (var c in t.Arrets.SelectMany(a => a.Prises))
        {
            var prise = new Prise(c.Cle, c.Id);
            var fait = c.Cle == CleObjet ? aMoi.GetValueOrDefault(c.Id) >= besoins.GetValueOrDefault(c.Id, 1) : !restent.Contains(prise);
            if (fait && t.Obtenues.Add(prise)) neuves.Add(c);
        }
        if (neuves.Count == 0 || premier || fenetre.IsOpen || t.EnCours is not { } ici) return;
        var reste = t.Reste(ici, true);
        Prevenir(
            neuves.Count == 1 ? neuves[0].Nom : Mots.NObtenus(neuves.Count),
            reste > 0 ? Mots.ObtenuReste(reste) : Mots.ObtenuFini(t.Reste(ici, false)), neuves[0].Icone, NotificationType.Success, 6,
            reste > 0 || t.Ensuite is null ? Mots.VoirLaTournee : Mots.ArretSuivant,
            reste > 0 || t.Ensuite is null ? OuvrirTournee : ArretSuivant);
    }

    /// <summary>Ouvre la fenêtre sur la tournée.</summary>
    public void OuvrirTournee()
    {
        Ouvrir();
        fenetre.AllerTournee();
    }
}
