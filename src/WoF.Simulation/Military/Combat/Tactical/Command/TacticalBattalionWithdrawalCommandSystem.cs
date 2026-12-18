using WoF.Simulation.Military.Organization;

namespace WoF.Simulation.Military.Combat.Tactical;

internal enum TacticalBattalionWithdrawalStatus
{
    Idle,
    WaitingReinforcement,
    ObservingAfterReinforcement,
    Withdrawing,
    Completed,
    Blocked,
    Interrupted
}

internal enum TacticalBattalionWithdrawalTransitionKind
{
    ReinforcementApproved,
    ReinforcementUnavailable,
    ReinforcementArrived,
    ReinforcementInterrupted,
    SectorRecovered,
    WithdrawalStarted,
    WithdrawalBlocked,
    WithdrawalCompleted,
    WithdrawalInterrupted
}

internal sealed record TacticalBattalionWithdrawalTransition(
    long Hour,
    Battalion Battalion,
    TacticalBattalionWithdrawalTransitionKind Kind);

internal sealed record TacticalBattalionWithdrawalPhaseResult(
    long Hour,
    IReadOnlyList<TacticalBattalionWithdrawalTransition> Transitions);

/// <summary>
/// Orchestre le décrochage collectif d'un bataillon après échec d'un renfort
/// ou en rupture confirmée sans réserve disponible.
///
/// Conçu pour un grand nombre de compagnies : coût O(1) pour chaque bataillon
/// calme (aucun parcours de grille ni d'unités tant qu'aucun repli n'est actif).
/// Délègue toute validation et exécution de mouvement à TacticalReactionExecutionState.
/// </summary>
internal sealed class TacticalBattalionWithdrawalCommandSystem
{
    private const int PostReinforcementConfirmationHours = 2;

    private sealed class BattalionTracking
    {
        internal TacticalBattalionWithdrawalStatus Status;
        internal TacticalSectorMovementOrder? Reinforcement;
        internal int? CriticalAfterArrival;
        internal BattleSector[]? RearTargets;
    }

    private readonly EngagementBattleBuildResult _built;
    private readonly TacticalBattle _battle;
    private readonly TacticalReactionExecutionState _movements;
    private readonly EngagementDeploymentZones _zones;
    private readonly Dictionary<Battalion, BattalionTracking> _states =
        new(ReferenceEqualityComparer.Instance);

    private readonly (int Id, TacticalPoint Center)[] _enteringRearSectors;
    private readonly (int Id, TacticalPoint Center)[] _facingRearSectors;
    private readonly HashSet<int> _enteringRearSet;
    private readonly HashSet<int> _facingRearSet;

    internal TacticalBattalionWithdrawalPhaseResult? LastPhase { get; private set; }

    internal TacticalBattalionWithdrawalCommandSystem(
        EngagementBattleBuildResult built,
        TacticalReactionExecutionState movements)
    {
        ArgumentNullException.ThrowIfNull(built);
        ArgumentNullException.ThrowIfNull(movements);

        if (!ReferenceEquals(built.Battle, movements.Battle))
            throw new InvalidOperationException("Withdrawal commander requires matching battle services.");

        _zones = built.InitialZones
            ?? throw new InvalidOperationException("Automatic battalion withdrawal requires initial deployment zones.");

        _built = built;
        _battle = built.Battle;
        _movements = movements;

        _enteringRearSet = _zones.EnteringRearSectorIds.ToHashSet();
        _facingRearSet = _zones.FacingRearSectorIds.ToHashSet();
        _enteringRearSectors = IndexRearGrandSectors(_built.Layout, _zones.EnteringRearSectorIds);
        _facingRearSectors = IndexRearGrandSectors(_built.Layout, _zones.FacingRearSectorIds);
    }

    internal TacticalBattalionWithdrawalStatus GetStatus(Battalion battalion)
    {
        ArgumentNullException.ThrowIfNull(battalion);
        return _states.TryGetValue(battalion, out var tracking)
            ? tracking.Status
            : TacticalBattalionWithdrawalStatus.Idle;
    }

