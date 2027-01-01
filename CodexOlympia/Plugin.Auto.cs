using System.Diagnostics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;

namespace CodexOlympia;

/// <summary>
/// La synchronisation automatique, et la mesure du neuf.
///
/// Elle ne fait rien qu'une photo à la main ne ferait ; ce qu'elle ajoute,
/// c'est le moment. Le neuf se mesure contre ce que le plugin a envoyé, retenu
/// par personnage : il ne lit jamais ce que l'application possède.
/// </summary>
public sealed partial class Plugin
{
    /// <summary>Entre deux lectures automatiques, en secondes.</summary>
    private const double Intervalle = 300;

    /// <summary>Après la connexion : le temps que le jeu charge ce qu'il charge.</summary>
    private const double DelaiConnexion = 20;

    /// <summary>Après un changement de zone : une sortie d'instance apporte
    /// souvent une monture ou un succès, et le jeu met un instant à le savoir.</summary>
    private const double DelaiZone = 30;

    /// <summary>Entre deux envois automatiques, en secondes.</summary>
    private const double EntreDeuxEnvois = 60;

    /// <summary>L'horloge du plugin : des secondes qui ne reculent jamais.</summary>
    private readonly Stopwatch chrono = Stopwatch.StartNew();

    /// <summary>Quand la prochaine lecture automatique doit partir, en secondes
    /// de <see cref="chrono"/>. Zéro : aucune n'est programmée.</summary>
    private double prochaineLecture;

    /// <summary>Vrai une fois la dernière lecture terminée examinée : une lecture
    /// ne déclenche qu'un seul envoi, pas un par image.</summary>
    private bool evalue = true;

    /// <summary>Quand le dernier envoi automatique est parti.</summary>
    private double dernierEnvoiAuto = -EntreDeuxEnvois;

    /// <summary>Le neuf, calculé une fois par relevé et par envoi, pas à chaque image.</summary>
    private List<(string Cle, List<uint> Ids)>? nouveautes;
    private object? nouveautesPour;
    private int versionEnvoyes;
    private int nouveautesVersion = -1;

    /// <summary>Dans combien de secondes la prochaine lecture automatique, ou
    /// moins que zéro si aucune n'est programmée.</summary>
    public double ProchaineLectureDans =>
        prochaineLecture <= 0 ? -1 : Math.Max(0, prochaineLecture - chrono.Elapsed.TotalSeconds);

    /// <summary>Rien n'a encore été envoyé depuis ce plugin pour ce personnage.</summary>
    public bool JamaisEnvoye => ContentId != 0 && !Reglages.Envoyes.ContainsKey(ContentId);

    /// <summary>Le dernier personnage vu, retenu à chaque image : à la
    /// déconnexion, le jeu peut déjà ne plus le dire.</summary>
    private ulong dernierPerso;

    private void SurConnexion()
    {
        var maintenant = chrono.Elapsed.TotalSeconds;
        prochaineLecture = maintenant + DelaiConnexion;
        arriveesDes = maintenant + DelaiSacs;
    }

    private void SurDeconnexion(int type, int code)
    {
        prochaineLecture = 0;
        arrivees.Clear();
        Compteurs.Oublier();
        OublierLecture();
        Photo.RetenirMarques(Catalogue, dernierPerso);
        // Le rapport du front bozjien aussi : ce que ce personnage laisse se
        // retient, et la demande se refera à la connexion suivante (PLG-R78).
        Bozja.Deconnexion(dernierPerso);
    }

    private void SurZone(uint zone)
    {
        if (!etat.IsLoggedIn) return;
        var bientot = chrono.Elapsed.TotalSeconds + DelaiZone;
        prochaineLecture = prochaineLecture <= 0 ? bientot : Math.Min(prochaineLecture, bientot);
    }

