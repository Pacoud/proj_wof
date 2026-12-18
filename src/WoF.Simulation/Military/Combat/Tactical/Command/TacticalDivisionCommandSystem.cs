using WoF.Simulation.Diplomacy;
using WoF.Simulation.Military.Organization;
using WoF.Simulation.World;

namespace WoF.Simulation.Military.Combat.Tactical;

internal enum TacticalDivisionRetreatStatus
{
    Engaged,
    RetreatingToBorder,
    ReadyToExit,
    EncircledFallback,
    Exited
}

internal enum TacticalDivisionCommandTransitionKind
{
    RetreatOrderedToBorder,
    ReachedExitBorder,
    RetreatInterrupted,
    EncircledFallbackOrdered,
    ExitedProvince
}

internal sealed record TacticalDivisionCommandTransition(
    long Hour,
    Division Division,
    TacticalDivisionCommandTransitionKind Kind,
    Province? ExitDestination);

internal sealed record TacticalDivisionCommandPhaseResult(
    long Hour,
    IReadOnlyList<TacticalDivisionCommandTransition> Transitions);

/// <summary>
/// Pilote la décision autonome du QG divisionnaire dans une bataille de province
/// uniquement à partir des rapports reçus dans TacticalCommandStatusRelay.
///
/// Coût O(1) lorsque aucune livraison de rapport n'a eu lieu et qu'aucune
/// division n'est en retraite ou encerclée. Délègue toute exécution tactique
/// atomique à TacticalReactionExecutionState et réutilise les utilitaires
/// d'arrière-zone de TacticalBattalionWithdrawalCommandSystem.
/// </summary>
internal sealed class TacticalDivisionCommandSystem
{
    private sealed class DivisionTracking
    {
        internal TacticalDivisionRetreatStatus Status;
        internal Province? ExitDestination;
        internal bool WaitingTransitBeforeRetreat;
    }

    private readonly EngagementBattleBuildResult _built;
    private readonly TacticalBattle _battle;
    private readonly TacticalReactionExecutionState _movements;
    private readonly TacticalCommandStatusRelay _commandStatus;
    private readonly DiplomacySystem _diplomacy;
    private readonly EngagementDeploymentZones _zones;

    private readonly (int Id, TacticalPoint Center)[] _enteringRearSectors;
    private readonly (int Id, TacticalPoint Center)[] _facingRearSectors;
    private readonly HashSet<int> _enteringRearSet;
    private readonly HashSet<int> _facingRearSet;

    private readonly Dictionary<Division, DivisionTracking> _states =
        new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<Division, List<Battalion>> _battalionsByDivision =
        new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<Division, List<CompanyDeployment>> _unitsByDivision =
        new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<Division, HashSet<Battalion>> _seenBattalionsByDivision =
        new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<int, HashSet<BattleSector>> _borderSectorsCache = new();

    private int _indexedDeploymentCount;
    
    private long _indexedRemovalRevision;

    private long _lastEvaluatedDeliveredHops = -1;

    internal TacticalDivisionCommandPhaseResult? LastPhase { get; private set; }

    internal TacticalDivisionCommandSystem(
        EngagementBattleBuildResult built,
        TacticalReactionExecutionState movements,
        TacticalCommandStatusRelay commandStatus,
        DiplomacySystem diplomacy)
    {
        ArgumentNullException.ThrowIfNull(built);
        ArgumentNullException.ThrowIfNull(movements);
        ArgumentNullException.ThrowIfNull(commandStatus);
        ArgumentNullException.ThrowIfNull(diplomacy);

        if (!ReferenceEquals(built.Battle, movements.Battle)
            || !ReferenceEquals(built.Battle, commandStatus.Battle))
        {
            throw new InvalidOperationException(
                "Division commander requires matching battle services.");
        }

        _zones = built.InitialZones
            ?? throw new InvalidOperationException(
                "Autonomous division retreat requires initial deployment zones.");

        _built = built;
        _battle = built.Battle;
        _movements = movements;
        _commandStatus = commandStatus;
        _diplomacy = diplomacy;

        _enteringRearSet = _zones.EnteringRearSectorIds.ToHashSet();
        _facingRearSet = _zones.FacingRearSectorIds.ToHashSet();
        _enteringRearSectors = TacticalBattalionWithdrawalCommandSystem.IndexRearGrandSectors(
            _built.Layout, _zones.EnteringRearSectorIds);
        _facingRearSectors = TacticalBattalionWithdrawalCommandSystem.IndexRearGrandSectors(
            _built.Layout, _zones.FacingRearSectorIds);
    }

