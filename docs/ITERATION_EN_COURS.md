# WoF — Étape 2b · Retraite divisionnaire autonome progressive et encerclement

[Reprise](ETAT_PROJET.md) · [Arbitrages du 16 décembre 2026](CONCEPTION_CHAMP_DE_BATAILLE.md#L309) · [Fin d’engagement](CONCEPTION_WOF.md#L76)

**Départ `9bfc3b1973ba6cf1da1edf9850ed49b5fdace1b8`** sur `Combat_Refonte_Universel`. Le guide de l’Étape 2a reste consultable avec `git show 9bfc3b1:docs/ITERATION_EN_COURS.md`.

## 1. Saisie et comportement attendu

Le créateur a validé le 16 décembre 2026 ce lot (six fichiers C# de production dont un nouveau et trois factorisations sans doublon, une nouvelle classe de tests, l’entrée du journal et la documentation) afin que le QG divisionnaire décide de façon autonome et non omnisciente de battre en retraite ou de se replier en encerclement :

1. **Décision strictement non-omnisciente du QG divisionnaire.** `TacticalDivisionCommandSystem` lit uniquement les rapports reçus au QG dans `TacticalCommandStatusRelay` (`TryGetDivisionBattalionReport`), jamais l’état physique direct des bataillons ou compagnies. La retraite ne se déclenche que lorsque **tous** les bataillons déployés de la division ont fait parvenir un rapport `HasWithdrawn == true` (`WithdrawalStatus == Completed`). En coût $O(1)$ sur les divisions calmes, si aucune division n’est suivie et qu’aucun saut de rapport n’a été livré depuis la dernière heure (`_lastEvaluatedDeliveredHops == _commandStatus.DeliveredHopCount`), `EvaluateHour` retourne immédiatement sans parcourir divisions, bataillons ni grille.
2. **Retraite progressive en deux temps (aucune disparition instantanée hors de la province).** Lorsqu’une province voisine amie sûre existe (`EngagementSystem.SelectSafeExitProvince`, source unique partagée avec `CanDepart`, priorisant `Engagement.GetEntryProvince(division)` puis la première voisine amie sûre par `Id`), la division lance un mouvement tactique collectif progressif (`TacticalReactionExecutionState.TryOrderDivisionRetreat`) vers les cases libres du bord de sortie (`layout.Grid.GetBorderCells(destination.Id)`). Pendant ce trajet (`RetreatingToBorder`), la division reste engagée dans la province. Une fois toutes ses compagnies survivantes arrivées sur le bord (`ReadyToExit`), `EngagementSystem.ProcessEngagements` engage le transit stratégique progressif (`BeginRetreat` + `TryStartRetreatMovement` via `MovementSystem.CreateMovementPlan`) et clôt proprement l’engagement dès que l’ensemble des divisions sortantes laisse au plus un camp capable (levant la limite fixe `Participants.Count == 2` pour 1 vs 1, 1 vs $N$ et $M$ vs $N$).
3. **Encerclement sans sortie sûre (`EncircledFallback`).** Si aucune province voisine amie sûre n’existe — ou si l’itinéraire tactique vers le bord est coupé/bloqué par l’ennemi (`RetreatInterrupted`) —, la division reste engagée sur place (`IsEngaged == true`, `IsRetreating == false`) et replie ses compagnies survivantes vers un grand secteur libre de sa zone arrière (en réutilisant `TacticalBattalionWithdrawalCommandSystem.TrySelectFreeRearSectors`). Si une province voisine redevient amie sûre à une heure ultérieure, le QG bascule vers `RetreatingToBorder`.
4. **Factorisations sans doublon.** Trois briques existantes ont été partagées plutôt que dupliquées :
   - `TacticalBattalionWithdrawalCommandSystem.TryResolveCampSide`, `IndexRearGrandSectors` et `TrySelectFreeRearSectors` (incluant la reconnaissance par pays d’un renfort admis en cours de bataille) ;
   - `TacticalReactionExecutionState.TryOrderCollectiveWithdrawal` (cœur atomique partagé par `TryWithdrawBattalion` et `TryOrderDivisionRetreat`) ;
   - `EngagementSystem.IsSafeExitProvince` et `SelectSafeExitProvince` (partagés par `CanDepart`, `ApplyValidatedTacticalDepartures` et `TacticalDivisionCommandSystem`).

Créer les deux nouveaux fichiers (§2 et §8), saisir les blocs des §3 à §7 puis l’entrée du journal du §9 (laisser `# COMMIT #` vide pour l’Étape 2b). Les numéros de ligne indiqués désignent **le commit de départ (`9bfc3b1`)**.

---

## 2. Nouveau fichier : src/WoF.Simulation/Military/Combat/Tactical/TacticalDivisionCommandSystem.cs

Créer ce nouveau fichier avec le contenu complet ci-dessous.

```csharp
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
        if (!engagement.IsActive
            || engagement.Type != EngagementType.ProvinceBattle
            || engagement.Province is not { } origin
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
            if (division.IsBroken
                || division.IsRetreating
                || division.Country is null
                || !ReferenceEquals(division.CurrentEngagement, engagement)
                || !ReferenceEquals(division.CurrentProvince, origin))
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
                    && EngagementSystem.IsSafeExitProvince(
                        origin, dest, division.Country, allDivisions, _diplomacy);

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

                var alternative = EngagementSystem.SelectSafeExitProvince(
                    engagement, division, allDivisions, _diplomacy);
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
                    && EngagementSystem.IsSafeExitProvince(
                        origin, dest, division.Country, allDivisions, _diplomacy);

                if (destinationStillSafe && AreAllLivingUnitsInExitZone(division, units, state.ExitDestination!))
                    continue;

                state.ExitDestination = null;
                var alternative = EngagementSystem.SelectSafeExitProvince(
                    engagement, division, allDivisions, _diplomacy);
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

                var reopened = EngagementSystem.SelectSafeExitProvince(
                    engagement, division, allDivisions, _diplomacy);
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

            var exitProvince = EngagementSystem.SelectSafeExitProvince(
                engagement, division, allDivisions, _diplomacy);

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

    private void EnsureDivisionIndexCurrent()
    {
        var deployments = _battle.Deployments;
        if (_indexedDeploymentCount == deployments.Count)
            return;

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
```

---

## 3. src/WoF.Simulation/Military/Combat/Tactical/TacticalBattalionWithdrawalCommandSystem.cs

### Bloc 1 — Partage des utilitaires de zone arrière et reconnaissance des renforts (lignes 358–513)

Remplacer `TrySelectRearDestinations`, `TryGetRearSectors`, `GetRearSet` et la signature de `IndexRearGrandSectors` (lignes 358 à 513) par :

```csharp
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
```

---

## 4. src/WoF.Simulation/Military/Combat/Tactical/TacticalReactionExecutionState.cs

### Bloc 2 — Factorisation du mouvement collectif et ajout de `TryOrderDivisionRetreat` (lignes 489–543)

Remplacer `TryWithdrawBattalion` (lignes 489 à 543) par :

```csharp
    // L'ordre collectif de bataillon réutilise la validation et le départ atomiques partagés.
    internal bool TryWithdrawBattalion(EngagementBattleBuildResult built, Battalion battalion,
        IReadOnlyList<BattleSector> destinations, long hour)
    {
        EnsureActive();
        if (!ReferenceEquals(built.Battle, _battle) || built.InitialZones is not { } zones
            || hour != _lastAdvancedHour || battalion.ParentDivision is not { } division
            || !TacticalBattalionWithdrawalCommandSystem.TryResolveCampSide(zones, division, out bool entering))
        {
            return false;
        }

        var rear = entering ? zones.EnteringRearSectorIds : zones.FacingRearSectorIds;
        var units = _battle.GetBattalionDeployments(battalion);
        return TryOrderCollectiveWithdrawal(
            units,
            destinations,
            hour,
            sector => rear.Contains(built.Layout.Partition.GetSectorOfCell(built.Layout.GetCellIndex(sector)).Id),
            allowAlreadyOnTargetRoleSwitch: false,
            [battalion],
            out _);
    }

    /// <summary>
    /// Ordonne de façon atomique le repli progressif des compagnies d'une division
    /// vers un ensemble de destinations validées (bord de sortie ou secteur arrière).
    /// </summary>
    internal bool TryOrderDivisionRetreat(
        EngagementBattleBuildResult built,
        Division division,
        IReadOnlyList<CompanyDeployment> units,
        IReadOnlyList<BattleSector> destinations,
        long hour,
        Func<BattleSector, bool> isAllowedDestination,
        out int startedMovements)
    {
        startedMovements = 0;
        ArgumentNullException.ThrowIfNull(built);
        ArgumentNullException.ThrowIfNull(division);
        ArgumentNullException.ThrowIfNull(units);
        ArgumentNullException.ThrowIfNull(destinations);
        ArgumentNullException.ThrowIfNull(isAllowedDestination);

        EnsureActive();
        if (!ReferenceEquals(built.Battle, _battle) || hour != _lastAdvancedHour)
            return false;

        var battalions = new List<Battalion>();
        var seenBattalions = new HashSet<Battalion>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < units.Count; i++)
        {
            var parent = units[i].Company.ParentBattalion;
            if (parent is null || !ReferenceEquals(parent.ParentDivision, division))
                return false;
            if (seenBattalions.Add(parent))
                battalions.Add(parent);
        }

        return TryOrderCollectiveWithdrawal(
            units,
            destinations,
            hour,
            isAllowedDestination,
            allowAlreadyOnTargetRoleSwitch: true,
            battalions,
            out startedMovements);
    }

    private bool TryOrderCollectiveWithdrawal(
        IReadOnlyList<CompanyDeployment> units,
        IReadOnlyList<BattleSector> destinations,
        long hour,
        Func<BattleSector, bool> isAllowedDestination,
        bool allowAlreadyOnTargetRoleSwitch,
        IReadOnlyList<Battalion> battalionsToClear,
        out int startedMovements)
    {
        startedMovements = 0;
        if (units.Count == 0 || units.Count != destinations.Count)
            return false;

        var used = new HashSet<BattleSector>(ReferenceEqualityComparer.Instance);
        var planned = new List<ActiveMovement>();
        List<CompanyDeployment>? roleSwitches = null;

        for (int i = 0; i < units.Count; i++)
        {
            var unit = units[i];
            if (unit.Company.Composition!.Manpower.Current <= 0)
                continue;

            var target = destinations[i];
            if (!_battle.ContainsDeployment(unit) || unit.IsInTransit || _pending.ContainsKey(unit)
                || !_battle.Battlefield.ContainsSector(target) || !used.Add(target)
                || !isAllowedDestination(target)
                || IsEnemyOccupied(target, unit))
            {
                return false;
            }

            // Une unité déjà sur sa cible n'a pas besoin d'un trajet de longueur zéro.
            if (ReferenceEquals(unit.Sector, target))
            {
                if (unit.Role != CompanyDeploymentRole.Reserve)
                {
                    if (!allowAlreadyOnTargetRoleSwitch)
                        return false;
                    roleSwitches ??= new List<CompanyDeployment>();
                    roleSwitches.Add(unit);
                }
                continue;
            }

            try
            {
                var route = FindGeometricRoute(unit, target);
                planned.Add(PrepareMovement(unit, target, CompanyDeploymentRole.Reserve,
                    TacticalBattalionReactionType.RequestWithdrawal, hour, route));
            }
            catch (InvalidOperationException)
            {
                // Une route ou une géométrie manque. Aucune compagnie n'est partie.
                return false;
            }
        }

        if (used.Count == 0)
            return false;

        foreach (var movement in planned)
            StartMovement(movement);

        if (roleSwitches is not null)
        {
            foreach (var unit in roleSwitches)
            {
                unit.ApplyMovementArrival(unit.Sector, CompanyDeploymentRole.Reserve, isInTransit: false);
                _battle.DefensiveState.Clear(unit);
            }
        }

        for (int i = 0; i < battalionsToClear.Count; i++)
            _battle.BattalionAssessments.ClearPrioritySector(battalionsToClear[i]);

        startedMovements = planned.Count;
        return true;
    }
```

---

## 5. src/WoF.Simulation/Military/Combat/TacticalHourlyCombatOrchestrator.cs

### Bloc 3 — Ajout de `using WoF.Simulation.World;` (lignes 1–4)

Remplacer :

```csharp
using WoF.Simulation.Core;
using WoF.Simulation.Diplomacy;
using WoF.Simulation.Military.Composition;
using WoF.Simulation.Military.Organization;
```

par :

```csharp
using WoF.Simulation.Core;
using WoF.Simulation.Diplomacy;
using WoF.Simulation.Military.Composition;
using WoF.Simulation.Military.Organization;
using WoF.Simulation.World;
```

### Bloc 4 — Activation et lecture du commandement divisionnaire (après `EnableDefaultCommandStatusReporting`, ligne 202)

Juste après l’accolade fermante de `EnableDefaultCommandStatusReporting` (ligne 202), ajouter :

```csharp
    private TacticalDivisionCommandSystem? _divisionCommander;

    internal TacticalDivisionCommandSystem? DivisionCommander => _divisionCommander;

    internal TacticalDivisionCommandPhaseResult? LastDivisionCommandPhase =>
        _divisionCommander?.LastPhase;

    internal TacticalDivisionRetreatStatus GetDivisionRetreatStatus(Division division)
    {
        ArgumentNullException.ThrowIfNull(division);
        return _divisionCommander?.GetStatus(division)
            ?? TacticalDivisionRetreatStatus.Engaged;
    }

    internal Province? GetDivisionExitDestination(Division division)
    {
        ArgumentNullException.ThrowIfNull(division);
        return _divisionCommander?.GetExitDestination(division);
    }

    internal void EnableAutonomousDivisionRetreats(EngagementBattleBuildResult built)
    {
        ArgumentNullException.ThrowIfNull(built);

        if (_lastCompletedHour is not null)
            throw new InvalidOperationException(
                "Autonomous division retreats must be enabled before the first tactical hour.");

        if (ReactionExecution is null || _commandStatusRelay is null)
        {
            throw new InvalidOperationException(
                "Autonomous division retreats require tactical movement and command status reporting.");
        }

        _divisionCommander = new TacticalDivisionCommandSystem(
            built, ReactionExecution, _commandStatusRelay, _diplomacy);
    }
```

### Bloc 5 — Signature de `Run` et évaluation en fin d’heure (lignes 549 et 928–945)

Ligne 549, remplacer :

```csharp
    internal TacticalHourlyCombatResult Run(long hour)
```

par :

```csharp
    internal TacticalHourlyCombatResult Run(
        long hour,
        IReadOnlyList<Division>? allDivisions = null)
```

Lignes 928–944, remplacer :

```csharp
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

par :

```csharp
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

        if (_divisionCommander is not null)
        {
            _divisionCommander.EvaluateHour(hour, allDivisions);
        }

        return result;
```

---

## 6. src/WoF.Simulation/Military/Combat/EngagementSystem.cs

### Bloc 6 — Ajout de `using WoF.Simulation.World.Infrastructure;` (lignes 1–2)

Remplacer :

```csharp
using WoF.Simulation.Diplomacy;
using WoF.Simulation.World;
```

par :

```csharp
using WoF.Simulation.Diplomacy;
using WoF.Simulation.World;
using WoF.Simulation.World.Infrastructure;
```

### Bloc 7 — Surcharge interne `ProcessEngagements` et délégation à `ApplyValidatedTacticalDepartures` (lignes 696–756)

Remplacer `ProcessEngagements` (lignes 696 à 756) par :

```csharp
    public void ProcessEngagements(long currentHour)
    {
        ProcessEngagements(currentHour, divisions: null, infrastructureLinks: null);
    }

    internal void ProcessEngagements(
        long currentHour,
        IReadOnlyList<Division>? divisions,
        IReadOnlyList<InfrastructureLink>? infrastructureLinks)
   {
    // Validation complete des engagements tactiques
    // AVANT le traitement d'une bataille historique.
    // Une phase tactique manquante ne doit pas provoquer
    // une mutation partielle d'autres engagements.
    EnsureTacticalHoursReady(currentHour);

    _endedThisTick.Clear();

    foreach (var engagement in _activeEngagements.ToArray())
    {
        if (_activeTacticalBattles.ContainsKey(engagement))
        {
            // IMPORTANT :
            // Les pertes tactiques ont deja ete appliquees
            // directement aux compagnies avant cet appel.
            //
            // Aucun appel au calcul de puissance,
            // de pertes humaines, de pertes de chars
            // ou de pertes d'organisation legacy.
            _lastTacticalProcessedHour[engagement] =
                currentHour;

            var participants = engagement.Participants
                .Where(d => ReferenceEquals(
                    d.CurrentEngagement, engagement))
                .ToList();

            ApplyValidatedTacticalDepartures(
                engagement,
                participants,
                currentHour,
                divisions,
                infrastructureLinks);

            // Conserver le traitement operationnel
            // de fin de bataille : vainqueur,
            // historique et liberation des divisions.
            ResolveEngagementIfPossible(
                engagement,
                participants,
                currentHour);

            continue;
        }

        // Une bataille sans simulation tactique
        // conserve temporairement l'ancien moteur.
        _legacyProcessedEngagements.Add(engagement);

        ProcessEngagementTick(
            engagement,
            currentHour);
    }
}
```

### Bloc 8 — Source unique de sortie sûre et généralisation des départs multi-divisions (lignes 1101–1129)

Remplacer `TryRequestDeparture` et `CanDepart` (lignes 1101 à 1129) par :

```csharp
    internal static bool IsSafeExitProvince(
        Province origin,
        Province destination,
        Country country,
        IReadOnlyList<Division> divisions,
        DiplomacySystem diplomacy)
    {
        ArgumentNullException.ThrowIfNull(origin);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(country);
        ArgumentNullException.ThrowIfNull(divisions);
        ArgumentNullException.ThrowIfNull(diplomacy);

        if (!origin.IsNeighbourOf(destination)
            || !ReferenceEquals(destination.Controller, country))
        {
            return false;
        }

        // Validation physique dans le moteur, sans exposer de position adverse à l'interface.
        for (int i = 0; i < divisions.Count; i++)
        {
            var d = divisions[i];
            if (ReferenceEquals(d.CurrentProvince, destination)
                && (d.Country is null || diplomacy.AreAtWar(country, d.Country)))
            {
                return false;
            }
        }

        return true;
    }

    internal static Province? SelectSafeExitProvince(
        Engagement engagement,
        Division division,
        IReadOnlyList<Division> divisions,
        DiplomacySystem diplomacy)
    {
        ArgumentNullException.ThrowIfNull(engagement);
        ArgumentNullException.ThrowIfNull(division);
        ArgumentNullException.ThrowIfNull(divisions);
        ArgumentNullException.ThrowIfNull(diplomacy);

        if (engagement.Type != EngagementType.ProvinceBattle
            || engagement.Province is not { } origin
            || division.Country is not { } country)
        {
            return null;
        }

        if (engagement.GetEntryProvince(division) is { } entry
            && IsSafeExitProvince(origin, entry, country, divisions, diplomacy))
        {
            return entry;
        }

        Province? best = null;
        foreach (var neighbour in origin.Neighbours)
        {
            if (!IsSafeExitProvince(origin, neighbour, country, divisions, diplomacy))
                continue;

            if (best is null || neighbour.Id < best.Id)
                best = neighbour;
        }

        return best;
    }

    internal bool TryRequestDeparture(Engagement engagement, Division division,
        Province destination, MovementPlan plan, IReadOnlyList<Division> divisions)
    {
        var order = new Withdrawal(division, destination, plan, divisions);
        return CanDepart(engagement, order) && _withdrawals.TryAdd(engagement, order);
    }

    private bool CanDepart(Engagement engagement, Withdrawal order)
    {
        var unit = order.Division;
        if (!engagement.IsActive || engagement.Type != EngagementType.ProvinceBattle
            || engagement.Province is not { } origin
            || !_hourlyTacticalRegistrations.TryGetValue(engagement, out var entry)
            || entry.PreparedBattle is null || unit.Country is null
            || !engagement.Participants.Any(d => ReferenceEquals(d, unit))
            || !CanDivisionPhysicallyDepart(engagement, origin, unit, order.Destination, order.Plan, order.Divisions))
        {
            return false;
        }

        // Tous les participants actifs doivent appartenir à la liste connue du moteur.
        foreach (var participant in engagement.Participants)
        {
            if (!ReferenceEquals(participant.CurrentEngagement, engagement))
                continue;

            if (participant.IsBroken || participant.IsInTransit || participant.IsRetreating
                || !ReferenceEquals(participant.CurrentProvince, origin)
                || !order.Divisions.Any(other => ReferenceEquals(other, participant)))
            {
                return false;
            }
        }

        // Un départ explicite d'une seule division n'est valide que s'il clôt la bataille
        // (au plus un camp capable restant, sans limite artificielle à 2 participants).
        var remaining = engagement.Participants
            .Where(d => ReferenceEquals(d.CurrentEngagement, engagement) && !ReferenceEquals(d, unit));
        return CountCapableCountries(remaining) <= 1;
    }

    private bool CanDivisionPhysicallyDepart(
        Engagement engagement,
        Province origin,
        Division unit,
        Province destination,
        MovementPlan plan,
        IReadOnlyList<Division> divisions)
    {
        return unit.Country is not null
            && !unit.IsBroken && !unit.IsInTransit && !unit.IsRetreating
            && ReferenceEquals(unit.CurrentEngagement, engagement)
            && ReferenceEquals(unit.CurrentProvince, origin)
            && plan.DurationHours > 0
            && double.IsFinite(plan.FuelPerHour)
            && plan.FuelPerHour >= 0
            && IsSafeExitProvince(origin, destination, unit.Country, divisions, _diplomacy);
    }

    private void ApplyValidatedTacticalDepartures(
        Engagement engagement,
        List<Division> participants,
        long currentHour,
        IReadOnlyList<Division>? divisions,
        IReadOnlyList<InfrastructureLink>? infrastructureLinks)
    {
        List<(Division Division, Province Destination, MovementPlan Plan)>? departing = null;
        HashSet<Division>? departingSet = null;

        void AddDeparting(Division division, Province destination, MovementPlan plan)
        {
            departingSet ??= new HashSet<Division>(ReferenceEqualityComparer.Instance);
            if (!departingSet.Add(division))
                return;
            departing ??= new List<(Division, Province, MovementPlan)>();
            departing.Add((division, destination, plan));
        }

        if (_withdrawals.Remove(engagement, out var explicitOrder)
            && CanDepart(engagement, explicitOrder))
        {
            AddDeparting(explicitOrder.Division, explicitOrder.Destination, explicitOrder.Plan);
        }

        TacticalDivisionCommandSystem? divisionCommander = null;
        if (_hourlyTacticalRegistrations.TryGetValue(engagement, out var registration)
            && registration.PreparedBattle is not null)
        {
            divisionCommander = registration.Orchestrator.DivisionCommander;
        }

        if (divisionCommander is not null
            && divisions is not null
            && engagement.Type == EngagementType.ProvinceBattle
            && engagement.Province is { } origin)
        {
            var links = infrastructureLinks ?? Array.Empty<InfrastructureLink>();
            for (int i = 0; i < participants.Count; i++)
            {
                var candidate = participants[i];
                if (divisionCommander.GetStatus(candidate) != TacticalDivisionRetreatStatus.ReadyToExit)
                    continue;

                var destination = divisionCommander.GetExitDestination(candidate);
                if (destination is null || !origin.IsNeighbourOf(destination))
                    continue;

                var plan = MovementSystem.CreateMovementPlan(origin, destination, links, candidate.Type);
                if (CanDivisionPhysicallyDepart(engagement, origin, candidate, destination, plan, divisions))
                    AddDeparting(candidate, destination, plan);
            }
        }

        if (departing is null || departing.Count == 0)
            return;

        // Ne lancer le départ hors de la bataille tactique que si l'ensemble des
        // divisions prêtes au bord laisse au plus un camp capable de combattre.
        var remaining = participants.Where(d => !departingSet!.Contains(d));
        if (CountCapableCountries(remaining) > 1)
            return;

        for (int i = 0; i < departing.Count; i++)
        {
            var (unit, destination, plan) = departing[i];
            unit.BeginRetreat([destination]);
            if (!unit.TryStartRetreatMovement(destination, plan))
                throw new InvalidOperationException("Validated retreat could not start.");
            unit.ConfirmNextSegmentStarted();
            participants.RemoveAll(d => ReferenceEquals(d, unit));
            divisionCommander?.MarkExited(unit, currentHour);
        }
    }

    private static int CountCapableCountries(IEnumerable<Division> divisions)
    {
        return divisions
            .Where(d => !d.IsBroken && d.Country is not null)
            .Select(d => d.Country!.Id)
            .Distinct()
            .Take(2)
            .Count();
    }
```

### Bloc 9 — Activation dans `AttachPreparedTacticalBattle` et surcharge `PrepareTacticalHours` (lignes 1824 et 2045–2097)

Ligne 1824, remplacer :

```csharp
        orchestrator.EnableDefaultCommandStatusReporting();
```

par :

```csharp
        orchestrator.EnableDefaultCommandStatusReporting();

        if (settings.EnableAutomaticReinforcements)
        {
            orchestrator.EnableAutonomousDivisionRetreats(built);
        }
```

Ligne 2045, remplacer :

```csharp
    internal void PrepareTacticalHours(long hour)
```

par :

```csharp
    internal void PrepareTacticalHours(long hour)
    {
        PrepareTacticalHours(hour, divisions: null);
    }

    internal void PrepareTacticalHours(long hour, IReadOnlyList<Division>? divisions)
```

Et ligne 2094 (dans la boucle finale de `PrepareTacticalHours`), remplacer :

```csharp
        foreach (var registration in automatic)
        {
            registration.Orchestrator.Run(hour);
            if (registration.SectorControl is { } sectorControl)
                sectorControl.Control.ApplyHourlyControl(hour, sectorControl.Layout);
        }
```

par :

```csharp
        foreach (var registration in automatic)
        {
            registration.Orchestrator.Run(hour, divisions);
            if (registration.SectorControl is { } sectorControl)
                sectorControl.Control.ApplyHourlyControl(hour, sectorControl.Layout);
        }
```

---

## 7. src/WoF.Simulation/Core/SimulationEngine.cs

### Bloc 10 — Passage de `_divisions` et `SupplyNetwork.Links` dans `Tick()` (lignes 58–66)

Remplacer :

```csharp
        Engagements.PrepareTacticalHours(nextHour);
        
        
        //Refuse un tick incomplet avant d'avancer le temps
        Engagements.EnsureTacticalHoursReady(nextHour);

        Clock.AdvanceOneHour();

        Engagements.ProcessEngagements(Clock.CurrentHour);
```

par :

```csharp
        Engagements.PrepareTacticalHours(nextHour, _divisions);
        
        
        //Refuse un tick incomplet avant d'avancer le temps
        Engagements.EnsureTacticalHoursReady(nextHour);

        Clock.AdvanceOneHour();

        Engagements.ProcessEngagements(Clock.CurrentHour, _divisions, SupplyNetwork.Links);
```

---

## 8. Nouveau fichier : tests/WoF.Simulation.Tests/Combat/Tactical/TacticalDivisionCommandTests.cs

Créer ce nouveau fichier avec le contenu complet ci-dessous.

```csharp
using WoF.Simulation.Core;
using WoF.Simulation.Diplomacy;
using WoF.Simulation.Military;
using WoF.Simulation.Military.Combat;
using WoF.Simulation.Military.Combat.Tactical;
using WoF.Simulation.Military.Composition;
using WoF.Simulation.Military.Organization;
using WoF.Simulation.World;
using WoF.Simulation.World.Terrain;

namespace WoF.Simulation.Tests.Combat.Tactical;

public sealed class TacticalDivisionCommandTests
{
    private static EngagementBattlePreparation Prepare(EngagementBattleTestScenario scenario)
    {
        Assert.True(EngagementBattleBuilder.TryBuild(
            scenario.Field, scenario.Battle, out var preparation, out _, scenario.Diplomacy));
        return preparation!;
    }

    private static TacticalHourlyCombatOrchestrator OrchestratorOf(
        EngagementSystem system, Engagement engagement)
    {
        Assert.True(system.TryGetHourlyRegistration(engagement, out var registration));
        return registration!.Orchestrator;
    }

    private static void Relocate(
        EngagementBattleBuildResult built, CompanyDeployment deployment, BattleSector destination)
    {
        deployment.ApplyMovementArrival(destination, deployment.Role, isInTransit: false);
        built.Map.RelocateCompany(deployment, destination, built.Layout.GetCellCenter(destination));
    }

    private static void MoveReserveToFront(EngagementBattleBuildResult built, Battalion battalion)
    {
        var units = built.Battle.GetBattalionDeployments(battalion);
        var reserve = Assert.Single(units, d => d.Role == CompanyDeploymentRole.Reserve);
        var front = units.First(d => d.Role == CompanyDeploymentRole.FrontLine);
        Relocate(built, reserve, front.Sector);
        reserve.ApplyMovementArrival(front.Sector, CompanyDeploymentRole.FrontLine);
    }

    private static void ExhaustBattalionUntilCompleted(
        SimulationEngine engine,
        TacticalBattle battle,
        TacticalHourlyCombatOrchestrator orchestrator,
        Battalion battalion)
    {
        var units = battle.GetBattalionDeployments(battalion);
        for (int i = 0; i < 40 && orchestrator.GetBattalionWithdrawalStatus(battalion) != TacticalBattalionWithdrawalStatus.Completed; i++)
        {
            if (orchestrator.GetBattalionWithdrawalStatus(battalion) != TacticalBattalionWithdrawalStatus.Withdrawing)
            {
                foreach (var u in units) u.Company.Cohesion = 10.0;
            }
            engine.Tick();
        }

        Assert.Equal(TacticalBattalionWithdrawalStatus.Completed,
            orchestrator.GetBattalionWithdrawalStatus(battalion));
    }

    private static Division CreateMultiBattalionDivision(
        string name, Country country, Province province, int battalionCount, int companiesPerBattalion = 4)
    {
        const int men = 100;
        var division = new Division(
            name, province, fuel: 100, ammunition: 100, country: country,
            composition: new DivisionComposition(
                manpower: battalionCount * companiesPerBattalion * men,
                infantryEquipment: 0, artillery: 0, tanks: 0));

        var regiment = new Regiment(1, "R1");
        for (int b = 1; b <= battalionCount; b++)
        {
            var battalion = new Battalion(b, $"B{b}", BattalionType.Infantry);
            for (int c = 1; c <= companiesPerBattalion; c++)
            {
                battalion.AddCompany(new Company(c, $"C{b}-{c}", CompanyType.Infantry,
                    new CompanyComposition(manpower: men)));
            }
            regiment.AddBattalion(battalion);
        }

        division.AddRegiment(regiment);
        division.EnableHierarchicalResources();
        return division;
    }

    [Fact]
    public void DivisionHqWaitsForDelayedReportsAndDoesNotRetreatWhileLinkBrokenOrBattalionHolds()
    {
        // Partie A : délai de transmission + coupure de liaison empêchent la retraite omnisciente.
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(menPerCompany: 100, engine: engine, withRegiment: true);
        var built = scenario.System.AttachPreparedTacticalBattle(
            Prepare(scenario), new TacticalReactionMovementProfile(metersPerHour: 1_000_000));
        var orchestrator = OrchestratorOf(scenario.System, scenario.Battle);
        var relay = Assert.IsType<TacticalCommandStatusRelay>(orchestrator.CommandStatus);

        var battalion = scenario.First.Battalions[0];
        var regiment = battalion.ParentRegiment!;
        MoveReserveToFront(built, battalion);

        ExhaustBattalionUntilCompleted(engine, built.Battle, orchestrator, battalion);

        // À l'heure exacte où le bataillon passe Completed, le QG ne l'a pas encore reçu : aucune retraite !
        Assert.Equal(TacticalDivisionRetreatStatus.Engaged, orchestrator.GetDivisionRetreatStatus(scenario.First));
        Assert.True(scenario.Battle.IsActive);

        // Couper la liaison Régiment -> Division avant l'arrivée du rapport Completed.
        var regNode = relay.Network.ForRegiment(regiment);
        var regToDiv = Assert.Single(relay.Network.Outgoing(regNode));
        relay.Network.SetOperational(regToDiv, false);

        engine.Tick();
        engine.Tick();
        // Le rapport n'est jamais parvenu au QG : la division reste Engaged et ne retraite pas.
        Assert.Equal(TacticalDivisionRetreatStatus.Engaged, orchestrator.GetDivisionRetreatStatus(scenario.First));
        Assert.True(scenario.Battle.IsActive);
        Assert.False(scenario.First.IsRetreating);

        // Partie B : sur une division à 2 bataillons de front, le décrochage d'un seul bataillon ne suffit pas.
        var engine2 = new SimulationEngine();
        var red = new Country(1, "Rouge");
        var blue = new Country(2, "Bleu");
        var province = new Province(1, "Champ", TerrainType.Plains, blue);
        var border = new Province(2, "Voisine", TerrainType.Plains, red);
        province.ConnectTo(border);
        var catalog = new ProvinceTerrainCatalog(20261125);
        catalog.SetBorders(province, [new ProvinceNeighborBorder(border.Id, 90, 1)]);
        catalog.SetBorders(border, [new ProvinceNeighborBorder(province.Id, 270, 1)]);
        var cache = new ProvinceBattlefieldGridCache(catalog);

        var twoBattalionRed = CreateMultiBattalionDivision("Rouge2", red, province, battalionCount: 2);
        var blueDiv = CreateMultiBattalionDivision("Bleu1", blue, province, battalionCount: 1);
        engine2.AddDivision(twoBattalionRed);
        engine2.AddDivision(blueDiv);
        engine2.DeclareWar(red, blue);
        engine2.Clock.AdvanceOneHour();
        engine2.Engagements.DetectProvinceEngagements(engine2.Divisions, engine2.Clock.CurrentHour);
        var eng2 = Assert.Single(engine2.Engagements.ActiveEngagements);
        Assert.True(EngagementBattleBuilder.TryBuild(
            cache.GetOrGenerate(eng2), eng2, out var prep2, out _, engine2.Diplomacy));
        var built2 = engine2.Engagements.AttachPreparedTacticalBattle(
            prep2!, new TacticalReactionMovementProfile(metersPerHour: 1_000_000));
        var orch2 = OrchestratorOf(engine2.Engagements, eng2);

        var b1 = twoBattalionRed.Battalions[0];
        var b2 = twoBattalionRed.Battalions[1];
        MoveReserveToFront(built2, b1);
        MoveReserveToFront(built2, b2);

        ExhaustBattalionUntilCompleted(engine2, built2.Battle, orch2, b1);
        engine2.Tick(); // Le QG reçoit le rapport Completed de B1, mais B2 tient encore.
        Assert.True(orch2.CommandStatus!.TryGetDivisionBattalionReport(twoBattalionRed, b1, out var b1Report));
        Assert.True(b1Report!.Snapshot.HasWithdrawn);
        Assert.Equal(TacticalDivisionRetreatStatus.Engaged, orch2.GetDivisionRetreatStatus(twoBattalionRed));
        Assert.True(eng2.IsActive);

        // Dès que B2 décroche aussi et que son rapport arrive au QG, la division ordonne la retraite.
        ExhaustBattalionUntilCompleted(engine2, built2.Battle, orch2, b2);
        engine2.Tick();
        Assert.NotEqual(TacticalDivisionRetreatStatus.Engaged, orch2.GetDivisionRetreatStatus(twoBattalionRed));
    }

    [Fact]
    public void AutonomousRetreatMovesProgressivelyToExitBorderThenTransitsToFriendlyProvince()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(menPerCompany: 100, engine: engine, withRegiment: true);
        // Vitesse finie (100 m/h) pour observer plusieurs heures de marche tactique vers le bord de sortie.
        var built = scenario.System.AttachPreparedTacticalBattle(
            Prepare(scenario), new TacticalReactionMovementProfile(metersPerHour: 100));
        var orchestrator = OrchestratorOf(scenario.System, scenario.Battle);

        var battalion = scenario.First.Battalions[0];
        MoveReserveToFront(built, battalion);

        ExhaustBattalionUntilCompleted(engine, built.Battle, orchestrator, battalion);
        Assert.Equal(TacticalDivisionRetreatStatus.Engaged, orchestrator.GetDivisionRetreatStatus(scenario.First));

        // H + 1 : le QG reçoit Completed et ordonne la retraite progressive vers le bord de Border.
        engine.Tick();
        Assert.Equal(TacticalDivisionRetreatStatus.RetreatingToBorder,
            orchestrator.GetDivisionRetreatStatus(scenario.First));
        Assert.Same(scenario.Border, orchestrator.GetDivisionExitDestination(scenario.First));
        Assert.True(scenario.Battle.IsActive);
        Assert.Same(scenario.Battle, scenario.First.CurrentEngagement);
        Assert.Same(scenario.Province, scenario.First.CurrentProvince);
        Assert.False(scenario.First.IsRetreating);

        var firstUnits = built.Battle.GetBattalionDeployments(battalion);
        Assert.Contains(firstUnits, u => u.IsInTransit);

        // Marche progressive sur plusieurs heures dans la province avant d'atteindre le bord.
        int marchingHours = 0;
        while (scenario.Battle.IsActive && marchingHours < 30)
        {
            Assert.Equal(TacticalDivisionRetreatStatus.RetreatingToBorder,
                orchestrator.GetDivisionRetreatStatus(scenario.First));
            marchingHours++;
            engine.Tick();
        }

        // La division n'a pas disparu instantanément : elle a marché vers le bord, puis engagé son transit inter-provincial.
        Assert.True(marchingHours >= 2);
        Assert.False(scenario.Battle.IsActive);
        Assert.Equal(TacticalDivisionRetreatStatus.Exited, orchestrator.GetDivisionRetreatStatus(scenario.First));
        Assert.True(scenario.First.IsRetreating);
        Assert.False(scenario.First.IsBroken);
        Assert.Null(scenario.First.CurrentProvince);
        Assert.NotNull(scenario.First.Transit);
        Assert.Same(scenario.Border, scenario.First.Transit!.Destination);
        Assert.True(scenario.First.Transit.RemainingHours > 0);
        Assert.Same(scenario.Blue, scenario.Battle.WinnerCountry);
        Assert.Same(scenario.Blue, scenario.Province.Controller);

        // Chaque compagnie survivante a atteint une case réelle du bord de Border avant la sortie.
        var borderCells = built.Layout.Grid.GetBorderCells(scenario.Border.Id).ToHashSet();
        Assert.All(firstUnits, u => Assert.Contains(built.Layout.GetCellIndex(u.Sector), borderCells));

        // Le transit stratégique progresse ensuite heure par heure jusqu'à l'arrivée dans Border.
        int transitHours = 0;
        while (scenario.First.IsInTransit && transitHours < 20)
        {
            transitHours++;
            engine.Tick();
        }

        Assert.True(transitHours >= 1);
        Assert.Same(scenario.Border, scenario.First.CurrentProvince);
        Assert.False(scenario.First.IsRetreating);
    }

    [Fact]
    public void EncircledDivisionStaysEngagedInSectorAndExitsIfCorridorReopens()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(menPerCompany: 100, engine: engine, withRegiment: true);
        var built = scenario.System.AttachPreparedTacticalBattle(
            Prepare(scenario), new TacticalReactionMovementProfile(metersPerHour: 1_000_000));
        var orchestrator = OrchestratorOf(scenario.System, scenario.Battle);

        // Occuper la province voisine amie Border avec une division ennemie : First est encerclée.
        var blocker = EngagementBattleTestScenario.Formation(scenario.Border, scenario.Blue, menPerCompany: 50);
        engine.AddDivision(blocker);

        var battalion = scenario.First.Battalions[0];
        MoveReserveToFront(built, battalion);
        ExhaustBattalionUntilCompleted(engine, built.Battle, orchestrator, battalion);

        // Repositionner une compagnie survivante hors de la zone arrière pour prouver le repli en secteur.
        var units = built.Battle.GetBattalionDeployments(battalion);
        var stray = units[0];
        var frontGrandId = built.InitialZones!.EnteringFrontSectorIds[0];
        var frontCell = built.Layout.Partition.GetSector(frontGrandId).Cells
            .First(cell => built.Layout.TryGetSector(cell, out var s) && !built.Battle.Deployments.Any(d => ReferenceEquals(d.Sector, s)));
        Relocate(built, stray, built.Layout.GetSector(frontCell));
        stray.ApplyMovementArrival(built.Layout.GetSector(frontCell), CompanyDeploymentRole.FrontLine);

        // H + 1 : le QG reçoit Completed, constate l'encerclement, reste engagé et replie la compagnie vers la zone arrière.
        engine.Tick();
        Assert.Equal(TacticalDivisionRetreatStatus.EncircledFallback,
            orchestrator.GetDivisionRetreatStatus(scenario.First));
        Assert.Null(orchestrator.GetDivisionExitDestination(scenario.First));
        Assert.True(scenario.Battle.IsActive);
        Assert.Same(scenario.Battle, scenario.First.CurrentEngagement);
        Assert.Same(scenario.Province, scenario.First.CurrentProvince);
        Assert.False(scenario.First.IsRetreating);
        Assert.True(stray.IsInTransit);

        // H + 2 : la compagnie rejoint un grand secteur arrière et la division reste engagée sur place.
        engine.Tick();
        var rearIds = built.InitialZones.EnteringRearSectorIds.ToHashSet();
        Assert.False(stray.IsInTransit);
        Assert.Equal(CompanyDeploymentRole.Reserve, stray.Role);
        Assert.Contains(built.Layout.Partition.GetSectorOfCell(built.Layout.GetCellIndex(stray.Sector)).Id, rearIds);
        Assert.Equal(TacticalDivisionRetreatStatus.EncircledFallback,
            orchestrator.GetDivisionRetreatStatus(scenario.First));
        Assert.True(scenario.Battle.IsActive);

        // Retirer l'ennemi mais passer Border sous contrôle ennemi : la province vide ennemie reste fermée.
        var safeEscape = new Province(3, "Arrière Bleu", TerrainType.Plains, scenario.Blue);
        scenario.Border.ConnectTo(safeEscape);
        Assert.True(blocker.TryStartMovement(safeEscape, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));
        scenario.Border.ChangeController(scenario.Blue);
        engine.Tick();
        Assert.Same(safeEscape, blocker.CurrentProvince);
        Assert.Equal(TacticalDivisionRetreatStatus.EncircledFallback,
            orchestrator.GetDivisionRetreatStatus(scenario.First));
        Assert.True(scenario.Battle.IsActive);

        // Libération politique de Border : le corridor ami sûr se rouvre, First bascule vers la sortie progressive.
        scenario.Border.ChangeController(scenario.Red);
        for (int i = 0; i < 10 && scenario.Battle.IsActive; i++)
            engine.Tick();

        Assert.False(scenario.Battle.IsActive);
        Assert.Equal(TacticalDivisionRetreatStatus.Exited, orchestrator.GetDivisionRetreatStatus(scenario.First));
        Assert.True(scenario.First.IsRetreating);
        Assert.Same(scenario.Border, scenario.First.Transit!.Destination);
    }

    [Fact]
    public void MultiDivisionBattleAllowsExitOfOutnumberedSideAndHoldsSingleAllyAtBorderUntilAllReady()
    {
        // Partie A : 1 vs 2 (3 participants après renfort ennemi) -> la division seule peut sortir et clore la bataille.
        var engine1 = new SimulationEngine();
        var s1 = new EngagementBattleTestScenario(menPerCompany: 100, engine: engine1, withRegiment: true);
        var built1 = s1.System.AttachPreparedTacticalBattle(
            Prepare(s1), new TacticalReactionMovementProfile(metersPerHour: 1_000_000));
        var orch1 = OrchestratorOf(s1.System, s1.Battle);

        var enemyReinforcement = EngagementBattleTestScenario.Formation(s1.Province, s1.Blue, menPerCompany: 50, companiesPerBattalion: 1);
        engine1.AddDivision(enemyReinforcement);

        engine1.Tick(); // Admission du renfort ennemi dans la zone arrière de Blue (3 participants).
        Assert.Equal(3, s1.Battle.Participants.Count);

        var firstB1 = s1.First.Battalions[0];
        MoveReserveToFront(built1, firstB1);
        ExhaustBattalionUntilCompleted(engine1, built1.Battle, orch1, firstB1);

        for (int i = 0; i < 6 && s1.Battle.IsActive; i++)
            engine1.Tick();

        Assert.False(s1.Battle.IsActive);
        Assert.Equal(TacticalDivisionRetreatStatus.Exited, orch1.GetDivisionRetreatStatus(s1.First));
        Assert.True(s1.First.IsRetreating);
        Assert.Same(s1.Border, s1.First.Transit!.Destination);
        Assert.Same(s1.Blue, s1.Battle.WinnerCountry);

        // Partie B : 2 vs 1 (renfort ami Red) -> First attend au bord en ReadyToExit tant qu'Ally combat encore,
        // puis les deux divisions Red évacuent ensemble dès qu'Ally atteint aussi le bord.
        var engine2 = new SimulationEngine();
        var s2 = new EngagementBattleTestScenario(menPerCompany: 100, engine: engine2, withRegiment: true);
        var built2 = s2.System.AttachPreparedTacticalBattle(
            Prepare(s2), new TacticalReactionMovementProfile(metersPerHour: 1_000_000));
        var orch2 = OrchestratorOf(s2.System, s2.Battle);

        var ally = EngagementBattleTestScenario.Formation(s2.Border, s2.Red, menPerCompany: 50, companiesPerBattalion: 1, withRegiment: true);
        engine2.AddDivision(ally);
        Assert.True(ally.TryStartMovement(s2.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));

        engine2.Tick(); // Admission d'Ally (2 Red vs 1 Blue = 3 participants).
        Assert.Equal(3, s2.Battle.Participants.Count);

        // Placer Ally en première ligne avec une mission de grand secteur.
        var allyBattalion = ally.Battalions[0];
        var allyUnit = Assert.Single(built2.Battle.GetBattalionDeployments(allyBattalion));
        var allyFrontGrand = built2.InitialZones!.EnteringFrontSectorIds[0];
        var allyFrontCell = built2.Layout.Partition.GetSector(allyFrontGrand).Cells
            .First(cell => built2.Layout.TryGetSector(cell, out var s) && !built2.Battle.Deployments.Any(d => ReferenceEquals(d.Sector, s)));
        Relocate(built2, allyUnit, built2.Layout.GetSector(allyFrontCell));
        allyUnit.ApplyMovementArrival(built2.Layout.GetSector(allyFrontCell), CompanyDeploymentRole.FrontLine);
        built2.Battle.BattalionAssessments.SetPriorityGrandSectors(allyBattalion, built2.Layout, [allyFrontGrand]);

        var firstB2 = s2.First.Battalions[0];
        MoveReserveToFront(built2, firstB2);
        ExhaustBattalionUntilCompleted(engine2, built2.Battle, orch2, firstB2);

        // Laisser First recevoir Completed et marcher jusqu'au bord : elle passe ReadyToExit mais reste engagée.
        for (int i = 0; i < 4; i++)
            engine2.Tick();

        Assert.Equal(TacticalDivisionRetreatStatus.ReadyToExit, orch2.GetDivisionRetreatStatus(s2.First));
        Assert.True(s2.Battle.IsActive);
        Assert.Same(s2.Battle, s2.First.CurrentEngagement);
        Assert.False(s2.First.IsRetreating);

        // Maintenant Ally décroche aussi et atteint le bord -> les deux évacuent ensemble.
        ExhaustBattalionUntilCompleted(engine2, built2.Battle, orch2, allyBattalion);
        for (int i = 0; i < 6 && s2.Battle.IsActive; i++)
            engine2.Tick();

        Assert.False(s2.Battle.IsActive);
        Assert.Equal(TacticalDivisionRetreatStatus.Exited, orch2.GetDivisionRetreatStatus(s2.First));
        Assert.Equal(TacticalDivisionRetreatStatus.Exited, orch2.GetDivisionRetreatStatus(ally));
        Assert.True(s2.First.IsRetreating);
        Assert.True(ally.IsRetreating);
        Assert.Same(s2.Border, s2.First.Transit!.Destination);
        Assert.Same(s2.Border, ally.Transit!.Destination);
    }

    [Fact]
    public void BlockedBorderRouteFallsBackToEncircledWithoutPartialMovement()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(menPerCompany: 100, engine: engine, withRegiment: true);
        var built = scenario.System.AttachPreparedTacticalBattle(
            Prepare(scenario), new TacticalReactionMovementProfile(metersPerHour: 200));
        var orchestrator = OrchestratorOf(scenario.System, scenario.Battle);

        // Vérifier d'abord le chemin rapide sur une heure calme (0 transition).
        engine.Tick();
        Assert.Empty(orchestrator.LastDivisionCommandPhase!.Transitions);
        Assert.Equal(TacticalDivisionRetreatStatus.Engaged, orchestrator.GetDivisionRetreatStatus(scenario.First));

        var battalion = scenario.First.Battalions[0];
        MoveReserveToFront(built, battalion);
        ExhaustBattalionUntilCompleted(engine, built.Battle, orchestrator, battalion);

        // Vérifier le rejet atomique de TryOrderDivisionRetreat si une destination est occupée par l'ennemi.
        var firstUnits = built.Battle.GetBattalionDeployments(battalion);
        var enemySector = built.Battle.GetBattalionDeployments(scenario.Second.Battalions[0])[0].Sector;
        var invalidTargets = firstUnits.Select((_, idx) => idx == 0 ? enemySector : firstUnits[idx].Sector).ToArray();
        Assert.False(orchestrator.ReactionExecution!.TryOrderDivisionRetreat(
            built, scenario.First, firstUnits, invalidTargets, engine.Clock.CurrentHour, _ => true, out int started));
        Assert.Equal(0, started);
        Assert.All(firstUnits, u => Assert.False(u.IsInTransit));

        // H + 1 : First démarre sa marche tactique vers le bord de Border (200 m/h = 1 case par heure).
        engine.Tick();
        Assert.Equal(TacticalDivisionRetreatStatus.RetreatingToBorder,
            orchestrator.GetDivisionRetreatStatus(scenario.First));

        // Placer une compagnie ennemie de Second sur la prochaine case de route d'une compagnie de First en transit.
        var movingOrder = orchestrator.ReactionExecution!.PendingMovements
            .First(m => ReferenceEquals(m.Company.Company.ParentBattalion, battalion));
        var blockedSector = movingOrder.Route[1];
        var enemyUnit = built.Battle.GetBattalionDeployments(scenario.Second.Battalions[0])[0];
        Relocate(built, enemyUnit, blockedSector);

        // Avancer jusqu'à l'interruption et la bascule en EncircledFallback.
        bool reachedEncircled = false;
        for (int i = 0; i < 30; i++)
        {
            engine.Tick();
            if (orchestrator.GetDivisionRetreatStatus(scenario.First) == TacticalDivisionRetreatStatus.EncircledFallback)
            {
                reachedEncircled = true;
                break;
            }
        }

        Assert.True(reachedEncircled);
        Assert.Contains(orchestrator.LastDivisionCommandPhase!.Transitions,
            t => ReferenceEquals(t.Division, scenario.First)
                && t.Kind == TacticalDivisionCommandTransitionKind.RetreatInterrupted);
        Assert.True(scenario.Battle.IsActive);
        Assert.Same(scenario.Battle, scenario.First.CurrentEngagement);
        Assert.False(scenario.First.IsRetreating);
        Assert.Equal(TacticalDivisionRetreatStatus.EncircledFallback,
            orchestrator.GetDivisionRetreatStatus(scenario.First));
    }
}
```

---

## 9. Entrée à ajouter à la fin de Journaux_Dev.md

Ajouter ce bloc à la fin de `Journaux_Dev.md` (en laissant `# COMMIT #` vide ; il sera complété lors de la saisie suivante).