    internal TacticalBattalionWithdrawalPhaseResult EvaluateHour(
        long hour,
        TacticalBattalionReactionPhaseResult? reactionPhase,
        TacticalMovementPhaseResult? movementPhase,
        TacticalAutomaticReinforcementPhaseResult? reinforcementPhase,
        TacticalBattalionAssessmentProfile assessmentProfile)
    {
        ArgumentNullException.ThrowIfNull(assessmentProfile);

        if (reactionPhase is null || !_battle.Engagement.IsActive)
        {
            var empty = new TacticalBattalionWithdrawalPhaseResult(
                hour, Array.Empty<TacticalBattalionWithdrawalTransition>());
            LastPhase = empty;
            return empty;
        }

        Dictionary<TacticalSectorMovementOrder, TacticalMovementOutcome>? completedByOrder = null;
        if (movementPhase is { Completed.Count: > 0 })
        {
            completedByOrder = new Dictionary<TacticalSectorMovementOrder, TacticalMovementOutcome>(
                movementPhase.Completed.Count, ReferenceEqualityComparer.Instance);
            foreach (var completion in movementPhase.Completed)
                completedByOrder[completion.Order] = completion.Outcome;
        }

        Dictionary<TacticalBattalionReactionRequest, TacticalAutomaticReinforcementDecision>? decisionsByRequest = null;
        if (reinforcementPhase is { Decisions.Count: > 0 })
        {
            decisionsByRequest = new Dictionary<TacticalBattalionReactionRequest, TacticalAutomaticReinforcementDecision>(
                reinforcementPhase.Decisions.Count, ReferenceEqualityComparer.Instance);
            foreach (var decision in reinforcementPhase.Decisions)
                decisionsByRequest[decision.Request] = decision;
        }

        Dictionary<Battalion, List<CompanyDeployment>>? unitsByBattalion = null;
        HashSet<BattleSector>? occupiedSectors = null;
        List<TacticalBattalionWithdrawalTransition>? transitions = null;

        List<CompanyDeployment> GetUnits(Battalion battalion)
        {
            if (unitsByBattalion is null)
            {
                unitsByBattalion = new Dictionary<Battalion, List<CompanyDeployment>>(
                    ReferenceEqualityComparer.Instance);
                foreach (var deployment in _battle.Deployments)
                {
                    var parent = deployment.Company.ParentBattalion!;
                    if (!unitsByBattalion.TryGetValue(parent, out var list))
                    {
                        list = new List<CompanyDeployment>(4);
                        unitsByBattalion.Add(parent, list);
                    }
                    list.Add(deployment);
                }
            }

            return unitsByBattalion.TryGetValue(battalion, out var found)
                ? found
                : new List<CompanyDeployment>(0);
        }

        void Record(Battalion battalion, TacticalBattalionWithdrawalTransitionKind kind)
        {
            transitions ??= new List<TacticalBattalionWithdrawalTransition>();
            transitions.Add(new TacticalBattalionWithdrawalTransition(hour, battalion, kind));
        }

        foreach (var report in reactionPhase.Battalions)
        {
            var battalion = report.Battalion;
            bool hasState = _states.TryGetValue(battalion, out var state);

            // Chemin rapide O(1) pour les bataillons sans crise ni repli en cours.
            if (!hasState
                && report.State != TacticalBattalionFrontState.RuptureConfirmed
                && report.NewRequest?.Type != TacticalBattalionReactionType.Reinforce)
            {
                continue;
            }

            if (hasState && state!.Status is TacticalBattalionWithdrawalStatus.Completed
                or TacticalBattalionWithdrawalStatus.Interrupted)
            {
                continue;
            }

            if (hasState && state!.Status == TacticalBattalionWithdrawalStatus.Withdrawing)
            {
                var units = GetUnits(battalion);
                if (HasTransit(units))
                    continue;

                bool arrived = IsSafelyInRear(battalion, units, state.RearTargets);
                state.RearTargets = null;
                state.Status = arrived
                    ? TacticalBattalionWithdrawalStatus.Completed
                    : TacticalBattalionWithdrawalStatus.Interrupted;
                Record(battalion, arrived
                    ? TacticalBattalionWithdrawalTransitionKind.WithdrawalCompleted
                    : TacticalBattalionWithdrawalTransitionKind.WithdrawalInterrupted);
                continue;
            }

            state ??= GetOrCreateState(battalion);

            if (report.NewRequest is { Type: TacticalBattalionReactionType.Reinforce } reinforceRequest)
            {
                TacticalAutomaticReinforcementDecision? decision = null;
                decisionsByRequest?.TryGetValue(reinforceRequest, out decision);

                if (decision?.Movement is { } order)
                {
                    state.Reinforcement = order;
                    state.CriticalAfterArrival = null;
                    state.Status = TacticalBattalionWithdrawalStatus.WaitingReinforcement;
                    Record(battalion, TacticalBattalionWithdrawalTransitionKind.ReinforcementApproved);
                }
                else
                {
                    state.Reinforcement = null;
                    Record(battalion, TacticalBattalionWithdrawalTransitionKind.ReinforcementUnavailable);
                }
            }

            if (state.Reinforcement is { } activeReinforcement)
            {
                if (completedByOrder is null
                    || !completedByOrder.TryGetValue(activeReinforcement, out var outcome))
                {
                    continue;
                }

                state.Reinforcement = null;
                if (outcome == TacticalMovementOutcome.Arrived)
                {
                    state.CriticalAfterArrival = 0;
                    state.Status = TacticalBattalionWithdrawalStatus.ObservingAfterReinforcement;
                    Record(battalion, TacticalBattalionWithdrawalTransitionKind.ReinforcementArrived);
                    continue; // L'heure d'arrivée ne compte pas comme heure d'observation.
                }

                state.Status = TacticalBattalionWithdrawalStatus.Idle;
                Record(battalion, TacticalBattalionWithdrawalTransitionKind.ReinforcementInterrupted);
            }

            if (report.State != TacticalBattalionFrontState.RuptureConfirmed)
            {
                if (state.CriticalAfterArrival.HasValue)
                    Record(battalion, TacticalBattalionWithdrawalTransitionKind.SectorRecovered);

                _states.Remove(battalion);
                continue;
            }

            if (state.Status == TacticalBattalionWithdrawalStatus.Blocked)
                continue;

            var battalionUnits = GetUnits(battalion);
            if (HasTransit(battalionUnits))
                continue;

            // Une rupture peut persister par hystérésis malgré la remontée de la capacité.
            bool critical = report.SectorReadiness < assessmentProfile.RiskThreshold;
            if (state.CriticalAfterArrival is int criticalHours)
            {
                state.CriticalAfterArrival = critical ? criticalHours + 1 : 0;
                if (state.CriticalAfterArrival < PostReinforcementConfirmationHours)
                    continue;
            }
            else if (!critical)
            {
                continue;
            }

            if (!TrySelectRearDestinations(battalion, battalionUnits, ref occupiedSectors, out var destinations)
                || !_movements.TryWithdrawBattalion(_built, battalion, destinations, hour))
            {
                state.Status = TacticalBattalionWithdrawalStatus.Blocked;
                Record(battalion, TacticalBattalionWithdrawalTransitionKind.WithdrawalBlocked);
                continue;
            }

            state.Status = TacticalBattalionWithdrawalStatus.Withdrawing;
            state.CriticalAfterArrival = null;
            state.RearTargets = destinations;
            Record(battalion, TacticalBattalionWithdrawalTransitionKind.WithdrawalStarted);
        }

        var result = new TacticalBattalionWithdrawalPhaseResult(
            hour,
            transitions is null
                ? Array.Empty<TacticalBattalionWithdrawalTransition>()
                : Array.AsReadOnly(transitions.ToArray()));
        LastPhase = result;
        return result;
    }

