using System.Numerics;
using System.Reflection;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;

namespace CodexOlympia;

/// <summary>Comment un trajet a fini.</summary>
public enum Arrivee
{
    Arrive,

    /// <summary>Le chemin s'arrête avant le point : une corniche, un saut à
    /// faire.</summary>
    AuPlusPres,
    Impossible,
}

/// <summary>
/// Aller à un endroit (PLG-R94).
///
/// Ce plugin ne déplace personne : il demande le trajet au plugin
/// MappingTheRealm, quand le joueur l'a installé, et seulement sur son clic.
/// C'est lui qui choisit le chemin, la monture et la téléportation, d'après ses
/// propres réglages. Sans lui, le geste n'existe pas, et la page dit qu'il le
/// faut.
///
/// Tout se demande depuis la boucle du jeu : l'autre plugin lit la position du
/// joueur et le drapeau au moment où on l'appelle.
/// </summary>
public sealed class Trajet
{
    public const string Guide = "MappingTheRealm";

    /// <summary>À quelle distance du point le joueur est rendu. Un vent flotte
    /// et un personnage occupe sa place : on s'arrête toujours un peu
    /// avant.</summary>
    private const float Rendu = 10f;

    /// <summary>Combien de secondes un arrêt a pour se faire.</summary>
    private const double Patience = 5;

    private readonly IPluginLog journal;
    private readonly Action<Demande, Arrivee> fini;

    private readonly ICallGateSubscriber<bool> pret;
    private readonly ICallGateSubscriber<Task> auDrapeau;
    private readonly ICallGateSubscriber<uint, Vector3, object?, Task<(bool, uint, Vector3)>> auPlusPres;
    private readonly ICallGateSubscriber<uint, uint[]> eaux;
    private readonly ICallGateSubscriber<uint, uint, Task> auBordDeLEau;
    private readonly ICallGateSubscriber<object> arret;

    /// <summary>Le trajet demandé, tant qu'il n'est pas parti.</summary>
    private Demande? attente;

    /// <summary>Le trajet en cours, et la promesse de l'autre plugin.</summary>
    private Demande? cours;
    private Task? marche;
    private bool arrete;
    private double oubli;
    private double prochainRegard;

    /// <summary>Un endroit où aller, et le nom à en dire.</summary>
    public sealed record Demande(Endroit Endroit, uint Carte, string Nom);

    public Trajet(IDalamudPluginInterface pi, IPluginLog journal, Action<Demande, Arrivee> fini)
    {
        this.journal = journal;
        this.fini = fini;
        pret = pi.GetIpcSubscriber<bool>(Guide + ".IsReady");
        auDrapeau = pi.GetIpcSubscriber<Task>(Guide + ".PathToMapFlag");
        auPlusPres = pi.GetIpcSubscriber<uint, Vector3, object?, Task<(bool, uint, Vector3)>>(Guide + ".PathToAllowPartial");
        eaux = pi.GetIpcSubscriber<uint, uint[]>(Guide + ".GetFishingWaterBodies");
        auBordDeLEau = pi.GetIpcSubscriber<uint, uint, Task>(Guide + ".TravelToFishingWaterBody");
        arret = pi.GetIpcSubscriber<object>(Guide + ".Stop");
    }

    /// <summary>Vrai quand l'autre plugin est là.</summary>
    public bool Present { get; private set; }

    /// <summary>Vrai quand il accepte un trajet.</summary>
    public bool Pret { get; private set; }

    /// <summary>Le trajet que le joueur est en train de faire, ou rien.</summary>
    public Demande? EnRoute => attente ?? (arrete ? null : cours);

    /// <summary>Où le joueur est mené en ce moment, ou rien.</summary>
    public Endroit? But => EnRoute?.Endroit;

    /// <summary>Vrai tant que le joueur est mené à cet endroit.</summary>
    public bool Vers(Endroit e) => But is { } but && but.Id == e.Id && but.Territoire == e.Territoire;

    /// <summary>Demande un trajet. Un trajet en cours laisse la place.</summary>
    public void Partir(Endroit e, uint carte, string nom)
    {
        Arreter();
        attente = new Demande(e, carte, nom);
    }