```markdown
# COMMIT #
**Étape 2b — Retraite divisionnaire autonome progressive et encerclement**

Jusqu’ici, une division engagée dans une bataille tactique ne pouvait quitter la province que sur appel manuel (`TryRequestDeparture`), limité à deux participants et sans évacuation tactique progressive vers le bord de sortie. Cette itération introduit la décision autonome et non omnisciente du QG divisionnaire à partir des rapports reçus en Étape 2a, la retraite progressive en deux temps, le maintien sur place en cas d’encerclement et la généralisation des départs multi-divisions.

**Règle et modifications**

`TacticalDivisionCommandSystem` est introduit dans le moteur tactique et évalue les divisions engagées dans une bataille de province (`EngagementType.ProvinceBattle`) exclusivement à partir de la connaissance reçue par leur QG dans `TacticalCommandStatusRelay` (`TryGetDivisionBattalionReport`). Il n’ordonne la retraite que lorsque tous les bataillons déployés de la division ont transmis un rapport `HasWithdrawn == true` (`WithdrawalStatus == Completed`). Pour préserver la montée en charge, un chemin rapide $O(1)$ court-circuite l’évaluation dès qu’aucune division n’est en retraite/encerclement et qu’aucun saut de rapport n’a été livré depuis l’heure précédente (`_lastEvaluatedDeliveredHops == _commandStatus.DeliveredHopCount`), tandis que l’index des bataillons et compagnies par division se met à jour incrémentalement sur `_battle.Deployments.Count`.

Lorsque le QG décide la retraite, il interroge la source unique `EngagementSystem.SelectSafeExitProvince` (priorité à `Engagement.GetEntryProvince(division)`, puis première province voisine contrôlée par le pays et libre de toute division hostile par identifiant croissant). Si une sortie amie sûre existe, `TacticalDivisionCommandSystem` sélectionne des cases libres sur le bord réel de sortie (`layout.Grid.GetBorderCells(exitProvince.Id)`) et déclenche le mouvement progressif des compagnies survivantes (`RetreatingToBorder`) via `TacticalReactionExecutionState.TryOrderDivisionRetreat` — qui factorise avec `TryWithdrawBattalion` le cœur atomique `TryOrderCollectiveWithdrawal` (zéro duplication). La division reste physiquement engagée dans la province pendant sa marche jusqu’au bord, puis passe en `ReadyToExit` une fois toutes ses compagnies survivantes arrivées. En l’absence de sortie amie sûre — ou si la route vers le bord est coupée en chemin (`RetreatInterrupted`) — la division passe en `EncircledFallback`, reste engagée sur place et replie ses compagnies survivantes dans un grand secteur libre de sa zone arrière en réutilisant les utilitaires partagés de `TacticalBattalionWithdrawalCommandSystem` (`TrySelectFreeRearSectors`, `IndexRearGrandSectors` et `TryResolveCampSide`, étendu par pays aux divisions de renfort). Si une province voisine redevient amie et sûre par la suite, le QG bascule vers `RetreatingToBorder`.

`TacticalHourlyCombatOrchestrator` active le service via `EnableAutonomousDivisionRetreats`, l’exécute à la fin de `Run(hour, allDivisions)` après `CommandStatus.ProcessHour` et expose `GetDivisionRetreatStatus`, `GetDivisionExitDestination` et `LastDivisionCommandPhase`. `EngagementSystem.AttachPreparedTacticalBattle` l’active automatiquement lorsque `EnableAutomaticReinforcements` est actif. Dans `EngagementSystem.ProcessEngagements`, `ApplyValidatedTacticalDepartures` supprime la limite fixe `Participants.Count == 2` et lance le transit stratégique progressif (`BeginRetreat` + `TryStartRetreatMovement` avec `MovementSystem.CreateMovementPlan`) dès que l’ensemble des divisions prêtes au bord (ou un ordre explicite validé) laisse au plus un camp capable de combattre ; si un allié du même camp combat encore, la division prête reste en `ReadyToExit` au bord de sortie. `SimulationEngine.Tick()` transmet `_divisions` à `PrepareTacticalHours` et `_divisions` + `SupplyNetwork.Links` à `ProcessEngagements` via des surcharges internes rétrocompatibles.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
|---|---|
| `DivisionHqWaitsForDelayedReportsAndDoesNotRetreatWhileLinkBrokenOrBattalionHolds` | Vérifier la non-omniscience du QG (délai de transmission et coupure de liaison) et l’absence de retraite tant qu’un seul bataillon de la division tient encore. |
| `AutonomousRetreatMovesProgressivelyToExitBorderThenTransitsToFriendlyProvince` | Prouver la retraite progressive en deux temps : marche tactique sur plusieurs heures jusqu’aux cases `GetBorderCells` tout en restant engagée, puis transit inter-provincial progressif jusqu’à la province voisine amie sûre et clôture de l’engagement. |
| `EncircledDivisionStaysEngagedInSectorAndExitsIfCorridorReopens` | Vérifier le maintien en engagement et le repli d’une compagnie dans un secteur arrière face à une voisine occupée ou contrôlée par l’ennemi, puis l’évacuation progressive dès réouverture du corridor ami sûr. |
| `MultiDivisionBattleAllowsExitOfOutnumberedSideAndHoldsSingleAllyAtBorderUntilAllReady` | Vérifier la généralisation au-delà de 2 participants : sortie autonome en 1 vs 2 après renfort ennemi, et attente en `ReadyToExit` au bord d’une division alliée en 2 vs 1 jusqu’à sortie conjointe. |
| `BlockedBorderRouteFallsBackToEncircledWithoutPartialMovement` | Vérifier le chemin rapide calme, le rejet atomique d’une destination occupée par l’ennemi dans `TryOrderDivisionRetreat` et la bascule en `EncircledFallback` après interruption de route en chemin (`BlockedByEnemy`). |
```