    private BattalionTracking GetOrCreateState(Battalion battalion)
    {
        if (!_states.TryGetValue(battalion, out var tracking))
        {
            tracking = new BattalionTracking { Status = TacticalBattalionWithdrawalStatus.Idle };
            _states.Add(battalion, tracking);
        }
        return tracking;
    }

    private static bool HasTransit(List<CompanyDeployment> units)
    {
        for (int i = 0; i < units.Count; i++)
        {
            if (units[i].IsInTransit)
                return true;
        }
        return false;
    }

    private bool IsSafelyInRear(
        Battalion battalion,
        List<CompanyDeployment> units,
        BattleSector[]? targets)
    {
        if (targets is not null && targets.Length == units.Count)
        {
            for (int i = 0; i < units.Count; i++)
            {
                var unit = units[i];
                if (unit.Company.Composition!.Manpower.Current <= 0)
                    continue;
                if (!ReferenceEquals(unit.Sector, targets[i])
                    || unit.Role != CompanyDeploymentRole.Reserve)
                {
                    return false;
                }
            }
            return true;
        }

        var rearSet = GetRearSet(battalion);
        for (int i = 0; i < units.Count; i++)
        {
            var unit = units[i];
            if (unit.Company.Composition!.Manpower.Current <= 0)
                continue;
            int cell = _built.Layout.GetCellIndex(unit.Sector);
            if (unit.Role != CompanyDeploymentRole.Reserve
                || !rearSet.Contains(_built.Layout.Partition.GetSectorOfCell(cell).Id))
            {
                return false;
            }
        }
        return true;
    }