    /// <summary>Ce qui interdit une lecture ou un envoi automatique : le joueur
    /// est occupé à quelque chose que rien ne doit ralentir.</summary>
    private bool Occupe =>
        condition[ConditionFlag.InCombat]
        || condition[ConditionFlag.BoundByDuty]
        || condition[ConditionFlag.WatchingCutscene]
        || condition[ConditionFlag.WatchingCutscene78]
        || condition[ConditionFlag.OccupiedInCutSceneEvent]
        || condition[ConditionFlag.BetweenAreas]
        || condition[ConditionFlag.BetweenAreas51];

    /// <summary>À chaque image du jeu : la lecture avance, et l'automatique décide.</summary>
    private void Tour(IFramework _)
    {
        var maintenant = chrono.Elapsed.TotalSeconds;
        if (ContentId != 0) dernierPerso = ContentId;
        // Le courrier d'abord : ce qu'un fil de fond a depose, execute ici, sur
        // le fil du jeu. Une lettre qui echoue n'emporte pas les suivantes.
        while (boite.TryDequeue(out var lettre))
        {
            try
            {
                lettre();
            }
            catch (Exception e)
            {
                journal.Error(e, "une lettre du fil de fond a mal tourne");
            }
        }
        // Le reglage d'accessibilite se change sans relancer le jeu : la
        // fenetre le relit a chaque image, c'est une lecture d'un booleen.
        MoinsDeMouvement = pi.UiBuilder.ShouldUseReducedMotion;
        // Le visage ne se demande que si quelqu'un regarde (PLG-R40).
        if (fenetre.IsOpen) Visage.Assurer(ContentId, Jeton, maintenant);
        // Une lecture qui aurait survecu au changement de personnage ne vaut
        // rien pour celui-ci (PLG-R79).
        if (ContentId != 0 && relevesPour != ContentId && (LectureEnCours || Releves.Count > 0)) OublierLecture();
        Avancer(maintenant);
        GuetterCeQuiArrive(maintenant);
        DireLesPieces(maintenant);
        TenirLaLigne(maintenant);
        Trajet.Suivre(maintenant);
        SuivreLaTournee(maintenant);
        Compteurs.Suivre(maintenant);

        if (!Reglages.SyncAuto) return;
        if (ContentId == 0 || Jeton.Length == 0 || Catalogue?.Pret != true) return;
        if (LectureEnCours || EnVerification || EnvoiEnCours) return;
        if (Occupe) return;

        // Une lecture vient de finir : y a-t-il du neuf ? Une seule fois par lecture.
        if (!evalue && Releves.Count > 0)
        {
            evalue = true;
            var neuf = Nouveautes();
            var n = neuf.Sum(x => x.Ids.Count);
            if (n > 0 && maintenant - dernierEnvoiAuto >= EntreDeuxEnvois)
            {
                dernierEnvoiAuto = maintenant;
                journal.Information("synchro automatique : {0} nouveaute(s), envoi", n);
                Envoyer();
            }
            else if (n > 0)
            {
                journal.Information("synchro automatique : {0} nouveaute(s), trop tot pour envoyer", n);
            }
            return;
        }

        if (prochaineLecture > 0 && maintenant >= prochaineLecture)
        {
            prochaineLecture = maintenant + Intervalle;
            journal.Information("synchro automatique : lecture");
            RegarderAJour();
        }
    }

    /// <summary>Ce que les relevés courants ont de plus que le dernier envoi,
    /// par collection. Tout, si rien n'a jamais été envoyé.</summary>
    public List<(string Cle, List<uint> Ids)> Nouveautes()
    {
        if (nouveautes is not null && ReferenceEquals(nouveautesPour, Releves) && nouveautesVersion == versionEnvoyes)
            return nouveautes;
        var sortie = new List<(string Cle, List<uint> Ids)>();
        var id = ContentId;
        if (id != 0)
        {
            foreach (var x in Releves)
            {
                if (x.Empeche is not null || x.Trouves.Count == 0) continue;
                HashSet<uint>? deja = DejaEnvoye(id, x) is { } l ? [.. l] : null;
                var neuf = deja is null ? [.. x.Trouves] : x.Trouves.Where(t => !deja.Contains(t)).ToList();
                if (neuf.Count > 0) sortie.Add((x.Cle, neuf));
            }
        }
        nouveautes = sortie;
        nouveautesPour = Releves;
        nouveautesVersion = versionEnvoyes;
        return sortie;
    }