---

## 10. Pré-vérification des blocs en copie isolée (16 décembre 2026)

Sur une archive isolée de `9bfc3b1973ba6cf1da1edf9850ed49b5fdace1b8` complétée par les sept fichiers C# ci-dessus, sous Debian WSL avec le SDK `.NET 10.0.401` (`global.json`) et restauration hors ligne :

- **Build Release (`PrototypeWoF.slnx`) :** 0 avertissement, 0 erreur.
- **Tests ciblés (`TacticalDivisionCommandTests`) :** 5 réussis, 0 échec, 0 ignoré.
- **Suite complète (`PrototypeWoF.slnx`) :** 1 237 réussis, 0 échec, 0 ignoré.
- **Mutations jetables :** 22 compilées, **22 détectées, 0 survivante** (couvrant les 6 fichiers de production : non-omniscience du QG, exigence de tous les bataillons, marche progressive vers le bord vs sortie instantanée, attente de transit, contrôle d’arrivée sur la zone de bord, non-relance immédiate sur le même bord coupé, réouverture du corridor depuis l’encerclement, repli en secteur encerclé, index incrémental des divisions, utilisation des `GetBorderCells`, résolution de camp des renforts par pays, rejet de case occupée par l’ennemi, décompte `startedMovements`, appel dans `Orchestrator.Run`, contrôle d’ennemi et de contrôleur dans `IsSafeExitProvince`, attente en 2 vs 1, levée de `Participants.Count == 2`, `MarkExited`, activation dans `AttachPreparedTacticalBattle`, passage de `_divisions` et `SupplyNetwork.Links` dans `SimulationEngine.Tick`).
- **Après restauration des sources :** build Release (0 avertissement, 0 erreur) et 1 237/1 237 tests réussis.