    private bool TrySelectRearDestinations(
        Battalion battalion,
        List<CompanyDeployment> units,
        ref HashSet<BattleSector>? occupiedSectors,
        out BattleSector[] destinations)
    {
        destinations = Array.Empty<BattleSector>();
        if (units.Count == 0 || !TryGetRearSectors(battalion, out var rearSectors, out var rearSet))
            return false;

        return TrySelectFreeRearSectors(
            _battle, _built.Layout, _movements, units, rearSectors, rearSet,
            ref occupiedSectors, out destinations);
    }

    internal static bool TrySelectFreeRearSectors(
        TacticalBattle battle,
        ProvinceBattlefieldLayout layout,
        TacticalReactionExecutionState movements,
        IReadOnlyList<CompanyDeployment> units,
        (int Id, TacticalPoint Center)[] rearSectors,
        HashSet<int> rearSet,
        ref HashSet<BattleSector>? occupiedSectors,
        out BattleSector[] destinations)
    {
        destinations = Array.Empty<BattleSector>();
        if (units.Count == 0 || rearSectors.Length == 0)
            return false;

        if (occupiedSectors is null)
        {
            occupiedSectors = new HashSet<BattleSector>(ReferenceEqualityComparer.Instance);
            foreach (var deployment in battle.Deployments)
                occupiedSectors.Add(deployment.Sector);
            foreach (var movement in movements.PendingMovements)
                occupiedSectors.Add(movement.Destination);
        }

        var originUnit = units.FirstOrDefault(u => u.Role == CompanyDeploymentRole.Reserve) ?? units[0];
        var origin = layout.GetCellCenter(originUnit.Sector);

        var orderedRear = rearSectors
            .OrderBy(item => item.Center.HorizontalDistanceTo(origin))
            .ThenBy(item => item.Id)
            .ToArray();

        var result = new BattleSector[units.Count];
        var usedBySelf = new HashSet<BattleSector>(ReferenceEqualityComparer.Instance);
        int needed = 0;

        for (int i = 0; i < units.Count; i++)
        {
            var unit = units[i];
            if (unit.Company.Composition!.Manpower.Current <= 0)
                continue;

            int unitCell = layout.GetCellIndex(unit.Sector);
            if (unit.Role == CompanyDeploymentRole.Reserve
                && rearSet.Contains(layout.Partition.GetSectorOfCell(unitCell).Id)
                && usedBySelf.Add(unit.Sector))
            {
                result[i] = unit.Sector;
            }
            else
            {
                needed++;
            }
        }

        var freeCandidates = new List<BattleSector>(needed);
        if (needed > 0)
        {
            // Explorer grand secteur par grand secteur (~37 cases) au lieu de toute la province.
            foreach (var (grandId, _) in orderedRear)
            {
                var grandSector = layout.Partition.GetSector(grandId);
                var sectorFree = new List<(double Dist, int Cell, BattleSector Sector)>();

                foreach (int cell in grandSector.Cells)
                {
                    if (!layout.TryGetSector(cell, out var sector))
                        continue;
                    if (occupiedSectors.Contains(sector) || usedBySelf.Contains(sector))
                        continue;

                    double dist = layout.GetCellCenter(sector).HorizontalDistanceTo(origin);
                    sectorFree.Add((dist, cell, sector));
                }

                sectorFree.Sort((a, b) =>
                {
                    int cmp = a.Dist.CompareTo(b.Dist);
                    return cmp != 0 ? cmp : a.Cell.CompareTo(b.Cell);
                });

                foreach (var entry in sectorFree)
                {
                    freeCandidates.Add(entry.Sector);
                    if (freeCandidates.Count == needed)
                        break;
                }

                if (freeCandidates.Count == needed)
                    break;
            }

            if (freeCandidates.Count < needed)
                return false;
        }

        int freeIndex = 0;
        BattleSector fallback = freeCandidates.Count > 0
            ? freeCandidates[0]
            : result.FirstOrDefault(s => s is not null) ?? units[0].Sector;

        for (int i = 0; i < units.Count; i++)
        {
            if (result[i] is not null)
                continue;

            if (units[i].Company.Composition!.Manpower.Current <= 0)
            {
                result[i] = fallback;
            }
            else
            {
                var chosen = freeCandidates[freeIndex++];
                result[i] = chosen;
                occupiedSectors.Add(chosen);
            }
        }

        destinations = result;
        return true;
    }