    internal TacticalDivisionRetreatStatus GetStatus(Division division)
    {
        ArgumentNullException.ThrowIfNull(division);
        return _states.TryGetValue(division, out var state)
            ? state.Status
            : TacticalDivisionRetreatStatus.Engaged;
    }

    internal Province? GetExitDestination(Division division)
    {
        ArgumentNullException.ThrowIfNull(division);
        return _states.TryGetValue(division, out var state)
            ? state.ExitDestination
            : null;
    }

    internal void MarkExited(Division division, long hour)
    {
        ArgumentNullException.ThrowIfNull(division);
        var state = GetOrCreateState(division);
        state.Status = TacticalDivisionRetreatStatus.Exited;
        state.WaitingTransitBeforeRetreat = false;
    }

    internal TacticalDivisionCommandPhaseResult EvaluateHour(
        long hour,
        IReadOnlyList<Division>? allDivisions)
    {
        var engagement = _battle.Engagement;
        bool supportedEngagement = engagement.Type == EngagementType.ProvinceBattle
            || engagement.Type == EngagementType.MeetingEngagement;
        if (!engagement.IsActive
            || !supportedEngagement
            || (engagement.Type == EngagementType.ProvinceBattle && engagement.Province is null)
            || allDivisions is null)
        {
            var empty = new TacticalDivisionCommandPhaseResult(
                hour, Array.Empty<TacticalDivisionCommandTransition>());
            LastPhase = empty;
            return empty;
        }

        // Chemin rapide O(1) : aucun rapport livré depuis la dernière évaluation
        // et aucune division en retraite ou en encerclement.
        if (_states.Count == 0 && _lastEvaluatedDeliveredHops == _commandStatus.DeliveredHopCount)
        {
            var empty = new TacticalDivisionCommandPhaseResult(
                hour, Array.Empty<TacticalDivisionCommandTransition>());
            LastPhase = empty;
            return empty;
        }

        _lastEvaluatedDeliveredHops = _commandStatus.DeliveredHopCount;
        EnsureDivisionIndexCurrent();

        HashSet<BattleSector>? occupiedSectors = null;
        List<TacticalDivisionCommandTransition>? transitions = null;

        void Record(Division division, TacticalDivisionCommandTransitionKind kind, Province? destination)
        {
            transitions ??= new List<TacticalDivisionCommandTransition>();
            transitions.Add(new TacticalDivisionCommandTransition(hour, division, kind, destination));
        }

        foreach (var division in engagement.Participants)
        {
            if (!IsDivisionEligible(engagement, division))
            {
                continue;
            }

            if (!_battalionsByDivision.TryGetValue(division, out var battalions)
                || !_unitsByDivision.TryGetValue(division, out var units)
                || battalions.Count == 0
                || units.Count == 0)
            {
                continue;
            }

            bool hasState = _states.TryGetValue(division, out var state);
            if (hasState && state!.Status == TacticalDivisionRetreatStatus.Exited)
                continue;

            if (hasState && state!.Status == TacticalDivisionRetreatStatus.RetreatingToBorder)
            {
                if (HasTransit(units))
                    continue;

                bool destinationStillSafe = state.ExitDestination is { } dest
                    && IsExitDestinationStillSafe(engagement, division, dest, allDivisions);

                if (destinationStillSafe && AreAllLivingUnitsInExitZone(division, units, state.ExitDestination!))
                {
                    state.Status = TacticalDivisionRetreatStatus.ReadyToExit;
                    Record(division, TacticalDivisionCommandTransitionKind.ReachedExitBorder, state.ExitDestination);
                    continue;
                }

                // Route vers le bord interrompue ou sortie devenue hostile :
                // tenter une autre province voisine sûre, sinon basculer en repli encerclé.
                var failedDestination = state.ExitDestination;
                Record(division, TacticalDivisionCommandTransitionKind.RetreatInterrupted, failedDestination);
                state.ExitDestination = null;

                var alternative = SelectExitProvince(engagement, division, allDivisions);
                if (alternative is not null
                    && !ReferenceEquals(alternative, failedDestination)
                    && TryBeginBorderRetreat(division, units, alternative, hour, ref occupiedSectors, state, Record))
                {
                    continue;
                }

                EnterOrMaintainEncircledFallback(division, units, hour, ref occupiedSectors, state, Record);
                continue;
            }

            if (hasState && state!.Status == TacticalDivisionRetreatStatus.ReadyToExit)
            {
                bool destinationStillSafe = state.ExitDestination is { } dest
                    && IsExitDestinationStillSafe(engagement, division, dest, allDivisions);

                if (destinationStillSafe && AreAllLivingUnitsInExitZone(division, units, state.ExitDestination!))
                    continue;

                state.ExitDestination = null;
                var alternative = SelectExitProvince(engagement, division, allDivisions);
                if (alternative is not null
                    && TryBeginBorderRetreat(division, units, alternative, hour, ref occupiedSectors, state, Record))
                {
                    continue;
                }

                EnterOrMaintainEncircledFallback(division, units, hour, ref occupiedSectors, state, Record);
                continue;
            }

            if (hasState && state!.Status == TacticalDivisionRetreatStatus.EncircledFallback)
            {
                if (HasTransit(units))
                    continue;

                var reopened = SelectExitProvince(engagement, division, allDivisions);
                if (reopened is not null
                    && TryBeginBorderRetreat(division, units, reopened, hour, ref occupiedSectors, state, Record))
                {
                    continue;
                }

                TryRegroupIntoRearSector(division, units, hour, ref occupiedSectors);
                continue;
            }

            // Décision initiale : strictement fondée sur les rapports reçus au QG divisionnaire.
            if (!AllBattalionsReportedWithdrawn(division, battalions))
                continue;

            state ??= GetOrCreateState(division);

            if (HasTransit(units))
            {
                state.WaitingTransitBeforeRetreat = true;
                continue;
            }

            state.WaitingTransitBeforeRetreat = false;

            var exitProvince = SelectExitProvince(engagement, division, allDivisions);

            if (exitProvince is not null
                && TryBeginBorderRetreat(division, units, exitProvince, hour, ref occupiedSectors, state, Record))
            {
                continue;
            }

            EnterOrMaintainEncircledFallback(division, units, hour, ref occupiedSectors, state, Record);
        }

        var result = new TacticalDivisionCommandPhaseResult(
            hour,
            transitions is null
                ? Array.Empty<TacticalDivisionCommandTransition>()
                : Array.AsReadOnly(transitions.ToArray()));

        LastPhase = result;
        return result;
    }

