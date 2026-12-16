# WoF — Étape 2a · Chaîne de remontée événementielle d’état vers le QG divisionnaire

[Reprise](ETAT_PROJET.md) · [Arbitrages du 16 décembre 2026](CONCEPTION_CHAMP_DE_BATAILLE.md#L308) · [Renseignement et rapports amis](CONCEPTION_WOF.md#L83)

**Départ `40eff644a00000a0784d105236c51612847e492f`** sur `Combat_Refonte_Universel`. Le guide de l’Étape 1b reste consultable avec `git show 40eff64:docs/ITERATION_EN_COURS.md`.

## 1. Saisie et comportement attendu

Le créateur a validé le 16 décembre 2026 ce lot (quatre fichiers C# de production dont un nouveau, une nouvelle classe de tests, l’entrée du journal et la documentation) afin d’installer la remontée événementielle et datée de l’état des forces amies vers le QG divisionnaire, socle de la décision autonome de retraite (Étape 2b) :

1. **Chaîne normale et sauts directs d’exception.** Les rapports d’état de compagnie remontent selon `Compagnie → Bataillon → Régiment → Division`, et les rapports d’état de bataillon selon `Bataillon → Régiment → Division`, sur le réseau existant `TacticalCommunicationNetwork` + `TacticalMessageRouter`. Si un échelon intermédiaire manque (`ParentRegiment is null`, ou nœud intermédiaire absent du réseau), le relais effectue un saut direct d’exception (`DirectFallbackHopCount`). En revanche, une liaison coupée vers un échelon **existant** dans le réseau interrompt le message sans jamais le court-circuiter.
2. **Délais sans livraison instantanée et présence fantôme.** En fin de cycle horaire (`hour`, minute `hour * 60`), le relais livre d’abord les paquets des heures précédentes (`Step(hour * 60)`), puis publie les nouveaux changements à la minute `hour * 60` : aucun changement de l’heure $H$ n’est connu d’un échelon supérieur dès $H$. Les délais provisoires par défaut en `Courier` valent **20 min** (`Compagnie → Bataillon`), **25 min** (`Bataillon → Régiment`), **30 min** (`Régiment → Division`) et **55 min** (`Bataillon → Division` sans régiment). Un paquet ancien arrivé après un rapport plus récent est ignoré ; une compagnie ou un bataillon tombé à effectif disponible nul ne peut plus émettre et conserve son dernier état connu (« présence fantôme »).
3. **Coût $O(\text{changements})$ et initiative locale préservée.** Les compagnies calmes (aucune perte, aucun mouvement démarré/achevé, aucun changement de palier de cohésion) et les bataillons calmes (y compris la prise de mission initiale `Unassigned → Holding` à H1) ne publient rien et ne sollicitent pas le routeur. `TacticalCommunicationNetwork.ForBattalion` / `ForRegiment` passent en $O(1)$ amorti via un index incrémental synchronisé sur `_battle.Deployments.Count`. `EngagementSystem.AttachPreparedTacticalBattle` active la remontée par défaut et `TryAdmitReinforcement` raccorde automatiquement chaque renfort admis, sans jamais bloquer l’initiative des compagnies, bataillons ou régiments.

Créer les deux nouveaux fichiers (§2 et §6), saisir les blocs des §3 à §5 puis l’entrée du journal du §7 (laisser `# COMMIT #` vide pour l’Étape 2a). Les numéros de ligne indiqués désignent **le commit de départ (`40eff64`)**.

---

## 2. Nouveau fichier : src/WoF.Simulation/Military/Combat/Tactical/TacticalCommandStatusRelay.cs

Créer ce nouveau fichier avec le contenu complet ci-dessous.

```csharp
using WoF.Simulation.Military.Organization;

namespace WoF.Simulation.Military.Combat.Tactical;

internal enum TacticalCohesionBand
{
    Healthy,
    Shaken,
    Critical,
    Collapsed
}

/// <summary>
/// Délais provisoires par défaut pour la chaîne montante d'état des forces amies.
/// </summary>
internal sealed record TacticalCommandCommunicationProfile(
    int CompanyToBattalionDelayMinutes,
    int BattalionToRegimentDelayMinutes,
    int RegimentToDivisionDelayMinutes,
    int DirectBattalionToDivisionDelayMinutes,
    TacticalCommunicationMedium Medium = TacticalCommunicationMedium.Courier)
{
    internal static TacticalCommandCommunicationProfile CreateDefault() =>
        new(
            CompanyToBattalionDelayMinutes: 20,
            BattalionToRegimentDelayMinutes: 25,
            RegimentToDivisionDelayMinutes: 30,
            DirectBattalionToDivisionDelayMinutes: 55,
            Medium: TacticalCommunicationMedium.Courier);

    internal void Validate()
    {
        if (CompanyToBattalionDelayMinutes <= 0)
            throw new ArgumentOutOfRangeException(nameof(CompanyToBattalionDelayMinutes));
        if (BattalionToRegimentDelayMinutes <= 0)
            throw new ArgumentOutOfRangeException(nameof(BattalionToRegimentDelayMinutes));
        if (RegimentToDivisionDelayMinutes <= 0)
            throw new ArgumentOutOfRangeException(nameof(RegimentToDivisionDelayMinutes));
        if (DirectBattalionToDivisionDelayMinutes <= 0)
            throw new ArgumentOutOfRangeException(nameof(DirectBattalionToDivisionDelayMinutes));
        if (!Enum.IsDefined(Medium))
            throw new ArgumentOutOfRangeException(nameof(Medium));
    }
}

/// <summary>
/// Instantané figé émis par une compagnie vers sa chaîne hiérarchique.
/// Ne contient aucune référence vers un objet militaire vivant.
/// </summary>
internal sealed record TacticalCompanyStatusSnapshot(
    int BattalionId,
    int CompanyId,
    int SectorId,
    CompanyDeploymentRole Role,
    bool IsInTransit,
    int AvailablePersonnel,
    TacticalCohesionBand CohesionBand,
    long ReportedHour);

internal sealed record TacticalCompanyStatusReport(
    TacticalCompanyStatusSnapshot Snapshot,
    long ReceivedMinute);

/// <summary>
/// Instantané figé émis par un bataillon vers son régiment puis sa division.
/// Ne contient aucune référence vers un objet militaire vivant.
/// </summary>
internal sealed record TacticalBattalionStatusSnapshot(
    int BattalionId,
    TacticalBattalionFrontState FrontState,
    TacticalBattalionWithdrawalStatus WithdrawalStatus,
    int AvailablePersonnel,
    double Cohesion,
    long ReportedHour)
{
    internal bool HasWithdrawn =>
        WithdrawalStatus == TacticalBattalionWithdrawalStatus.Completed;
}

internal sealed record TacticalBattalionStatusReport(
    TacticalBattalionStatusSnapshot Snapshot,
    long ReceivedMinute);

internal sealed record TacticalCommandStatusPhaseResult(
    long Hour,
    int CompanyReportsPublished,
    int BattalionReportsPublished,
    int DeliveredHops,
    int DroppedHops,
    int RoutingFailures,
    int DirectFallbackHops);

/// <summary>
/// Relais événementiel des rapports d'état amis selon la chaîne
/// Compagnie -> Bataillon -> Régiment -> Division, avec délais et
/// saut direct d'exception lorsqu'un échelon intermédiaire manque.
///
/// Coût strictement O(changements) : les unités calmes ne publient ni
/// ne routent aucun message.
/// </summary>
internal sealed class TacticalCommandStatusRelay
{
    private const double DefaultHoldThreshold = 60.0;
    private const double DefaultRiskThreshold = 30.0;

    private enum DeliveryKind
    {
        CompanyToBattalion,
        CompanyToRegiment,
        CompanyToDivision,
        BattalionToRegiment,
        BattalionToDivision
    }

    private sealed record Packet(
        CompanyDeployment? SourceCompany,
        Battalion OriginBattalion,
        Regiment? OriginRegiment,
        Division OriginDivision,
        TacticalCompanyStatusSnapshot? CompanySnapshot,
        TacticalBattalionStatusSnapshot? BattalionSnapshot,
        TacticalCommunicationNode Destination,
        DeliveryKind Kind);

    private sealed record InFlight(
        Packet Packet,
        TacticalCommunicationLink Link,
        long DueMinute);

    private readonly TacticalBattle _battle;
    private readonly TacticalCommunicationNetwork _network;
    private readonly TacticalMessageRouter _router;
    private readonly TacticalCommandCommunicationProfile? _defaultProfile;

    private readonly PriorityQueue<InFlight, (long DueMinute, long Sequence)> _pending = new();

    private readonly Dictionary<CompanyDeployment, long> _lastPublishedCompanyHour =
        new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<Battalion, long> _lastPublishedBattalionHour =
        new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<Battalion, Dictionary<CompanyDeployment, TacticalCompanyStatusReport>>
        _battalionCompanyReports = new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<Regiment, Dictionary<CompanyDeployment, TacticalCompanyStatusReport>>
        _regimentCompanyReports = new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<Division, Dictionary<CompanyDeployment, TacticalCompanyStatusReport>>
        _divisionCompanyReports = new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<Regiment, Dictionary<Battalion, TacticalBattalionStatusReport>>
        _regimentBattalionReports = new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<Division, Dictionary<Battalion, TacticalBattalionStatusReport>>
        _divisionBattalionReports = new(ReferenceEqualityComparer.Instance);

    private long _sequence;
    private long? _lastStepMinute;

    internal TacticalBattle Battle => _battle;
    internal TacticalCommunicationNetwork Network => _network;
    internal TacticalMessageRouter Router => _router;

    internal int PendingMessageCount => _pending.Count;
    internal long DeliveredHopCount { get; private set; }
    internal long DroppedHopCount { get; private set; }
    internal long RoutingFailureCount { get; private set; }
    internal long DirectFallbackHopCount { get; private set; }

    internal TacticalCommandStatusPhaseResult? LastPhase { get; private set; }

    internal TacticalCommandStatusRelay(
        TacticalBattle battle,
        TacticalCommunicationNetwork network,
        TacticalMessageRouter router,
        TacticalCommandCommunicationProfile? defaultProfile = null)
    {
        ArgumentNullException.ThrowIfNull(battle);
        ArgumentNullException.ThrowIfNull(network);
        ArgumentNullException.ThrowIfNull(router);

        if (!ReferenceEquals(network.Battle, battle)
            || !ReferenceEquals(router.Network, network))
        {
            throw new InvalidOperationException(
                "Command status relay dependencies must share the same battle.");
        }

        defaultProfile?.Validate();

        _battle = battle;
        _network = network;
        _router = router;
        _defaultProfile = defaultProfile;
    }

    internal static TacticalCommandStatusRelay CreateDefault(
        TacticalBattle battle,
        TacticalCommandCommunicationProfile? profile = null)
    {
        ArgumentNullException.ThrowIfNull(battle);

        var resolved = profile ?? TacticalCommandCommunicationProfile.CreateDefault();
        resolved.Validate();

        var network = new TacticalCommunicationNetwork(battle);
        var router = new TacticalMessageRouter(network);
        var relay = new TacticalCommandStatusRelay(battle, network, router, resolved);
        relay.RegisterBattleLinks();
        return relay;
    }

    internal static TacticalCohesionBand ClassifyCohesionBand(
        double cohesion,
        TacticalBattalionAssessmentProfile? profile)
    {
        double risk = profile?.RiskThreshold ?? DefaultRiskThreshold;
        double hold = profile?.HoldThreshold ?? DefaultHoldThreshold;

        if (cohesion <= 0.0)
            return TacticalCohesionBand.Collapsed;
        if (cohesion < risk)
            return TacticalCohesionBand.Critical;
        if (cohesion < hold)
            return TacticalCohesionBand.Shaken;
        return TacticalCohesionBand.Healthy;
    }

    /// <summary>
    /// Relie en un passage linéaire O(N) toutes les compagnies déjà déployées
    /// selon la chaîne hiérarchique montante (ou saut direct sans régiment).
    /// </summary>
    internal void RegisterBattleLinks()
    {
        if (_defaultProfile is null)
            return;

        var linkedBattalions = new HashSet<Battalion>(ReferenceEqualityComparer.Instance);
        var linkedRegiments = new HashSet<Regiment>(ReferenceEqualityComparer.Instance);

        foreach (var deployment in _battle.Deployments)
        {
            RegisterDeploymentChain(deployment, linkedBattalions, linkedRegiments);
        }
    }

    /// <summary>
    /// Raccorde au réseau par défaut les compagnies déployées d'une division
    /// (par exemple lors de l'admission d'un renfort en cours de bataille).
    /// Coût O(compagnies de la division).
    /// </summary>
    internal void RegisterDivisionLinks(Division division)
    {
        ArgumentNullException.ThrowIfNull(division);
        if (_defaultProfile is null)
            return;

        var linkedBattalions = new HashSet<Battalion>(ReferenceEqualityComparer.Instance);
        var linkedRegiments = new HashSet<Regiment>(ReferenceEqualityComparer.Instance);

        foreach (var battalion in division.Battalions)
        {
            foreach (var company in battalion.Companies)
            {
                if (_battle.FindDeployment(company) is { } deployment)
                {
                    RegisterDeploymentChain(deployment, linkedBattalions, linkedRegiments);
                }
            }
        }
    }

    private void RegisterDeploymentChain(
        CompanyDeployment deployment,
        HashSet<Battalion> linkedBattalions,
        HashSet<Regiment> linkedRegiments)
    {
        var profile = _defaultProfile!;
        var battalion = deployment.Company.ParentBattalion!;
        var division = battalion.ParentDivision!;

        var companyNode = _network.ForCompany(deployment);
        var battalionNode = _network.ForBattalion(battalion);
        EnsureLink(companyNode, battalionNode, profile.Medium, profile.CompanyToBattalionDelayMinutes);

        if (!linkedBattalions.Add(battalion))
            return;

        var divisionNode = _network.ForDivision(division);
        if (battalion.ParentRegiment is { } regiment)
        {
            var regimentNode = _network.ForRegiment(regiment);
            EnsureLink(battalionNode, regimentNode, profile.Medium, profile.BattalionToRegimentDelayMinutes);

            if (linkedRegiments.Add(regiment))
            {
                EnsureLink(regimentNode, divisionNode, profile.Medium, profile.RegimentToDivisionDelayMinutes);
            }
        }
        else
        {
            // Cas d'exception : aucun régiment affecté, saut direct vers la division.
            EnsureLink(battalionNode, divisionNode, profile.Medium, profile.DirectBattalionToDivisionDelayMinutes);
        }
    }

    private void EnsureLink(
        TacticalCommunicationNode from,
        TacticalCommunicationNode to,
        TacticalCommunicationMedium medium,
        int delayMinutes)
    {
        foreach (var existing in _network.Outgoing(from))
        {
            if (ReferenceEquals(existing.To, to) && existing.Medium == medium)
                return;
        }

        _network.AddDirectedLink(from, to, medium, delayMinutes);
    }

    internal bool PublishCompanyStatus(
        CompanyDeployment source,
        TacticalCompanyStatusSnapshot snapshot,
        long currentMinute)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(snapshot);

        ValidateTime(currentMinute);
        var fromNode = _network.ForCompany(source);

        if (snapshot.ReportedHour < 0 || snapshot.ReportedHour > currentMinute / 60)
            throw new InvalidOperationException("Status report cannot precede its observation hour.");

        // Présence fantôme : une compagnie sans personnel ne peut plus émettre.
        if (snapshot.AvailablePersonnel <= 0
            || source.Company.Composition is null
            || source.Company.Composition.Manpower.Current <= 0)
        {
            return false;
        }

        if (_lastPublishedCompanyHour.TryGetValue(source, out long previous)
            && previous >= snapshot.ReportedHour)
        {
            return false;
        }

        var battalion = source.Company.ParentBattalion!;
        var regiment = battalion.ParentRegiment;
        var division = battalion.ParentDivision!;

        TacticalCommunicationNode destination;
        DeliveryKind kind;
        bool directFallback;

        if (_network.HasNode(battalion))
        {
            destination = _network.ForBattalion(battalion);
            kind = DeliveryKind.CompanyToBattalion;
            directFallback = false;
        }
        else if (regiment is not null && _network.HasNode(regiment))
        {
            destination = _network.ForRegiment(regiment);
            kind = DeliveryKind.CompanyToRegiment;
            directFallback = true;
        }
        else
        {
            destination = _network.ForDivision(division);
            kind = DeliveryKind.CompanyToDivision;
            directFallback = true;
        }

        var packet = new Packet(
            source,
            battalion,
            regiment,
            division,
            snapshot,
            BattalionSnapshot: null,
            destination,
            kind);

        if (!Dispatch(packet, fromNode, currentMinute, directFallback))
            return false;

        _lastPublishedCompanyHour[source] = snapshot.ReportedHour;
        return true;
    }

    internal bool PublishBattalionStatus(
        Battalion battalion,
        TacticalBattalionStatusSnapshot snapshot,
        long currentMinute)
    {
        ArgumentNullException.ThrowIfNull(battalion);
        ArgumentNullException.ThrowIfNull(snapshot);

        ValidateTime(currentMinute);
        var fromNode = _network.ForBattalion(battalion);

        if (snapshot.ReportedHour < 0 || snapshot.ReportedHour > currentMinute / 60)
            throw new InvalidOperationException("Status report cannot precede its observation hour.");

        // Sans personnel disponible, le bataillon ne peut plus émettre lui-même.
        if (snapshot.AvailablePersonnel <= 0)
            return false;

        if (_lastPublishedBattalionHour.TryGetValue(battalion, out long previous)
            && previous >= snapshot.ReportedHour)
        {
            return false;
        }

        var regiment = battalion.ParentRegiment;
        var division = battalion.ParentDivision!;

        TacticalCommunicationNode destination;
        DeliveryKind kind;
        bool directFallback;

        if (regiment is not null && _network.HasNode(regiment))
        {
            destination = _network.ForRegiment(regiment);
            kind = DeliveryKind.BattalionToRegiment;
            directFallback = false;
        }
        else
        {
            destination = _network.ForDivision(division);
            kind = DeliveryKind.BattalionToDivision;
            directFallback = true;
        }

        var packet = new Packet(
            SourceCompany: null,
            battalion,
            regiment,
            division,
            CompanySnapshot: null,
            snapshot,
            destination,
            kind);

        if (!Dispatch(packet, fromNode, currentMinute, directFallback))
            return false;

        _lastPublishedBattalionHour[battalion] = snapshot.ReportedHour;
        return true;
    }

    internal void Step(long currentMinute)
    {
        ValidateTime(currentMinute);

        while (_pending.TryPeek(out var next, out _) && next.DueMinute <= currentMinute)
        {
            _pending.Dequeue();

            if (!_network.IsAvailable(next.Link))
            {
                DroppedHopCount++;
                continue;
            }

            DeliveredHopCount++;

            var arrival = next.Link.To;
            if (!ReferenceEquals(arrival, next.Packet.Destination))
            {
                Dispatch(next.Packet, arrival, next.DueMinute, isDirectFallback: false);
                continue;
            }

            Deliver(next.Packet, next.DueMinute);
        }

        _lastStepMinute = currentMinute;
    }

    internal TacticalCommandStatusPhaseResult ProcessHour(
        long hour,
        TacticalCasualtyPhaseResult casualties,
        TacticalCohesionPhaseResult? cohesionPhase,
        TacticalMovementPhaseResult? movementPhase,
        IReadOnlyList<TacticalSectorMovementOrder>? pendingMovements,
        IReadOnlyList<TacticalBattalionAssessment> battalionAssessments,
        TacticalBattalionReactionPhaseResult? reactionPhase,
        TacticalBattalionWithdrawalPhaseResult? withdrawalPhase,
        Func<Battalion, TacticalBattalionWithdrawalStatus> getWithdrawalStatus,
        TacticalBattalionAssessmentProfile? assessmentProfile)
    {
        ArgumentNullException.ThrowIfNull(casualties);
        ArgumentNullException.ThrowIfNull(battalionAssessments);
        ArgumentNullException.ThrowIfNull(getWithdrawalStatus);

        long deliveredBefore = DeliveredHopCount;
        long droppedBefore = DroppedHopCount;
        long routingBefore = RoutingFailureCount;
        long fallbackBefore = DirectFallbackHopCount;

        long currentMinute = checked(hour * 60);

        // Livrer d'abord les paquets des heures précédentes : aucun changement
        // de l'heure courante ne peut être connu d'un échelon supérieur dès cette heure.
        Step(currentMinute);

        int companyPublished = PublishChangedCompanies(
            hour,
            currentMinute,
            casualties,
            cohesionPhase,
            movementPhase,
            pendingMovements,
            assessmentProfile);

        int battalionPublished = PublishChangedBattalions(
            hour,
            currentMinute,
            battalionAssessments,
            reactionPhase,
            withdrawalPhase,
            getWithdrawalStatus);

        var result = new TacticalCommandStatusPhaseResult(
            Hour: hour,
            CompanyReportsPublished: companyPublished,
            BattalionReportsPublished: battalionPublished,
            DeliveredHops: checked((int)(DeliveredHopCount - deliveredBefore)),
            DroppedHops: checked((int)(DroppedHopCount - droppedBefore)),
            RoutingFailures: checked((int)(RoutingFailureCount - routingBefore)),
            DirectFallbackHops: checked((int)(DirectFallbackHopCount - fallbackBefore)));

        LastPhase = result;
        return result;
    }

    private int PublishChangedCompanies(
        long hour,
        long currentMinute,
        TacticalCasualtyPhaseResult casualties,
        TacticalCohesionPhaseResult? cohesionPhase,
        TacticalMovementPhaseResult? movementPhase,
        IReadOnlyList<TacticalSectorMovementOrder>? pendingMovements,
        TacticalBattalionAssessmentProfile? assessmentProfile)
    {
        List<CompanyDeployment>? changed = null;
        HashSet<CompanyDeployment>? seen = null;

        void Add(CompanyDeployment deployment)
        {
            seen ??= new HashSet<CompanyDeployment>(ReferenceEqualityComparer.Instance);
            if (!seen.Add(deployment))
                return;
            changed ??= new List<CompanyDeployment>();
            changed.Add(deployment);
        }

        foreach (var entry in casualties.Companies)
        {
            if (entry.Casualties.Total > 0)
                Add(entry.Target);
        }

        if (movementPhase is { Completed.Count: > 0 })
        {
            foreach (var completed in movementPhase.Completed)
                Add(completed.Order.Company);
        }

        if (pendingMovements is { Count: > 0 })
        {
            foreach (var order in pendingMovements)
            {
                if (order.IssuedHour == hour)
                    Add(order.Company);
            }
        }

        if (cohesionPhase is { Companies.Count: > 0 })
        {
            var companies = cohesionPhase.Companies;
            for (int i = 0; i < companies.Count; i++)
            {
                var report = companies[i];
                if (report.CohesionBefore == report.CohesionAfter)
                    continue;

                if (ClassifyCohesionBand(report.CohesionBefore, assessmentProfile)
                    != ClassifyCohesionBand(report.CohesionAfter, assessmentProfile))
                {
                    Add(report.Company);
                }
            }
        }

        if (changed is null)
            return 0;

        int published = 0;
        for (int i = 0; i < changed.Count; i++)
        {
            var deployment = changed[i];
            int available = deployment.Company.Composition?.Manpower.Current ?? 0;
            if (available <= 0)
                continue;

            var snapshot = new TacticalCompanyStatusSnapshot(
                BattalionId: deployment.Company.ParentBattalion!.Id,
                CompanyId: deployment.Company.Id,
                SectorId: deployment.Sector.Id,
                Role: deployment.Role,
                IsInTransit: deployment.IsInTransit,
                AvailablePersonnel: available,
                CohesionBand: ClassifyCohesionBand(deployment.Company.Cohesion, assessmentProfile),
                ReportedHour: hour);

            if (PublishCompanyStatus(deployment, snapshot, currentMinute))
                published++;
        }

        return published;
    }

    private int PublishChangedBattalions(
        long hour,
        long currentMinute,
        IReadOnlyList<TacticalBattalionAssessment> battalionAssessments,
        TacticalBattalionReactionPhaseResult? reactionPhase,
        TacticalBattalionWithdrawalPhaseResult? withdrawalPhase,
        Func<Battalion, TacticalBattalionWithdrawalStatus> getWithdrawalStatus)
    {
        List<Battalion>? changed = null;
        HashSet<Battalion>? seen = null;

        void Add(Battalion battalion)
        {
            seen ??= new HashSet<Battalion>(ReferenceEqualityComparer.Instance);
            if (!seen.Add(battalion))
                return;
            changed ??= new List<Battalion>();
            changed.Add(battalion);
        }

        if (reactionPhase is { Battalions.Count: > 0 })
        {
            var reports = reactionPhase.Battalions;
            for (int i = 0; i < reports.Count; i++)
            {
                var report = reports[i];
                bool initialQuietHolding =
                    report.PreviousState == TacticalBattalionFrontState.Unassigned
                    && report.State == TacticalBattalionFrontState.Holding
                    && report.NewRequest is null;

                if ((report.State != report.PreviousState && !initialQuietHolding)
                    || report.NewRequest is not null)
                {
                    Add(report.Battalion);
                }
            }
        }

        if (withdrawalPhase is { Transitions.Count: > 0 })
        {
            foreach (var transition in withdrawalPhase.Transitions)
                Add(transition.Battalion);
        }

        if (changed is null)
            return 0;

        var assessmentsByBattalion = new Dictionary<Battalion, TacticalBattalionAssessment>(
            battalionAssessments.Count, ReferenceEqualityComparer.Instance);
        foreach (var assessment in battalionAssessments)
            assessmentsByBattalion[assessment.Battalion] = assessment;

        Dictionary<Battalion, TacticalBattalionFrontState>? statesByBattalion = null;
        if (reactionPhase is { Battalions.Count: > 0 })
        {
            statesByBattalion = new Dictionary<Battalion, TacticalBattalionFrontState>(
                reactionPhase.Battalions.Count, ReferenceEqualityComparer.Instance);
            foreach (var report in reactionPhase.Battalions)
                statesByBattalion[report.Battalion] = report.State;
        }

        int published = 0;
        for (int i = 0; i < changed.Count; i++)
        {
            var battalion = changed[i];
            if (!assessmentsByBattalion.TryGetValue(battalion, out var assessment))
                continue;

            if (assessment.AvailablePersonnel <= 0)
                continue;

            var frontState = statesByBattalion is not null
                && statesByBattalion.TryGetValue(battalion, out var resolvedFront)
                    ? resolvedFront
                    : TacticalBattalionFrontState.Unassigned;

            var snapshot = new TacticalBattalionStatusSnapshot(
                BattalionId: battalion.Id,
                FrontState: frontState,
                WithdrawalStatus: getWithdrawalStatus(battalion),
                AvailablePersonnel: assessment.AvailablePersonnel,
                Cohesion: assessment.Cohesion,
                ReportedHour: hour);

            if (PublishBattalionStatus(battalion, snapshot, currentMinute))
                published++;
        }

        return published;
    }

    private bool Dispatch(
        Packet packet,
        TacticalCommunicationNode from,
        long minute,
        bool isDirectFallback)
    {
        var route = _router.FindRoute(from, packet.Destination);
        if (route is null || route.Hops.Count == 0)
        {
            RoutingFailureCount++;
            return false;
        }

        var next = route.Hops[0];
        long due = checked(minute + next.DelayMinutes);

        _pending.Enqueue(new InFlight(packet, next, due), (due, _sequence++));
        if (isDirectFallback)
            DirectFallbackHopCount++;

        return true;
    }

    private void Deliver(Packet packet, long minute)
    {
        switch (packet.Kind)
        {
            case DeliveryKind.CompanyToBattalion:
            {
                var battalion = (Battalion)packet.Destination.Formation;
                if (!StoreCompanyReport(_battalionCompanyReports, battalion, packet.SourceCompany!, packet.CompanySnapshot!, minute))
                    return;

                var from = _network.ForBattalion(battalion);
                if (packet.OriginRegiment is { } regiment && _network.HasNode(regiment))
                {
                    Dispatch(
                        packet with
                        {
                            Destination = _network.ForRegiment(regiment),
                            Kind = DeliveryKind.CompanyToRegiment
                        },
                        from,
                        minute,
                        isDirectFallback: false);
                }
                else
                {
                    Dispatch(
                        packet with
                        {
                            Destination = _network.ForDivision(packet.OriginDivision),
                            Kind = DeliveryKind.CompanyToDivision
                        },
                        from,
                        minute,
                        isDirectFallback: true);
                }
                return;
            }

            case DeliveryKind.CompanyToRegiment:
            {
                var regiment = (Regiment)packet.Destination.Formation;
                if (!StoreCompanyReport(_regimentCompanyReports, regiment, packet.SourceCompany!, packet.CompanySnapshot!, minute))
                    return;

                Dispatch(
                    packet with
                    {
                        Destination = _network.ForDivision(packet.OriginDivision),
                        Kind = DeliveryKind.CompanyToDivision
                    },
                    _network.ForRegiment(regiment),
                    minute,
                    isDirectFallback: false);
                return;
            }

            case DeliveryKind.CompanyToDivision:
            {
                StoreCompanyReport(
                    _divisionCompanyReports,
                    packet.OriginDivision,
                    packet.SourceCompany!,
                    packet.CompanySnapshot!,
                    minute);
                return;
            }

            case DeliveryKind.BattalionToRegiment:
            {
                var regiment = (Regiment)packet.Destination.Formation;
                if (!StoreBattalionReport(_regimentBattalionReports, regiment, packet.OriginBattalion, packet.BattalionSnapshot!, minute))
                    return;

                Dispatch(
                    packet with
                    {
                        Destination = _network.ForDivision(packet.OriginDivision),
                        Kind = DeliveryKind.BattalionToDivision
                    },
                    _network.ForRegiment(regiment),
                    minute,
                    isDirectFallback: false);
                return;
            }

            case DeliveryKind.BattalionToDivision:
            {
                StoreBattalionReport(
                    _divisionBattalionReports,
                    packet.OriginDivision,
                    packet.OriginBattalion,
                    packet.BattalionSnapshot!,
                    minute);
                return;
            }
        }
    }

    private static bool StoreCompanyReport<TFormation>(
        Dictionary<TFormation, Dictionary<CompanyDeployment, TacticalCompanyStatusReport>> store,
        TFormation formation,
        CompanyDeployment source,
        TacticalCompanyStatusSnapshot snapshot,
        long minute)
        where TFormation : class
    {
        if (!store.TryGetValue(formation, out var reports))
        {
            reports = new Dictionary<CompanyDeployment, TacticalCompanyStatusReport>(
                ReferenceEqualityComparer.Instance);
            store.Add(formation, reports);
        }

        if (reports.TryGetValue(source, out var existing)
            && existing.Snapshot.ReportedHour >= snapshot.ReportedHour)
        {
            return false;
        }

        reports[source] = new TacticalCompanyStatusReport(snapshot, minute);
        return true;
    }

    private static bool StoreBattalionReport<TFormation>(
        Dictionary<TFormation, Dictionary<Battalion, TacticalBattalionStatusReport>> store,
        TFormation formation,
        Battalion source,
        TacticalBattalionStatusSnapshot snapshot,
        long minute)
        where TFormation : class
    {
        if (!store.TryGetValue(formation, out var reports))
        {
            reports = new Dictionary<Battalion, TacticalBattalionStatusReport>(
                ReferenceEqualityComparer.Instance);
            store.Add(formation, reports);
        }

        if (reports.TryGetValue(source, out var existing)
            && existing.Snapshot.ReportedHour >= snapshot.ReportedHour)
        {
            return false;
        }

        reports[source] = new TacticalBattalionStatusReport(snapshot, minute);
        return true;
    }

    internal IReadOnlyList<TacticalCompanyStatusReport> GetBattalionCompanyReports(Battalion battalion)
    {
        _network.ForBattalion(battalion);
        return GetCompanyReports(_battalionCompanyReports, battalion);
    }

    internal IReadOnlyList<TacticalCompanyStatusReport> GetRegimentCompanyReports(Regiment regiment)
    {
        _network.ForRegiment(regiment);
        return GetCompanyReports(_regimentCompanyReports, regiment);
    }

    internal IReadOnlyList<TacticalCompanyStatusReport> GetDivisionCompanyReports(Division division)
    {
        _network.ForDivision(division);
        return GetCompanyReports(_divisionCompanyReports, division);
    }

    internal bool TryGetDivisionCompanyReport(
        Division division,
        CompanyDeployment deployment,
        out TacticalCompanyStatusReport? report)
    {
        ArgumentNullException.ThrowIfNull(division);
        ArgumentNullException.ThrowIfNull(deployment);
        _network.ForDivision(division);

        if (!ReferenceEquals(deployment.Company.ParentBattalion?.ParentDivision, division)
            || !_divisionCompanyReports.TryGetValue(division, out var reports)
            || !reports.TryGetValue(deployment, out report))
        {
            report = null;
            return false;
        }

        return true;
    }

    internal IReadOnlyList<TacticalBattalionStatusReport> GetRegimentBattalionReports(Regiment regiment)
    {
        _network.ForRegiment(regiment);
        return GetBattalionReports(_regimentBattalionReports, regiment);
    }

    internal IReadOnlyList<TacticalBattalionStatusReport> GetDivisionBattalionReports(Division division)
    {
        _network.ForDivision(division);
        return GetBattalionReports(_divisionBattalionReports, division);
    }

    internal bool TryGetDivisionBattalionReport(
        Division division,
        Battalion battalion,
        out TacticalBattalionStatusReport? report)
    {
        ArgumentNullException.ThrowIfNull(division);
        ArgumentNullException.ThrowIfNull(battalion);
        _network.ForDivision(division);

        if (!ReferenceEquals(battalion.ParentDivision, division)
            || !_divisionBattalionReports.TryGetValue(division, out var reports)
            || !reports.TryGetValue(battalion, out report))
        {
            report = null;
            return false;
        }

        return true;
    }

    private static IReadOnlyList<TacticalCompanyStatusReport> GetCompanyReports<TFormation>(
        Dictionary<TFormation, Dictionary<CompanyDeployment, TacticalCompanyStatusReport>> store,
        TFormation formation)
        where TFormation : class
    {
        if (!store.TryGetValue(formation, out var reports) || reports.Count == 0)
            return Array.Empty<TacticalCompanyStatusReport>();

        return Array.AsReadOnly(
            reports.Values
                .OrderBy(r => r.Snapshot.BattalionId)
                .ThenBy(r => r.Snapshot.CompanyId)
                .ToArray());
    }

    private static IReadOnlyList<TacticalBattalionStatusReport> GetBattalionReports<TFormation>(
        Dictionary<TFormation, Dictionary<Battalion, TacticalBattalionStatusReport>> store,
        TFormation formation)
        where TFormation : class
    {
        if (!store.TryGetValue(formation, out var reports) || reports.Count == 0)
            return Array.Empty<TacticalBattalionStatusReport>();

        return Array.AsReadOnly(
            reports.Values
                .OrderBy(r => r.Snapshot.BattalionId)
                .ToArray());
    }

    private void ValidateTime(long minute)
    {
        if (minute < 0 || minute / 60 < _battle.Engagement.StartHour)
            throw new ArgumentOutOfRangeException(nameof(minute));

        if (_lastStepMinute is long previous && minute < previous)
            throw new InvalidOperationException("Communication time cannot move backwards.");
    }
}
```

---

## 3. src/WoF.Simulation/Military/Combat/Tactical/TacticalCommunicationNetwork.cs

### Bloc 1 — Champs d’index incrémental (lignes 81–82)

Remplacer :

```csharp
    private int _nextNodeId = 1;
    private int _nextLinkId = 1;
```

par :

```csharp
    private int _nextNodeId = 1;
    private int _nextLinkId = 1;
    private int _indexedDeploymentCount;

    private readonly HashSet<Battalion> _deployedBattalions =
        new(ReferenceEqualityComparer.Instance);

    private readonly HashSet<Regiment> _deployedRegiments =
        new(ReferenceEqualityComparer.Instance);
```

### Bloc 2 — `ForBattalion`, `ForRegiment`, `HasNode` et `EnsureDeploymentIndexCurrent` (lignes 108–144)

Remplacer `ForBattalion` et `ForRegiment` (lignes 108 à 144) par :

```csharp
    public TacticalCommunicationNode ForBattalion(
        Battalion battalion)
    {
        ArgumentNullException.ThrowIfNull(battalion);
        EnsureDeploymentIndexCurrent();

        if (battalion.ParentDivision is null
            || !_battle.Engagement.Participants.Contains(
                battalion.ParentDivision)
            || !_deployedBattalions.Contains(battalion))
        {
            throw new InvalidOperationException(
                "Battalion is outside this battle.");
        }

        return GetOrCreate(
            battalion,
            TacticalCommunicationNodeKind.Battalion);
    }

    public TacticalCommunicationNode ForRegiment(
        Regiment regiment)
    {
        ArgumentNullException.ThrowIfNull(regiment);
        EnsureDeploymentIndexCurrent();

        if (regiment.ParentDivision is null
            || !_battle.Engagement.Participants.Contains(regiment.ParentDivision)
            || !_deployedRegiments.Contains(regiment))
        {
            throw new InvalidOperationException("Regiment is outside this battle.");
        }

        return GetOrCreate(regiment, TacticalCommunicationNodeKind.Regiment);
    }

    internal bool HasNode(object formation)
    {
        ArgumentNullException.ThrowIfNull(formation);
        return _nodes.ContainsKey(formation);
    }

    private void EnsureDeploymentIndexCurrent()
    {
        var deployments = _battle.Deployments;
        if (_indexedDeploymentCount == deployments.Count)
            return;

        // TacticalBattle ajoute les déploiements sans les retirer : mise à jour incrémentale O(1) amorti.
        for (int i = _indexedDeploymentCount; i < deployments.Count; i++)
        {
            if (deployments[i].Company.ParentBattalion is { } battalion)
            {
                _deployedBattalions.Add(battalion);
                if (battalion.ParentRegiment is { } regiment)
                    _deployedRegiments.Add(regiment);
            }
        }

        _indexedDeploymentCount = deployments.Count;
    }
```

---

## 4. src/WoF.Simulation/Military/Combat/TacticalHourlyCombatOrchestrator.cs

### Bloc 3 — Activation et consultation du relais d’état (juste après `EnableAutomaticBattalionWithdrawals`, ligne 168)

Après l’accolade fermante de `EnableAutomaticBattalionWithdrawals` (ligne 168), ajouter :

```csharp
    private TacticalCommandStatusRelay? _commandStatusRelay;

    internal TacticalCommandStatusRelay? CommandStatus => _commandStatusRelay;

    internal TacticalCommandStatusPhaseResult? LastCommandStatusPhase =>
        _commandStatusRelay?.LastPhase;

    internal void EnableCommandStatusReporting(TacticalCommandStatusRelay relay)
    {
        ArgumentNullException.ThrowIfNull(relay);

        if (_lastCompletedHour is not null)
            throw new InvalidOperationException(
                "Command status reporting must be enabled before the first tactical hour.");

        if (!ReferenceEquals(relay.Battle, _battle))
            throw new InvalidOperationException(
                "Command status relay must belong to the same battle.");

        _commandStatusRelay = relay;
    }

    internal TacticalCommandStatusRelay EnableDefaultCommandStatusReporting(
        TacticalCommandCommunicationProfile? profile = null)
    {
        if (_lastCompletedHour is not null)
            throw new InvalidOperationException(
                "Command status reporting must be enabled before the first tactical hour.");

        var relay = TacticalCommandStatusRelay.CreateDefault(_battle, profile);
        _commandStatusRelay = relay;
        return relay;
    }
```

### Bloc 4 — Exécution en fin de `Run(long hour)` (lignes 883–895)

Remplacer :

```csharp
        if (_automaticWithdrawalCommander is not null)
        {
            LastBattalionWithdrawalPhase =
                _automaticWithdrawalCommander.EvaluateHour(
                    hour,
                    reactionPhase,
                    LastMovementPhase,
                    LastAutomaticReinforcementPhase,
                    _settings.BattalionAssessment!);
        }

        return result;
```

par :

```csharp
        if (_automaticWithdrawalCommander is not null)
        {
            LastBattalionWithdrawalPhase =
                _automaticWithdrawalCommander.EvaluateHour(
                    hour,
                    reactionPhase,
                    LastMovementPhase,
                    LastAutomaticReinforcementPhase,
                    _settings.BattalionAssessment!);
        }

        if (_commandStatusRelay is not null)
        {
            _commandStatusRelay.ProcessHour(
                hour,
                casualties,
                cohesionPhase,
                LastMovementPhase,
                ReactionExecution?.PendingMovements,
                LastBattalionAssessments,
                reactionPhase,
                LastBattalionWithdrawalPhase,
                GetBattalionWithdrawalStatus,
                _settings.BattalionAssessment);
        }

        return result;
```

---

## 5. src/WoF.Simulation/Military/Combat/EngagementSystem.cs

### Bloc 5 — Raccordement des renforts admis dans `TryAdmitReinforcement` (lignes 419–423)

Remplacer :

```csharp
        foreach (var placement in placements)
            EngagementBattleBuilder.PlacePreparedCompany(built, placement);

        ClearReinforcementWait(candidate);
```

par :

```csharp
        foreach (var placement in placements)
            EngagementBattleBuilder.PlacePreparedCompany(built, placement);

        registration?.Orchestrator.CommandStatus?.RegisterDivisionLinks(candidate);

        ClearReinforcementWait(candidate);
```

### Bloc 6 — Activation par défaut dans `AttachPreparedTacticalBattle` (lignes 1816–1821)

Remplacer :

```csharp
        if (settings.EnableAutomaticReinforcements)
        {
            EngagementBattleBuilder.AssignInitialBattalionMissions(built);
            orchestrator.EnableAutomaticBattalionWithdrawals(built);
        }
```

par :

```csharp
        if (settings.EnableAutomaticReinforcements)
        {
            EngagementBattleBuilder.AssignInitialBattalionMissions(built);
            orchestrator.EnableAutomaticBattalionWithdrawals(built);
        }

        orchestrator.EnableDefaultCommandStatusReporting();
```

---

## 6. Nouveau fichier : tests/WoF.Simulation.Tests/Combat/Tactical/TacticalCommandStatusRelayTests.cs

Créer ce nouveau fichier avec le contenu complet ci-dessous.

```csharp
using WoF.Simulation.Core;
using WoF.Simulation.Diplomacy;
using WoF.Simulation.Military;
using WoF.Simulation.Military.Combat;
using WoF.Simulation.Military.Combat.Losses;
using WoF.Simulation.Military.Combat.Tactical;
using WoF.Simulation.Military.Composition;
using WoF.Simulation.Military.Organization;
using WoF.Simulation.World;

namespace WoF.Simulation.Tests.Combat.Tactical;

public sealed class TacticalCommandStatusRelayTests
{
    private sealed record ManualScenario(
        TacticalBattle Battle,
        TacticalCommunicationNetwork Network,
        TacticalMessageRouter Router,
        TacticalCommandStatusRelay Relay,
        Division Friendly,
        Division Enemy,
        Regiment? Regiment,
        Battalion Battalion,
        CompanyDeployment Company,
        CompanyDeployment EnemyCompany,
        BattleSector Sector);

    private static ManualScenario CreateManualScenario(bool withRegiment, bool createBattalionNode = true, bool createRegimentNode = true)
    {
        var france = new Country(1, "France");
        var germany = new Country(2, "Germany");
        var province = new Province(1, "Plaine");

        var friendly = MakeDivision("France", france, province, withRegiment);
        var enemy = MakeDivision("Germany", germany, province, withRegiment);

        var diplomacy = new DiplomacySystem();
        diplomacy.DeclareWar(france, germany);

        var engagements = new EngagementSystem(diplomacy);
        engagements.DetectProvinceEngagements([friendly, enemy], currentHour: 1);
        var engagement = Assert.Single(engagements.ActiveEngagements);

        var field = new TacticalBattlefield();
        var sector = new BattleSector(1, "Secteur 1", TerrainType.Plains);
        field.AddSector(sector);

        var battle = new TacticalBattle(engagement, field);
        var battalion = friendly.Battalions[0];
        var company = battle.DeployCompany(battalion.Companies[0], sector, CompanyDeploymentRole.FrontLine);
        var enemyCompany = battle.DeployCompany(enemy.Battalions[0].Companies[0], sector, CompanyDeploymentRole.FrontLine);

        var network = new TacticalCommunicationNetwork(battle);
        network.ForCompany(company);
        if (createBattalionNode)
            network.ForBattalion(battalion);
        if (withRegiment && createRegimentNode)
            network.ForRegiment(battalion.ParentRegiment!);
        network.ForDivision(friendly);

        var router = new TacticalMessageRouter(network);
        var relay = new TacticalCommandStatusRelay(battle, network, router);

        return new ManualScenario(
            battle, network, router, relay,
            friendly, enemy, battalion.ParentRegiment, battalion,
            company, enemyCompany, sector);
    }

    private static Division MakeDivision(string name, Country country, Province province, bool withRegiment)
    {
        var division = new Division(
            name, province, fuel: 100, ammunition: 100, country: country,
            composition: new DivisionComposition(manpower: 100, infantryEquipment: 0, artillery: 0, tanks: 0));

        var battalion = new Battalion(1, "B1", BattalionType.Infantry);
        battalion.AddCompany(new Company(1, "C1", CompanyType.Infantry, new CompanyComposition(manpower: 100)));

        if (withRegiment)
        {
            var regiment = new Regiment(1, "R1");
            regiment.AddBattalion(battalion);
            division.AddRegiment(regiment);
        }
        else
        {
            division.AddBattalion(battalion);
        }

        division.EnableHierarchicalResources();
        return division;
    }

    private static TacticalCompanyStatusSnapshot CompanySnapshot(
        ManualScenario s, long hour, int available = 95, TacticalCohesionBand band = TacticalCohesionBand.Shaken) =>
        new(s.Battalion.Id, s.Company.Company.Id, s.Sector.Id, s.Company.Role,
            IsInTransit: false, available, band, hour);

    private static TacticalBattalionStatusSnapshot BattalionSnapshot(
        ManualScenario s, long hour,
        TacticalBattalionFrontState front = TacticalBattalionFrontState.RuptureConfirmed,
        TacticalBattalionWithdrawalStatus withdrawal = TacticalBattalionWithdrawalStatus.Withdrawing,
        int available = 95,
        double cohesion = 25.0) =>
        new(s.Battalion.Id, front, withdrawal, available, cohesion, hour);

    private static EngagementBattlePreparation Prepare(EngagementBattleTestScenario scenario)
    {
        Assert.True(EngagementBattleBuilder.TryBuild(
            scenario.Field, scenario.Battle, out var preparation, out _, scenario.Diplomacy));
        return preparation!;
    }

    private static void Relocate(
        EngagementBattleBuildResult built, CompanyDeployment deployment, BattleSector destination)
    {
        deployment.ApplyMovementArrival(destination, deployment.Role, isInTransit: false);
        built.Map.RelocateCompany(deployment, destination, built.Layout.GetCellCenter(destination));
    }

    [Fact]
    public void CompanyAndBattalionReportsFollowHierarchyWithExactMinutes()
    {
        var s = CreateManualScenario(withRegiment: true);
        var cNode = s.Network.ForCompany(s.Company);
        var bNode = s.Network.ForBattalion(s.Battalion);
        var rNode = s.Network.ForRegiment(s.Regiment!);
        var dNode = s.Network.ForDivision(s.Friendly);

        s.Network.AddDirectedLink(cNode, bNode, TacticalCommunicationMedium.Courier, delayMinutes: 12);
        s.Network.AddDirectedLink(bNode, rNode, TacticalCommunicationMedium.Courier, delayMinutes: 18);
        s.Network.AddDirectedLink(rNode, dNode, TacticalCommunicationMedium.FieldTelephone, delayMinutes: 25);
        // Un lien direct plus rapide existe, mais la chaîne hiérarchique passe par le régiment.
        s.Network.AddDirectedLink(bNode, dNode, TacticalCommunicationMedium.Radio, delayMinutes: 5);

        var companySnap = CompanySnapshot(s, hour: 1);
        Assert.True(s.Relay.PublishCompanyStatus(s.Company, companySnap, currentMinute: 60));
        Assert.Equal(1, s.Relay.PendingMessageCount);

        s.Relay.Step(71);
        Assert.Empty(s.Relay.GetBattalionCompanyReports(s.Battalion));
        Assert.Empty(s.Relay.GetRegimentCompanyReports(s.Regiment!));
        Assert.Empty(s.Relay.GetDivisionCompanyReports(s.Friendly));

        s.Relay.Step(72);
        var atBattalion = Assert.Single(s.Relay.GetBattalionCompanyReports(s.Battalion));
        Assert.Equal(72L, atBattalion.ReceivedMinute);
        Assert.Equal(companySnap, atBattalion.Snapshot);
        Assert.Empty(s.Relay.GetRegimentCompanyReports(s.Regiment!));
        Assert.Empty(s.Relay.GetDivisionCompanyReports(s.Friendly));

        s.Relay.Step(89);
        Assert.Empty(s.Relay.GetRegimentCompanyReports(s.Regiment!));
        Assert.Empty(s.Relay.GetDivisionCompanyReports(s.Friendly));

        s.Relay.Step(90);
        var atRegiment = Assert.Single(s.Relay.GetRegimentCompanyReports(s.Regiment!));
        Assert.Equal(90L, atRegiment.ReceivedMinute);
        Assert.Equal(companySnap, atRegiment.Snapshot);
        Assert.Empty(s.Relay.GetDivisionCompanyReports(s.Friendly));

        s.Relay.Step(114);
        Assert.Empty(s.Relay.GetDivisionCompanyReports(s.Friendly));

        // Un saut de minutes conserve la minute simulée exacte de réception (115, pas 130).
        s.Relay.Step(130);
        Assert.True(s.Relay.TryGetDivisionCompanyReport(s.Friendly, s.Company, out var atDivision));
        Assert.Equal(115L, atDivision!.ReceivedMinute);
        Assert.Equal(companySnap, atDivision.Snapshot);
        Assert.Equal(3L, s.Relay.DeliveredHopCount);
        Assert.Equal(0L, s.Relay.DirectFallbackHopCount);

        // Rapport de bataillon : Bataillon -> Régiment -> Division.
        var battalionSnap = BattalionSnapshot(s, hour: 2, withdrawal: TacticalBattalionWithdrawalStatus.Completed);
        Assert.True(battalionSnap.HasWithdrawn);
        Assert.True(s.Relay.PublishBattalionStatus(s.Battalion, battalionSnap, currentMinute: 130));

        s.Relay.Step(147);
        Assert.Empty(s.Relay.GetRegimentBattalionReports(s.Regiment!));
        Assert.Empty(s.Relay.GetDivisionBattalionReports(s.Friendly));

        s.Relay.Step(148);
        var regReport = Assert.Single(s.Relay.GetRegimentBattalionReports(s.Regiment!));
        Assert.Equal(148L, regReport.ReceivedMinute);
        Assert.Equal(battalionSnap, regReport.Snapshot);
        Assert.Empty(s.Relay.GetDivisionBattalionReports(s.Friendly));

        s.Relay.Step(200);
        Assert.True(s.Relay.TryGetDivisionBattalionReport(s.Friendly, s.Battalion, out var divReport));
        Assert.Equal(173L, divReport!.ReceivedMinute);
        Assert.Equal(battalionSnap, divReport.Snapshot);
        Assert.Equal(0L, s.Relay.DirectFallbackHopCount);
        Assert.Equal(0, s.Relay.PendingMessageCount);
    }

    [Fact]
    public void MissingIntermediateEchelonsFallBackDirectlyAsException()
    {
        // Cas 1 : aucun régiment affecté -> saut direct Bataillon -> Division.
        var noRegiment = CreateManualScenario(withRegiment: false);
        var c1 = noRegiment.Network.ForCompany(noRegiment.Company);
        var b1 = noRegiment.Network.ForBattalion(noRegiment.Battalion);
        var d1 = noRegiment.Network.ForDivision(noRegiment.Friendly);
        noRegiment.Network.AddDirectedLink(c1, b1, TacticalCommunicationMedium.Courier, delayMinutes: 10);
        noRegiment.Network.AddDirectedLink(b1, d1, TacticalCommunicationMedium.Courier, delayMinutes: 30);

        Assert.True(noRegiment.Relay.PublishCompanyStatus(
            noRegiment.Company, CompanySnapshot(noRegiment, hour: 1), currentMinute: 60));
        noRegiment.Relay.Step(120);

        Assert.Equal(70L, Assert.Single(noRegiment.Relay.GetBattalionCompanyReports(noRegiment.Battalion)).ReceivedMinute);
        Assert.True(noRegiment.Relay.TryGetDivisionCompanyReport(noRegiment.Friendly, noRegiment.Company, out var cDiv1));
        Assert.Equal(100L, cDiv1!.ReceivedMinute);
        Assert.Equal(1L, noRegiment.Relay.DirectFallbackHopCount);

        Assert.True(noRegiment.Relay.PublishBattalionStatus(
            noRegiment.Battalion, BattalionSnapshot(noRegiment, hour: 2), currentMinute: 120));
        noRegiment.Relay.Step(180);
        Assert.True(noRegiment.Relay.TryGetDivisionBattalionReport(noRegiment.Friendly, noRegiment.Battalion, out var bDiv1));
        Assert.Equal(150L, bDiv1!.ReceivedMinute);
        Assert.Equal(2L, noRegiment.Relay.DirectFallbackHopCount);

        // Cas 2 : nœud bataillon absent du réseau -> saut d'exception Compagnie -> Régiment -> Division.
        var noBattalionNode = CreateManualScenario(withRegiment: true, createBattalionNode: false, createRegimentNode: true);
        var c2 = noBattalionNode.Network.ForCompany(noBattalionNode.Company);
        var r2 = noBattalionNode.Network.ForRegiment(noBattalionNode.Regiment!);
        var d2 = noBattalionNode.Network.ForDivision(noBattalionNode.Friendly);
        noBattalionNode.Network.AddDirectedLink(c2, r2, TacticalCommunicationMedium.Courier, delayMinutes: 15);
        noBattalionNode.Network.AddDirectedLink(r2, d2, TacticalCommunicationMedium.Courier, delayMinutes: 20);

        Assert.True(noBattalionNode.Relay.PublishCompanyStatus(
            noBattalionNode.Company, CompanySnapshot(noBattalionNode, hour: 1), currentMinute: 60));
        noBattalionNode.Relay.Step(120);

        Assert.Equal(75L, Assert.Single(noBattalionNode.Relay.GetRegimentCompanyReports(noBattalionNode.Regiment!)).ReceivedMinute);
        Assert.True(noBattalionNode.Relay.TryGetDivisionCompanyReport(noBattalionNode.Friendly, noBattalionNode.Company, out var cDiv2));
        Assert.Equal(95L, cDiv2!.ReceivedMinute);
        Assert.Equal(1L, noBattalionNode.Relay.DirectFallbackHopCount);

        // Cas 3 : nœuds bataillon et régiment absents du réseau -> saut d'exception Compagnie -> Division.
        var directOnly = CreateManualScenario(withRegiment: true, createBattalionNode: false, createRegimentNode: false);
        var c3 = directOnly.Network.ForCompany(directOnly.Company);
        var d3 = directOnly.Network.ForDivision(directOnly.Friendly);
        directOnly.Network.AddDirectedLink(c3, d3, TacticalCommunicationMedium.Courier, delayMinutes: 40);

        Assert.True(directOnly.Relay.PublishCompanyStatus(
            directOnly.Company, CompanySnapshot(directOnly, hour: 1), currentMinute: 60));
        directOnly.Relay.Step(120);

        Assert.True(directOnly.Relay.TryGetDivisionCompanyReport(directOnly.Friendly, directOnly.Company, out var cDiv3));
        Assert.Equal(100L, cDiv3!.ReceivedMinute);
        Assert.Equal(1L, directOnly.Relay.DirectFallbackHopCount);
    }

    [Fact]
    public void BrokenLinkToExistingEchelonBlocksWithoutBypassAndAllowsRetryAfterRepair()
    {
        var s = CreateManualScenario(withRegiment: true);
        var bNode = s.Network.ForBattalion(s.Battalion);
        var rNode = s.Network.ForRegiment(s.Regiment!);
        var dNode = s.Network.ForDivision(s.Friendly);

        var bToR = s.Network.AddDirectedLink(bNode, rNode, TacticalCommunicationMedium.Courier, delayMinutes: 15);
        var rToD = s.Network.AddDirectedLink(rNode, dNode, TacticalCommunicationMedium.Courier, delayMinutes: 20);
        // Lien direct opérationnel : ne doit jamais court-circuiter un régiment existant.
        s.Network.AddDirectedLink(bNode, dNode, TacticalCommunicationMedium.Radio, delayMinutes: 5);

        s.Network.SetOperational(bToR, false);
        var firstSnap = BattalionSnapshot(s, hour: 1);
        Assert.False(s.Relay.PublishBattalionStatus(s.Battalion, firstSnap, currentMinute: 60));
        Assert.Equal(1L, s.Relay.RoutingFailureCount);
        Assert.Equal(0L, s.Relay.DirectFallbackHopCount);
        Assert.Equal(0, s.Relay.PendingMessageCount);

        // Après réparation, le rapport de la même heure 1 peut être publié.
        s.Network.SetOperational(bToR, true);
        Assert.True(s.Relay.PublishBattalionStatus(s.Battalion, firstSnap, currentMinute: 60));
        s.Relay.Step(100);
        Assert.True(s.Relay.TryGetDivisionBattalionReport(s.Friendly, s.Battalion, out var divFirst));
        Assert.Equal(95L, divFirst!.ReceivedMinute);

        // Coupure en vol du lien Régiment -> Division pour le second rapport.
        var secondSnap = BattalionSnapshot(s, hour: 2, withdrawal: TacticalBattalionWithdrawalStatus.Completed);
        Assert.True(s.Relay.PublishBattalionStatus(s.Battalion, secondSnap, currentMinute: 120));
        s.Relay.Step(135);
        Assert.Equal(2L, Assert.Single(s.Relay.GetRegimentBattalionReports(s.Regiment!)).Snapshot.ReportedHour);
        Assert.Equal(1, s.Relay.PendingMessageCount);

        s.Network.SetOperational(rToD, false);
        s.Relay.Step(200);
        Assert.Equal(1L, s.Relay.DroppedHopCount);
        Assert.True(s.Relay.TryGetDivisionBattalionReport(s.Friendly, s.Battalion, out var stillFirst));
        Assert.Equal(1L, stillFirst!.Snapshot.ReportedHour);
    }

    [Fact]
    public void OlderPacketIsIgnoredAndZeroPersonnelCompanyRemainsGhost()
    {
        var s = CreateManualScenario(withRegiment: true);
        var cNode = s.Network.ForCompany(s.Company);
        var bNode = s.Network.ForBattalion(s.Battalion);
        var rNode = s.Network.ForRegiment(s.Regiment!);
        var dNode = s.Network.ForDivision(s.Friendly);

        s.Network.AddDirectedLink(cNode, bNode, TacticalCommunicationMedium.Courier, delayMinutes: 5);
        s.Network.AddDirectedLink(bNode, rNode, TacticalCommunicationMedium.Courier, delayMinutes: 80);
        s.Network.AddDirectedLink(rNode, dNode, TacticalCommunicationMedium.FieldTelephone, delayMinutes: 10);

        // Paquets H1 sur le lien lent Bataillon -> Régiment (80 min).
        var companyH1 = CompanySnapshot(s, hour: 1, available: 90);
        var battalionH1 = BattalionSnapshot(s, hour: 1, available: 90);
        Assert.True(s.Relay.PublishCompanyStatus(s.Company, companyH1, currentMinute: 60));
        Assert.True(s.Relay.PublishBattalionStatus(s.Battalion, battalionH1, currentMinute: 60));
        s.Relay.Step(65); // Company H1 atteint le bataillon et part sur le lien lent (arrivée 145).

        // Lien rapide ajouté pour H2 : H2 arrive avant H1 au régiment et à la division.
        s.Network.AddDirectedLink(bNode, rNode, TacticalCommunicationMedium.FieldTelephone, delayMinutes: 2);
        var companyH2 = CompanySnapshot(s, hour: 2, available: 80);
        var battalionH2 = BattalionSnapshot(s, hour: 2, available: 80);
        Assert.True(s.Relay.PublishCompanyStatus(s.Company, companyH2, currentMinute: 120));
        Assert.True(s.Relay.PublishBattalionStatus(s.Battalion, battalionH2, currentMinute: 120));

        s.Relay.Step(137);
        Assert.Equal(2L, Assert.Single(s.Relay.GetRegimentCompanyReports(s.Regiment!)).Snapshot.ReportedHour);
        Assert.Equal(2L, Assert.Single(s.Relay.GetDivisionCompanyReports(s.Friendly)).Snapshot.ReportedHour);
        Assert.Equal(2L, Assert.Single(s.Relay.GetRegimentBattalionReports(s.Regiment!)).Snapshot.ReportedHour);
        Assert.Equal(2L, Assert.Single(s.Relay.GetDivisionBattalionReports(s.Friendly)).Snapshot.ReportedHour);
        Assert.Equal(2, s.Relay.PendingMessageCount); // Les deux paquets H1 lents sont encore en vol.

        long deliveredBeforeOld = s.Relay.DeliveredHopCount;
        s.Relay.Step(160);
        // Les deux paquets H1 arrivent au régiment (+2 sauts), sont ignorés et ne repartent pas à la division.
        Assert.Equal(deliveredBeforeOld + 2, s.Relay.DeliveredHopCount);
        Assert.Equal(2L, Assert.Single(s.Relay.GetRegimentCompanyReports(s.Regiment!)).Snapshot.ReportedHour);
        Assert.Equal(2L, Assert.Single(s.Relay.GetDivisionCompanyReports(s.Friendly)).Snapshot.ReportedHour);
        Assert.Equal(2L, Assert.Single(s.Relay.GetRegimentBattalionReports(s.Regiment!)).Snapshot.ReportedHour);
        Assert.Equal(2L, Assert.Single(s.Relay.GetDivisionBattalionReports(s.Friendly)).Snapshot.ReportedHour);

        // Présence fantôme : la compagnie perd tous ses hommes et ne peut plus émettre.
        EngagementBattleTestScenario.Empty(s.Company.Company);
        Assert.False(s.Relay.PublishCompanyStatus(s.Company, CompanySnapshot(s, hour: 3, available: 0), currentMinute: 180));
        Assert.False(s.Relay.PublishBattalionStatus(s.Battalion, BattalionSnapshot(s, hour: 3, available: 0), currentMinute: 180));

        s.Relay.Step(240);
        Assert.True(s.Relay.TryGetDivisionCompanyReport(s.Friendly, s.Company, out var ghostCompany));
        Assert.Equal(80, ghostCompany!.Snapshot.AvailablePersonnel);
        Assert.Equal(2L, ghostCompany.Snapshot.ReportedHour);
        Assert.True(s.Relay.TryGetDivisionBattalionReport(s.Friendly, s.Battalion, out var ghostBattalion));
        Assert.Equal(80, ghostBattalion!.Snapshot.AvailablePersonnel);
        Assert.Equal(2L, ghostBattalion.Snapshot.ReportedHour);
    }

    [Fact]
    public void CalmUnitsEmitNothingAndDivisionViewsStayIsolated()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(menPerCompany: 100, engine: engine, withRegiment: true);
        var built = scenario.System.AttachPreparedTacticalBattle(
            Prepare(scenario), new TacticalReactionMovementProfile(metersPerHour: 1_000_000));
        Assert.True(scenario.System.TryGetHourlyRegistration(scenario.Battle, out var registration));
        var orchestrator = registration!.Orchestrator;
        var relay = Assert.IsType<TacticalCommandStatusRelay>(orchestrator.CommandStatus);

        // H2 calme : aucun rapport publié, même pour les bataillons passant Unassigned -> Holding.
        engine.Tick();
        var phase = Assert.IsType<TacticalCommandStatusPhaseResult>(orchestrator.LastCommandStatusPhase);
        Assert.Equal(2L, phase.Hour);
        Assert.Equal(0, phase.CompanyReportsPublished);
        Assert.Equal(0, phase.BattalionReportsPublished);
        Assert.Equal(0, phase.DeliveredHops);
        Assert.Equal(0, relay.PendingMessageCount);
        Assert.Equal(0L, relay.Router.SearchCount);

        // Variation interne de cohésion dans la même bande (Healthy : 70 -> 73) sans perte ni mouvement.
        var quietCompany = built.Battle.GetBattalionDeployments(scenario.First.Battalions[0])[0];
        quietCompany.Company.Cohesion = 70.0;
        engine.Tick();
        var phase2 = Assert.IsType<TacticalCommandStatusPhaseResult>(orchestrator.LastCommandStatusPhase);
        Assert.Equal(3L, phase2.Hour);
        Assert.Equal(73.0, quietCompany.Company.Cohesion);
        Assert.Equal(0, phase2.CompanyReportsPublished);
        Assert.Equal(0, phase2.BattalionReportsPublished);
        Assert.Equal(0L, relay.Router.SearchCount);

        // Isolation entre camps : même après publication côté Second, First ne voit rien de Second.
        var secondBattalion = scenario.Second.Battalions[0];
        var secondCompany = built.Battle.GetBattalionDeployments(secondBattalion)[0];
        secondCompany.Company.Cohesion = 58.0; // Franchira Shaken -> Healthy (58 -> 61) à H4.
        engine.Tick(); // H4 : émis à min 240.
        engine.Tick(); // H5 : min 300 (Bataillon +20, Division +75 = 315 pas encore reçu).
        engine.Tick(); // H6 : min 360 -> reçu par Second.

        Assert.True(relay.TryGetDivisionCompanyReport(scenario.Second, secondCompany, out var secondReport));
        Assert.Equal(4L, secondReport!.Snapshot.ReportedHour);
        Assert.False(relay.TryGetDivisionCompanyReport(scenario.First, secondCompany, out _));
        Assert.False(relay.TryGetDivisionBattalionReport(scenario.First, secondBattalion, out _));
        Assert.Empty(relay.GetDivisionCompanyReports(scenario.First));

        // Division étrangère à la bataille rejetée par référence.
        var other = CreateManualScenario(withRegiment: true);
        Assert.Throws<InvalidOperationException>(() => relay.GetDivisionBattalionReports(other.Friendly));
        Assert.Throws<InvalidOperationException>(() => relay.TryGetDivisionBattalionReport(other.Friendly, other.Battalion, out _));

        // Aucune référence vers des objets militaires vivants dans les rapports exposés.
        Type[] liveTypes = [typeof(Company), typeof(CompanyDeployment), typeof(Battalion), typeof(Regiment), typeof(Division), typeof(BattleSector)];
        Type[] exposedTypes = [typeof(TacticalCompanyStatusSnapshot), typeof(TacticalCompanyStatusReport), typeof(TacticalBattalionStatusSnapshot), typeof(TacticalBattalionStatusReport)];
        foreach (var exposed in exposedTypes)
        {
            Assert.DoesNotContain(exposed.GetProperties(), p => liveTypes.Contains(p.PropertyType));
        }
    }

    [Fact]
    public void PreparedBattleRelaysWithdrawalAndReinforcementWithDelaysWhilePreservingInitiative()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(menPerCompany: 100, engine: engine, withRegiment: true);
        var built = scenario.System.AttachPreparedTacticalBattle(
            Prepare(scenario), new TacticalReactionMovementProfile(metersPerHour: 1_000_000));
        Assert.True(scenario.System.TryGetHourlyRegistration(scenario.Battle, out var registration));
        var orchestrator = registration!.Orchestrator;
        var relay = Assert.IsType<TacticalCommandStatusRelay>(orchestrator.CommandStatus);

        // Préparer First (avec régiment) et Second (sans régiment) sans réserve pour décrochage rapide.
        var firstBattalion = scenario.First.Battalions[0];
        var firstRegiment = firstBattalion.ParentRegiment!;
        var firstUnits = built.Battle.GetBattalionDeployments(firstBattalion);
        var firstReserve = Assert.Single(firstUnits, d => d.Role == CompanyDeploymentRole.Reserve);
        var firstFront = firstUnits.First(d => d.Role == CompanyDeploymentRole.FrontLine);
        Relocate(built, firstReserve, firstFront.Sector);
        firstReserve.ApplyMovementArrival(firstFront.Sector, CompanyDeploymentRole.FrontLine);

        var secondBattalion = scenario.Second.Battalions[0];
        Assert.Null(secondBattalion.ParentRegiment);
        var secondUnits = built.Battle.GetBattalionDeployments(secondBattalion);
        var secondReserve = Assert.Single(secondUnits, d => d.Role == CompanyDeploymentRole.Reserve);
        var secondFront = secondUnits.First(d => d.Role == CompanyDeploymentRole.FrontLine);
        Relocate(built, secondReserve, secondFront.Sector);
        secondReserve.ApplyMovementArrival(secondFront.Sector, CompanyDeploymentRole.FrontLine);

        // Renfort ami avec régiment qui rejoindra la bataille à H2.
        var reinforcement = EngagementBattleTestScenario.Formation(
            scenario.Border, scenario.Red, menPerCompany: 20, companiesPerBattalion: 1, withRegiment: true);
        engine.AddDivision(reinforcement);
        Assert.True(reinforcement.TryStartMovement(scenario.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));

        engine.Tick(); // H2 : admission du renfort + déploiement de sa compagnie.
        var reinforcementBattalion = reinforcement.Battalions[0];
        var reinforcementRegiment = reinforcementBattalion.ParentRegiment!;
        var reinforcementUnit = Assert.Single(built.Battle.GetBattalionDeployments(reinforcementBattalion));
        // L'index incrémental du réseau reconnaît immédiatement le bataillon/régiment nouvellement déployé.
        Assert.Equal(TacticalCommunicationNodeKind.Battalion, relay.Network.ForBattalion(reinforcementBattalion).Kind);
        Assert.Equal(TacticalCommunicationNodeKind.Regiment, relay.Network.ForRegiment(reinforcementRegiment).Kind);

        // À H3, la compagnie de renfort franchit Shaken -> Healthy (58 -> 61) et First/Second subissent leur 1re heure critique.
        // Cohésion 10 -> 13 -> 16 -> 19 reste dans la bande Critical (< 30) : les rapports de firstFront à H4 et H5
        // proviennent donc uniquement du départ en transit puis de l'arrivée en réserve.
        reinforcementUnit.Company.Cohesion = 58.0;
        foreach (var u in firstUnits) u.Company.Cohesion = 10.0;
        foreach (var u in secondUnits) u.Company.Cohesion = 10.0;
        engine.Tick(); // H3 (min 180)

        // Aucune livraison instantanée à H3.
        Assert.Empty(relay.GetBattalionCompanyReports(reinforcementBattalion));
        Assert.False(relay.TryGetDivisionCompanyReport(reinforcement, reinforcementUnit, out _));
        Assert.False(relay.TryGetDivisionBattalionReport(scenario.First, firstBattalion, out _));
        Assert.False(relay.TryGetDivisionBattalionReport(scenario.Second, secondBattalion, out _));

        // À H4 (min 240) : 2e heure critique (13 -> 16 < 30) -> décrochage autonome des deux bataillons (initiative locale).
        engine.Tick(); // H4 (min 240)

        Assert.Equal(TacticalBattalionWithdrawalStatus.Withdrawing, orchestrator.GetBattalionWithdrawalStatus(firstBattalion));
        Assert.Equal(TacticalBattalionWithdrawalStatus.Withdrawing, orchestrator.GetBattalionWithdrawalStatus(secondBattalion));

        // Rapport de compagnie du renfort (émis à H3 = 180) : Bataillon (+20 = 200) et Régiment (+45 = 225) l'ont à H4,
        // mais la Division (+75 = 255) ne l'a PAS encore à H4 !
        Assert.Equal(200L, Assert.Single(relay.GetBattalionCompanyReports(reinforcementBattalion)).ReceivedMinute);
        Assert.Equal(225L, Assert.Single(relay.GetRegimentCompanyReports(reinforcementRegiment)).ReceivedMinute);
        Assert.False(relay.TryGetDivisionCompanyReport(reinforcement, reinforcementUnit, out _));

        // À H4, le QG divisionnaire ne sait pas encore que le bataillon vient de passer Withdrawing à H4 :
        // il reçoit seulement l'état Threatened de H3 (180 + 55 = 235).
        Assert.True(relay.TryGetDivisionBattalionReport(scenario.First, firstBattalion, out var firstAtH4));
        Assert.Equal(3L, firstAtH4!.Snapshot.ReportedHour);
        Assert.Equal(235L, firstAtH4.ReceivedMinute);
        Assert.Equal(TacticalBattalionWithdrawalStatus.Idle, firstAtH4.Snapshot.WithdrawalStatus);

        // H5 (min 300) : les deux bataillons arrivent en zone arrière (Completed à H5).
        engine.Tick(); // H5 (min 300)
        Assert.Equal(TacticalBattalionWithdrawalStatus.Completed, orchestrator.GetBattalionWithdrawalStatus(firstBattalion));
        Assert.Equal(TacticalBattalionWithdrawalStatus.Completed, orchestrator.GetBattalionWithdrawalStatus(secondBattalion));

        // La compagnie de front (déjà Critical depuis H3) a signalé son départ en transit à H4 (reçu par le bataillon à 260).
        var frontTransitAtBattalion = Assert.Single(
            relay.GetBattalionCompanyReports(firstBattalion),
            r => r.Snapshot.CompanyId == firstFront.Company.Id);
        Assert.Equal(4L, frontTransitAtBattalion.Snapshot.ReportedHour);
        Assert.Equal(260L, frontTransitAtBattalion.ReceivedMinute);
        Assert.True(frontTransitAtBattalion.Snapshot.IsInTransit);

        // La division du renfort reçoit enfin le rapport de compagnie de H3 à la minute 255.
        Assert.True(relay.TryGetDivisionCompanyReport(reinforcement, reinforcementUnit, out var reinforcementDivReport));
        Assert.Equal(3L, reinforcementDivReport!.Snapshot.ReportedHour);
        Assert.Equal(255L, reinforcementDivReport.ReceivedMinute);
        Assert.Equal(TacticalCohesionBand.Healthy, reinforcementDivReport.Snapshot.CohesionBand);

        // À H5, les QG divisionnaires reçoivent Withdrawing (de H4, minute 240 + 55 = 295) et PAS encore Completed (de H5).
        Assert.Equal(265L, Assert.Single(relay.GetRegimentBattalionReports(firstRegiment)).ReceivedMinute);
        Assert.True(relay.TryGetDivisionBattalionReport(scenario.First, firstBattalion, out var firstAtH5));
        Assert.Equal(4L, firstAtH5!.Snapshot.ReportedHour);
        Assert.Equal(295L, firstAtH5.ReceivedMinute);
        Assert.Equal(TacticalBattalionWithdrawalStatus.Withdrawing, firstAtH5.Snapshot.WithdrawalStatus);
        Assert.False(firstAtH5.Snapshot.HasWithdrawn);

        // H6 (min 360) : les deux divisions reçoivent Completed (émis à H5 = 300, reçu à 355).
        engine.Tick(); // H6 (min 360)
        // L'arrivée de firstFront en réserve à H5 (sans changement de bande) a été reçue par son bataillon à 320.
        var frontArrivedAtBattalion = Assert.Single(
            relay.GetBattalionCompanyReports(firstBattalion),
            r => r.Snapshot.CompanyId == firstFront.Company.Id);
        Assert.Equal(5L, frontArrivedAtBattalion.Snapshot.ReportedHour);
        Assert.Equal(320L, frontArrivedAtBattalion.ReceivedMinute);
        Assert.Equal(CompanyDeploymentRole.Reserve, frontArrivedAtBattalion.Snapshot.Role);
        Assert.False(frontArrivedAtBattalion.Snapshot.IsInTransit);

        Assert.True(relay.TryGetDivisionBattalionReport(scenario.First, firstBattalion, out var firstAtH6));
        Assert.Equal(5L, firstAtH6!.Snapshot.ReportedHour);
        Assert.Equal(355L, firstAtH6.ReceivedMinute);
        Assert.True(firstAtH6.Snapshot.HasWithdrawn);

        Assert.True(relay.TryGetDivisionBattalionReport(scenario.Second, secondBattalion, out var secondAtH6));
        Assert.Equal(5L, secondAtH6!.Snapshot.ReportedHour);
        Assert.Equal(355L, secondAtH6.ReceivedMinute);
        Assert.True(secondAtH6.Snapshot.HasWithdrawn);
        Assert.True(relay.DirectFallbackHopCount > 0);
    }

    [Fact]
    public void CasualtyWithoutCohesionBandChangeTriggersCompanyStatusReport()
    {
        var s = CreateManualScenario(withRegiment: true);
        var relay = TacticalCommandStatusRelay.CreateDefault(s.Battle);

        // 1 blessé sur 100 hommes : la cohésion reste dans Healthy (100 -> 98,5), mais la perte déclenche le rapport.
        var loss = new PersonnelCasualtyReport(KilledInAction: 0, WoundedInAction: 1, MissingOrCaptured: 0);
        s.Company.Company.Composition!.Manpower.ApplyCasualties(loss);
        var casualties = new TacticalCasualtyPhaseResult(
            Hour: 1,
            Companies: [new TacticalCompanyCasualtyApplication(s.Company, loss, AvailableBefore: 100, AvailableAfter: 99)]);
        var cohesion = new TacticalCohesionPhaseResult(
            Hour: 1,
            Companies: [new TacticalCohesionCompanyReport(s.Company, 100.0, 1.5, 0.0, 0.0, 98.5)]);
        s.Company.Company.Cohesion = 98.5;

        var phase = relay.ProcessHour(
            hour: 1,
            casualties: casualties,
            cohesionPhase: cohesion,
            movementPhase: null,
            pendingMovements: null,
            battalionAssessments: Array.Empty<TacticalBattalionAssessment>(),
            reactionPhase: null,
            withdrawalPhase: null,
            getWithdrawalStatus: _ => TacticalBattalionWithdrawalStatus.Idle,
            assessmentProfile: null);

        Assert.Equal(1, phase.CompanyReportsPublished);
        Assert.Equal(0, phase.DeliveredHops);
        Assert.False(relay.TryGetDivisionCompanyReport(s.Friendly, s.Company, out _));

        relay.Step(135); // 60 + 20 + 25 + 30 = 135
        Assert.True(relay.TryGetDivisionCompanyReport(s.Friendly, s.Company, out var report));
        Assert.Equal(99, report!.Snapshot.AvailablePersonnel);
        Assert.Equal(TacticalCohesionBand.Healthy, report.Snapshot.CohesionBand);
        Assert.Equal(135L, report.ReceivedMinute);
    }
}
```

---

## 7. Entrée à ajouter à la fin de Journaux_Dev.md

Ajouter ce bloc à la fin de `Journaux_Dev.md` (en laissant `# COMMIT #` vide ; il sera complété lors de la saisie suivante).

```markdown
# COMMIT #
**Étape 2a — Chaîne de remontée événementielle d’état ami vers le QG divisionnaire**

Pour permettre au futur commandement divisionnaire (Étape 2b) de décider d’une retraite uniquement à partir de ce qu’il sait, cette itération installe la chaîne montante événementielle et datée des rapports d’état des forces amies (`Compagnie → Bataillon → Régiment → Division`), avec délais de transmission, saut direct exceptionnel en l’absence d’un échelon intermédiaire, et préservation intégrale de l’initiative locale des échelons subordonnés.

**Règle et modifications**

`TacticalCommandStatusRelay` est introduit dans le moteur tactique et s’appuie directement sur `TacticalCommunicationNetwork` et `TacticalMessageRouter` (sans créer un second graphe ni un second algorithme de routage). Il expose deux flux de rapports immuables et datés, sans aucune référence vers un objet militaire vivant : `TacticalCompanyStatusReport` (suivant `Compagnie → Bataillon → Régiment → Division`) et `TacticalBattalionStatusReport` (suivant `Bataillon → Régiment → Division`). Lorsque l’échelon intermédiaire manque (`Battalion.ParentRegiment is null`, ou nœud intermédiaire absent du réseau via `TacticalCommunicationNetwork.HasNode`), le relais effectue un saut direct d’exception vers l’échelon supérieur existant et incrémente `DirectFallbackHopCount`. En revanche, si l’échelon existe dans le réseau mais que sa liaison est coupée, aucun court-circuit n’est tenté (`RoutingFailureCount` ou `DroppedHopCount`). À chaque échelon récepteur, tout paquet plus ancien ou redondant (`ReportedHour <= existant`) est ignoré sans être relayé ; une compagnie ou un bataillon sans personnel disponible (`AvailablePersonnel <= 0`) ne peut plus émettre, ce qui préserve la « présence fantôme » du dernier rapport connu.

Pour tenir la montée en charge sur des milliers de compagnies, `TacticalCommandStatusRelay.ProcessHour` est strictement événementiel ($O(\text{changements})$) : il exécute d’abord `Step(hour * 60)` pour livrer les paquets échus des heures précédentes (empêchant toute livraison instantanée dans l’heure courante), puis ne publie une compagnie qu’en cas de perte humaine appliquée (`Casualties.Total > 0`), de mouvement démarré (`IssuedHour == hour`) ou achevé (`LastMovementPhase.Completed`), ou de franchissement d’un palier de cohésion (`TacticalCohesionBand`), et ne publie un bataillon qu’en cas de changement d’état de front (hors prise de mission calme initiale `Unassigned → Holding` sans demande à H1), de nouvelle demande ou de transition dans `LastBattalionWithdrawalPhase.Transitions`. En parallèle, `TacticalCommunicationNetwork` remplace les parcours linéaires `_battle.Deployments.Any(...)` de `ForBattalion` et `ForRegiment` par un index incrémental `EnsureDeploymentIndexCurrent()` synchronisé sur `_battle.Deployments.Count` ($O(1)$ amorti) et ajoute `HasNode(object)`.

`TacticalHourlyCombatOrchestrator` expose `EnableCommandStatusReporting`, `EnableDefaultCommandStatusReporting`, `CommandStatus` et `LastCommandStatusPhase`, et appelle `ProcessHour` à la fin de `Run(long hour)` après l’évaluation du décrochage. `EngagementSystem.AttachPreparedTacticalBattle` active la remontée par défaut (`TacticalCommandCommunicationProfile.CreateDefault()` en `Courier` : 20 min compagnie → bataillon, 25 min bataillon → régiment, 30 min régiment → division, 55 min pour le saut direct bataillon → division), et `TryAdmitReinforcement` raccorde en $O(\text{compagnies du renfort})$ les liens hiérarchiques de toute division de renfort admise via `RegisterDivisionLinks`. Aucune règle de tir, de mouvement ni d’initiative locale n’est bloquée ou modifiée.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
|---|---|
| `CompanyAndBattalionReportsFollowHierarchyWithExactMinutes` | Vérifier les minutes exactes de réception sur `Compagnie → Bataillon → Régiment → Division` et `Bataillon → Régiment → Division`, y compris face à un lien direct plus rapide et lors d’un saut de minutes. |
| `MissingIntermediateEchelonsFallBackDirectlyAsException` | Vérifier le saut direct d’exception sans régiment affecté (`Bataillon → Division`) ainsi que sans nœud bataillon ou régiment dans le réseau (`DirectFallbackHopCount`). |
| `BrokenLinkToExistingEchelonBlocksWithoutBypassAndAllowsRetryAfterRepair` | Vérifier qu’une liaison coupée vers un échelon existant bloque le message sans court-circuit, qu’une coupure en vol fait tomber le segment (`DroppedHopCount`) et qu’un réessai réussit après réparation. |
| `OlderPacketIsIgnoredAndZeroPersonnelCompanyRemainsGhost` | Vérifier la non-régression d’un paquet ancien arrivé tardivement et la présence fantôme lorsqu’une compagnie ou un bataillon tombe à effectif nul. |
| `CalmUnitsEmitNothingAndDivisionViewsStayIsolated` | Vérifier le coût nul sur les unités calmes (y compris à H1 et lors d’une variation de cohésion dans la même bande), l’isolation stricte entre divisions et l’absence de références militaires vivantes dans les rapports. |
| `PreparedBattleRelaysWithdrawalAndReinforcementWithDelaysWhilePreservingInitiative` | Prouver de bout en bout sur une bataille préparée le décrochage autonome (initiative locale), les délais horaires exacts jusqu’aux QG (avec régiment et en saut direct), les déclencheurs de départ/arrivée de mouvement et le raccordement automatique d’un renfort admis en cours de bataille. |
| `CasualtyWithoutCohesionBandChangeTriggersCompanyStatusReport` | Vérifier qu’une perte humaine déclenche la publication d’un rapport de compagnie même lorsque la cohésion reste dans la bande `Healthy`. |
```

---

## 8. Pré-vérification des blocs en copie isolée (16 décembre 2026)

Sur une archive isolée de `40eff644a00000a0784d105236c51612847e492f` complétée par les cinq fichiers C# ci-dessus, sous Debian WSL avec le SDK `.NET 10.0.401` (`global.json`) et restauration hors ligne :

- **Build Release (`PrototypeWoF.slnx`) :** 0 avertissement, 0 erreur.
- **Tests ciblés (`TacticalCommandStatusRelayTests`) :** 7 réussis, 0 échec, 0 ignoré.
- **Suite complète (`PrototypeWoF.slnx`) :** 1 232 réussis, 0 échec, 0 ignoré.
- **Mutations jetables :** 24 compilées, **24 détectées, 0 survivante** (couvrant les 4 fichiers de code : chaîne régimentaire, frontière `<=`, `DueMinute`, sauts directs d’exception, compteur `DirectFallbackHopCount`, coupure sans court-circuit, coupure en vol, réessai après réparation, non-régression compagnies/bataillons, présence fantôme compagnies/bataillons, garde `initialQuietHolding`, palier de cohésion, pertes humaines, mouvements démarrés/achevés, validation divisionnaire, non-livraison instantanée, activation dans `AttachPreparedTacticalBattle`, raccordement des renforts dans `TryAdmitReinforcement`, mise à jour incrémentale de `TacticalCommunicationNetwork` et appel dans `Orchestrator.Run`).
- **Après restauration des sources :** build Release (0 avertissement, 0 erreur) et 1 232/1 232 tests réussis.