    internal static bool TryResolveCampSide(
        EngagementDeploymentZones zones,
        Division division,
        out bool entering)
    {
        if (zones.EnteringDivisions.Any(d => ReferenceEquals(d, division)))
        {
            entering = true;
            return true;
        }

        if (zones.FacingDivisions.Any(d => ReferenceEquals(d, division)))
        {
            entering = false;
            return true;
        }

        if (division.Country is { } country)
        {
            bool sameEntering = zones.EnteringDivisions.Any(d => ReferenceEquals(d.Country, country));
            bool sameFacing = zones.FacingDivisions.Any(d => ReferenceEquals(d.Country, country));
            if (sameEntering != sameFacing)
            {
                entering = sameEntering;
                return true;
            }
        }

        entering = false;
        return false;
    }

    private bool TryGetRearSectors(
        Battalion battalion,
        out (int Id, TacticalPoint Center)[] rearSectors,
        out HashSet<int> rearSet)
    {
        if (battalion.ParentDivision is { } division
            && TryResolveCampSide(_zones, division, out bool entering))
        {
            rearSectors = entering ? _enteringRearSectors : _facingRearSectors;
            rearSet = entering ? _enteringRearSet : _facingRearSet;
            return rearSectors.Length > 0;
        }

        rearSectors = Array.Empty<(int, TacticalPoint)>();
        rearSet = _enteringRearSet;
        return false;
    }

    private HashSet<int> GetRearSet(Battalion battalion)
    {
        if (battalion.ParentDivision is { } division
            && TryResolveCampSide(_zones, division, out bool entering)
            && entering)
        {
            return _enteringRearSet;
        }
        return _facingRearSet;
    }

    internal static (int Id, TacticalPoint Center)[] IndexRearGrandSectors(
        ProvinceBattlefieldLayout layout,
        IReadOnlyList<int> rearIds)
    {
        var list = new List<(int Id, TacticalPoint Center)>(rearIds.Count);
        foreach (int id in rearIds)
        {
            if (!layout.Partition.ContainsSectorId(id))
                continue;

            var grand = layout.Partition.GetSector(id);
            double sumX = 0, sumY = 0;
            int count = 0;
            foreach (int cell in grand.Cells)
            {
                if (!layout.TryGetSector(cell, out _))
                    continue;
                sumX += layout.Grid.GetCenterXMeters(cell);
                sumY += layout.Grid.GetCenterYMeters(cell);
                count++;
            }

            if (count > 0)
                list.Add((id, new TacticalPoint(sumX / count, sumY / count, 0)));
        }

        return list.ToArray();
    }
}