    private bool AllBattalionsReportedWithdrawn(Division division, List<Battalion> battalions)
    {
        for (int i = 0; i < battalions.Count; i++)
        {
            if (!_commandStatus.TryGetDivisionBattalionReport(division, battalions[i], out var report)
                || !report!.Snapshot.HasWithdrawn)
            {
                return false;
            }
        }

        return true;
    }

    private bool TryBeginBorderRetreat(
        Division division,
        List<CompanyDeployment> units,
        Province exitProvince,
        long hour,
        ref HashSet<BattleSector>? occupiedSectors,
        DivisionTracking state,
        Action<Division, TacticalDivisionCommandTransitionKind, Province?> record)
    {
        if (!TrySelectExitDestinations(
            division, units, exitProvince, ref occupiedSectors,
            out var destinations, out var isAllowed))
        {
            return false;
        }

        if (!_movements.TryOrderDivisionRetreat(
            _built, division, units, destinations, hour, isAllowed, out int startedMovements))
        {
            return false;
        }

        state.ExitDestination = exitProvince;
        if (startedMovements == 0)
        {
            state.Status = TacticalDivisionRetreatStatus.ReadyToExit;
            record(division, TacticalDivisionCommandTransitionKind.ReachedExitBorder, exitProvince);
        }
        else
        {
            state.Status = TacticalDivisionRetreatStatus.RetreatingToBorder;
            record(division, TacticalDivisionCommandTransitionKind.RetreatOrderedToBorder, exitProvince);
        }

        return true;
    }