    /// <summary>
    /// Ce que le plugin a déjà envoyé de cette collection pour ce personnage,
    /// à condition de l'avoir lue de la même façon qu'aujourd'hui ; rien sinon.
    /// Une lecture corrigée ne se mesure pas contre ce que la fausse avait
    /// envoyé (PLG-R64) : la façon absente des réglages vaut la première.
    /// </summary>
    private List<uint>? DejaEnvoye(ulong pour, Releve r)
    {
        if (!Reglages.Envoyes.TryGetValue(pour, out var d) || !d.TryGetValue(r.Cle, out var l)) return null;
        var retenue = Reglages.Manieres.TryGetValue(pour, out var m) ? m.GetValueOrDefault(r.Cle, 1) : 1;
        return retenue == r.Maniere ? l : null;
    }

    /// <summary>Les listes d'une photo telles qu'elles partent : par collection,
    /// sans les lignes empêchées, avec la façon dont chacune a été lue.</summary>
    private static Dictionary<string, (List<uint> Ids, int Maniere)> Photographie(IReadOnlyList<Releve> releves)
    {
        var photo = new Dictionary<string, (List<uint> Ids, int Maniere)>();
        foreach (var x in releves)
        {
            if (x.Empeche is not null) continue;
            photo[x.Cle] = ([.. x.Trouves], x.Maniere);
        }
        return photo;
    }

    /// <summary>
    /// Range ce qui vient d'être envoyé : collection par collection, sans
    /// toucher à celles que cet envoi ne portait pas.
    ///
    /// La mémoire ne fait que GRANDIR (PLG-R37). Une photo n'enlève jamais
    /// rien au serveur : ce qui est parti une fois y est pour de bon, et le
    /// miroir qu'on garde ici doit dire la même chose. Elle remplaçait la
    /// liste d'une collection par celle de la dernière photo ; quand le jeu
    /// n'avait chargé qu'une partie d'une collection (les coiffures, les
    /// lunettes, les bardes et les portraits se lisent par morceaux), la
    /// mémoire rétrécissait, et la lecture suivante, complète, annonçait comme
    /// nouveau ce qui était déjà envoyé depuis longtemps.
    ///
    /// Sauf quand la façon de lire a changé (PLG-R64) : ce que l'ancienne avait
    /// envoyé était faux, et la liste de la lecture juste le remplace.
    /// </summary>
    private void Retenir(ulong pour, Dictionary<string, (List<uint> Ids, int Maniere)> envoye)
    {
        if (pour == 0 || envoye.Count == 0) return;
        if (!Reglages.Envoyes.TryGetValue(pour, out var d)) Reglages.Envoyes[pour] = d = new Dictionary<string, List<uint>>();
        if (!Reglages.Manieres.TryGetValue(pour, out var m)) Reglages.Manieres[pour] = m = new Dictionary<string, int>();
        foreach (var (cle, (ids, maniere)) in envoye)
        {
            var memeFacon = m.GetValueOrDefault(cle, 1) == maniere;
            // La première façon ne s'écrit pas : absente, elle vaut 1.
            if (maniere == 1) m.Remove(cle);
            else m[cle] = maniere;
            if (!memeFacon || !d.TryGetValue(cle, out var connus) || connus.Count == 0)
            {
                d[cle] = [.. ids];
                continue;
            }
            var union = new HashSet<uint>(connus);
            var avant = union.Count;
            union.UnionWith(ids);
            if (union.Count != avant) d[cle] = [.. union];
        }
        versionEnvoyes++;
        Enregistrer();
    }
}