    /// <summary>Arrête le trajet demandé d'ici, et lui seul : celui que le
    /// joueur a lancé ailleurs n'est pas le nôtre.</summary>
    public void Arreter()
    {
        attente = null;
        if (cours is null || arrete) return;
        arrete = true;
        try
        {
            arret.InvokeAction();
        }
        catch (Exception e)
        {
            journal.Debug("trajet : arrêt sans réponse : {0}", Raison(e));
        }
    }

    /// <summary>Avance d'une image : à appeler depuis la boucle du jeu.</summary>
    public void Suivre(double maintenant)
    {
        if (maintenant >= prochainRegard)
        {
            prochainRegard = maintenant + 1;
            Regarder();
        }
        if (marche is { IsCompleted: true }) Finir(marche);
        // Un arrêt reste sans réponse : on n'attend pas l'autre plugin sans fin.
        if (!arrete) oubli = maintenant + Patience;
        else if (maintenant > oubli) Oublier();
        if (marche is not null || attente is not { } demande) return;
        attente = null;
        Lancer(demande);
    }

    private void Regarder()
    {
        Present = auDrapeau.HasFunction && arret.HasAction;
        try
        {
            Pret = Present && pret.HasFunction && pret.InvokeFunc();
        }
        catch (Exception)
        {
            Pret = false;
        }
        // L'autre plugin est parti en plein trajet : sa promesse ne sera peut-être
        // jamais tenue.
        if (!Present && marche is { IsCompleted: false }) Oublier();
    }

    private void Lancer(Demande demande)
    {
        var e = demande.Endroit;
        try
        {
            // Le drapeau montre où l'on va ; il sert aussi de but quand la
            // hauteur de l'endroit est inconnue.
            Lieux.PoserDrapeau(e.Territoire, demande.Carte, e.X, e.Z);
            cours = demande;
            arrete = false;
            marche = Demander(e);
        }
        catch (Exception x)
        {
            journal.Warning("trajet vers {0} refusé : {1}", e.Id, Raison(x));
            Oublier();
            fini(demande, Arrivee.Impossible);
        }
    }

    /// <summary>Trois façons d'arriver. Un coin de pêche a une rive, que l'autre
    /// plugin sait trouver ; une vue, un vent et une personne ont une position
    /// entière ; le reste n'a qu'un point sur la carte, et le sol s'y
    /// cherche.</summary>
    private Task Demander(Endroit e)
    {
        if (e.Coin != 0 && Connue(e)) return auBordDeLEau.InvokeFunc(e.Territoire, e.Coin);
        if (e.Y is { } y && auPlusPres.HasFunction)
            return auPlusPres.InvokeFunc(e.Territoire, new Vector3(e.X, y, e.Z), null);
        return auDrapeau.InvokeFunc();
    }

    private bool Connue(Endroit e)
    {
        try
        {
            return auBordDeLEau.HasFunction && eaux.HasFunction && eaux.InvokeFunc(e.Territoire).Contains(e.Coin);
        }
        catch (Exception x)
        {
            journal.Debug("trajet : eaux du territoire {0} inconnues : {1}", e.Territoire, Raison(x));
            return false;
        }
    }

    private void Finir(Task finie)
    {
        var demande = cours;
        var voulu = arrete;
        Oublier();
        if (finie.Exception is { } x)
        {
            var raison = x.GetBaseException();
            if (voulu || raison is OperationCanceledException) return;
            journal.Warning("trajet vers {0} interrompu : {1}", demande?.Endroit.Id ?? "?", raison.Message);
            if (demande is not null) fini(demande, Arrivee.Impossible);
            return;
        }
        if (voulu || finie.IsCanceled || demande is null) return;
        var pres = finie is Task<(bool Atteint, uint Territoire, Vector3 Ou)> { Result: var r } && !r.Atteint
            && demande.Endroit is { Y: { } y } e && Vector3.Distance(r.Ou, new Vector3(e.X, y, e.Z)) > Rendu;
        fini(demande, pres ? Arrivee.AuPlusPres : Arrivee.Arrive);
    }

    private void Oublier()
    {
        marche = null;
        cours = null;
        arrete = false;
    }

    /// <summary>Un appel entre plugins emballe l'erreur de l'autre dans la
    /// sienne.</summary>
    private static string Raison(Exception e) =>
        (e is TargetInvocationException { InnerException: { } dedans } ? dedans : e).Message;
}
