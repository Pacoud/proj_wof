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

           if (!ReferenceEquals(next.Packet.OriginDivision.CurrentEngagement, _battle.Engagement)
                || (next.Packet.SourceCompany is { } sourceCompany && !_battle.ContainsDeployment(sourceCompany))
                || !_network.IsAvailable(next.Link))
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