    private void EnterOrMaintainEncircledFallback(
        Division division,
        List<CompanyDeployment> units,
        long hour,
        ref HashSet<BattleSector>? occupiedSectors,
        DivisionTracking state,
        Action<Division, TacticalDivisionCommandTransitionKind, Province?> record)
    {
        bool wasEncircled = state.Status == TacticalDivisionRetreatStatus.EncircledFallback;
        state.Status = TacticalDivisionRetreatStatus.EncircledFallback;
        state.ExitDestination = null;

        TryRegroupIntoRearSector(division, units, hour, ref occupiedSectors);

        if (!wasEncircled)
            record(division, TacticalDivisionCommandTransitionKind.EncircledFallbackOrdered, null);
    }

    private void TryRegroupIntoRearSector(
        Division division,
        List<CompanyDeployment> units,
        long hour,
        ref HashSet<BattleSector>? occupiedSectors)
    {
        if (!TryGetRearSectors(division, out var rearSectors, out var rearSet))
            return;

        if (AreAllLivingUnitsInRearReserve(units, rearSet))
            return;

        if (!TacticalBattalionWithdrawalCommandSystem.TrySelectFreeRearSectors(
            _battle, _built.Layout, _movements, units, rearSectors, rearSet,
            ref occupiedSectors, out var destinations))
        {
            return;
        }

        _movements.TryOrderDivisionRetreat(
            _built,
            division,
            units,
            destinations,
            hour,
            sector => rearSet.Contains(_built.Layout.Partition.GetSectorOfCell(_built.Layout.GetCellIndex(sector)).Id),
            out _);
    }

    private bool TrySelectExitDestinations(
        Division division,
        List<CompanyDeployment> units,
        Province exitProvince,
        ref HashSet<BattleSector>? occupiedSectors,
        out BattleSector[] destinations,
        out Func<BattleSector, bool> isAllowed)
    {
        var borderSectors = GetBorderSectors(exitProvince.Id);
        if (borderSectors.Count == 0)
        {
            if (TryGetRearSectors(division, out var rearSectors, out var rearSet)
                && TacticalBattalionWithdrawalCommandSystem.TrySelectFreeRearSectors(
                    _battle, _built.Layout, _movements, units, rearSectors, rearSet,
                    ref occupiedSectors, out destinations))
            {
                isAllowed = sector => rearSet.Contains(
                    _built.Layout.Partition.GetSectorOfCell(_built.Layout.GetCellIndex(sector)).Id);
                return true;
            }

            destinations = Array.Empty<BattleSector>();
            isAllowed = static _ => false;
            return false;
        }

        if (occupiedSectors is null)
        {
            occupiedSectors = new HashSet<BattleSector>(ReferenceEqualityComparer.Instance);
            foreach (var deployment in _battle.Deployments)
                occupiedSectors.Add(deployment.Sector);
            foreach (var movement in _movements.PendingMovements)
                occupiedSectors.Add(movement.Destination);
        }

        var layout = _built.Layout;
        double sumX = 0;
        double sumY = 0;
        int livingCount = 0;

        for (int i = 0; i < units.Count; i++)
        {
            if (units[i].Company.Composition!.Manpower.Current <= 0)
                continue;
            var center = layout.GetCellCenter(units[i].Sector);
            sumX += center.XMeters;
            sumY += center.YMeters;
            livingCount++;
        }

        if (livingCount == 0)
        {
            destinations = Array.Empty<BattleSector>();
            isAllowed = static _ => false;
            return false;
        }

        var originPoint = new TacticalPoint(sumX / livingCount, sumY / livingCount, 0);
        var result = new BattleSector[units.Count];
        var usedBySelf = new HashSet<BattleSector>(ReferenceEqualityComparer.Instance);
        int needed = 0;

        for (int i = 0; i < units.Count; i++)
        {
            var unit = units[i];
            if (unit.Company.Composition!.Manpower.Current <= 0)
                continue;

            if (borderSectors.Contains(unit.Sector) && usedBySelf.Add(unit.Sector))
            {
                result[i] = unit.Sector;
            }
            else
            {
                needed++;
            }
        }

        var freeCandidates = new List<(double Dist, int Cell, BattleSector Sector)>();
        if (needed > 0)
        {
            var borderCells = layout.Grid.GetBorderCells(exitProvince.Id);
            for (int i = 0; i < borderCells.Count; i++)
            {
                int cell = borderCells[i];
                if (!layout.TryGetSector(cell, out var sector))
                    continue;
                if (occupiedSectors.Contains(sector) || usedBySelf.Contains(sector))
                    continue;

                double dist = layout.GetCellCenter(sector).HorizontalDistanceTo(originPoint);
                freeCandidates.Add((dist, cell, sector));
            }

            if (freeCandidates.Count < needed)
            {
                destinations = Array.Empty<BattleSector>();
                isAllowed = static _ => false;
                return false;
            }

            freeCandidates.Sort((a, b) =>
            {
                int cmp = a.Dist.CompareTo(b.Dist);
                return cmp != 0 ? cmp : a.Cell.CompareTo(b.Cell);
            });
        }

        int freeIndex = 0;
        BattleSector fallback = freeCandidates.Count > 0
            ? freeCandidates[0].Sector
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
                var chosen = freeCandidates[freeIndex++].Sector;
                result[i] = chosen;
                occupiedSectors.Add(chosen);
            }
        }

        destinations = result;
        isAllowed = borderSectors.Contains;
        return true;
    }

    private bool AreAllLivingUnitsInExitZone(
        Division division,
        List<CompanyDeployment> units,
        Province exitProvince)
    {
        var borderSectors = GetBorderSectors(exitProvince.Id);
        if (borderSectors.Count > 0)
        {
            int living = 0;
            for (int i = 0; i < units.Count; i++)
            {
                var unit = units[i];
                if (unit.Company.Composition!.Manpower.Current <= 0)
                    continue;
                living++;
                if (!borderSectors.Contains(unit.Sector))
                    return false;
            }
            return living > 0;
        }

        return TryGetRearSectors(division, out _, out var rearSet)
            && AreAllLivingUnitsInRearReserve(units, rearSet);
    }

    private bool AreAllLivingUnitsInRearReserve(
        List<CompanyDeployment> units,
        HashSet<int> rearSet)
    {
        int living = 0;
        for (int i = 0; i < units.Count; i++)
        {
            var unit = units[i];
            if (unit.Company.Composition!.Manpower.Current <= 0)
                continue;
            living++;
            int cell = _built.Layout.GetCellIndex(unit.Sector);
            if (unit.Role != CompanyDeploymentRole.Reserve
                || !rearSet.Contains(_built.Layout.Partition.GetSectorOfCell(cell).Id))
            {
                return false;
            }
        }

        return living > 0;
    }

    private HashSet<BattleSector> GetBorderSectors(int neighborProvinceId)
    {
        if (_borderSectorsCache.TryGetValue(neighborProvinceId, out var cached))
            return cached;

        var set = new HashSet<BattleSector>(ReferenceEqualityComparer.Instance);
        var cells = _built.Layout.Grid.GetBorderCells(neighborProvinceId);
        for (int i = 0; i < cells.Count; i++)
        {
            if (_built.Layout.TryGetSector(cells[i], out var sector))
                set.Add(sector);
        }

        _borderSectorsCache.Add(neighborProvinceId, set);
        return set;
    }

    private bool TryGetRearSectors(
        Division division,
        out (int Id, TacticalPoint Center)[] rearSectors,
        out HashSet<int> rearSet)
    {
        if (TacticalBattalionWithdrawalCommandSystem.TryResolveCampSide(_zones, division, out bool entering))
        {
            rearSectors = entering ? _enteringRearSectors : _facingRearSectors;
            rearSet = entering ? _enteringRearSet : _facingRearSet;
            return rearSectors.Length > 0;
        }

        rearSectors = Array.Empty<(int, TacticalPoint)>();
        rearSet = _enteringRearSet;
        return false;
    }



    private static bool IsDivisionEligible(Engagement engagement, Division division)
    {
        if (division.IsBroken
            || division.IsRetreating
            || division.Country is null
            || !ReferenceEquals(division.CurrentEngagement, engagement))
        {
            return false;
        }

        return engagement.Type == EngagementType.ProvinceBattle
            ? ReferenceEquals(division.CurrentProvince, engagement.Province)
            : division.Transit is not null;
    }

    private Province? SelectExitProvince(
        Engagement engagement,
        Division division,
        IReadOnlyList<Division> allDivisions)
    {
        if (engagement.Type == EngagementType.ProvinceBattle)
        {
            return EngagementSystem.SelectSafeExitProvince(
                engagement, division, allDivisions, _diplomacy);
        }

        return division.Transit is { Origin: { } origin }
            && EngagementSystem.IsSafeProvinceForCountry(origin, division.Country!, allDivisions, _diplomacy)
            ? origin
            : null;
    }

    private bool IsExitDestinationStillSafe(
        Engagement engagement,
        Division division,
        Province destination,
        IReadOnlyList<Division> allDivisions)
    {
        if (engagement.Type == EngagementType.ProvinceBattle)
        {
            return engagement.Province is { } origin
                && EngagementSystem.IsSafeExitProvince(
                    origin, destination, division.Country!, allDivisions, _diplomacy);
        }

        return division.Transit is { Origin: { } originProvince }
            && ReferenceEquals(destination, originProvince)
            && EngagementSystem.IsSafeProvinceForCountry(destination, division.Country!, allDivisions, _diplomacy);
    }

    private void EnsureDivisionIndexCurrent()
    {
        var deployments = _battle.Deployments;
        if (_indexedRemovalRevision != _battle.RemovalRevision)
        {
            _battalionsByDivision.Clear();
            _unitsByDivision.Clear();
            _seenBattalionsByDivision.Clear();
            _indexedDeploymentCount = 0;
            _indexedRemovalRevision = _battle.RemovalRevision;
        }
        else if (_indexedDeploymentCount == deployments.Count)
        {
            return;
        }

        for (int i = _indexedDeploymentCount; i < deployments.Count; i++)
        {
            var deployment = deployments[i];
            if (deployment.Company.ParentBattalion is not { ParentDivision: { } division } battalion)
                continue;

            if (!_unitsByDivision.TryGetValue(division, out var units))
            {
                units = new List<CompanyDeployment>();
                _unitsByDivision.Add(division, units);
            }
            units.Add(deployment);

            if (!_seenBattalionsByDivision.TryGetValue(division, out var seen))
            {
                seen = new HashSet<Battalion>(ReferenceEqualityComparer.Instance);
                _seenBattalionsByDivision.Add(division, seen);
                _battalionsByDivision.Add(division, new List<Battalion>());
            }

            if (seen.Add(battalion))
                _battalionsByDivision[division].Add(battalion);
        }

        _indexedDeploymentCount = deployments.Count;
    }

    private DivisionTracking GetOrCreateState(Division division)
    {
        if (!_states.TryGetValue(division, out var state))
        {
            state = new DivisionTracking { Status = TacticalDivisionRetreatStatus.Engaged };
            _states.Add(division, state);
        }

        return state;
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
}