# WoF — Étape 1b · Missions génériques et décrochage collectif dans le moteur

[Reprise](ETAT_PROJET.md) · [Décision du 14 décembre 2026](CONCEPTION_CHAMP_DE_BATAILLE.md#L304) · [Décrochage et fin d’engagement](CONCEPTION_WOF.md#L75)

**Départ `4765bacecaf5da9806f5ac2a03c1cb315c3b6c9e`** sur `Combat_Refonte_Universel`. Le guide de l’Étape 1a reste consultable avec `git show 4765bac:docs/ITERATION_EN_COURS.md`.

## 1. Saisie et comportement attendu

Le créateur a validé le 14 décembre 2026 ce lot de neuf fichiers (quatre C# de production dont un nouveau, une classe de tests, le journal et trois documents) afin de rapatrier dans le moteur générique les **trois seules briques encore absentes du moteur** et de supprimer le code remplacé dans `TacticalAdvancePlaytest` dans le même lot :

1. Appel automatique à `EngagementBattleBuilder.AssignInitialBattalionMissions(built)` et activation du commandement de décrochage dans `EngagementSystem.AttachPreparedTacticalBattle` lorsque le mouvement tactique et les renforts automatiques sont activés.
2. Sélection dynamique et frugale des cases arrière libres dans la zone arrière du camp (`TacticalBattalionWithdrawalCommandSystem`), sans figer les places à H0 ni parcourir les 18 000 cases de la province.
3. Orchestration horaire du décrochage collectif après échec d’un renfort (2 nouvelles heures consécutives sous `RiskThreshold` après l’arrivée effective) ou en rupture confirmée sans réserve disponible, en déléguant toute exécution atomique à `TacticalReactionExecutionState.TryWithdrawBattalion` (zéro duplication).

**Frugalité à grande échelle (milliers de compagnies).** `TacticalBattalionWithdrawalCommandSystem.EvaluateHour` traite en **$O(1)$** tout bataillon calme (un seul lookup de dictionnaire et un `continue`, sans appel à `GetBattalionDeployments`, sans parcours de grille et sans allocation). Les index par bataillon et d’occupation des cases ne sont construits paresseusement qu’au plus une fois par heure lorsqu’au moins un bataillon est effectivement en crise ou en repli, et la recherche des places arrière explore grand secteur par grand secteur (~37 cases par grand secteur) au lieu des 18 000 cases de la province.

**Rencontre Azur–Ambre.** Avec les missions par grand secteur (1a), chaque bataillon évalue ses deux compagnies de front ensemble. La rencontre place désormais les deux compagnies de front d’Ambre 1 sur des cases voisines non boisées face aux deux compagnies de front d’Azur 1 (avec `FacingDegrees` recalculé vers le vis-à-vis), et la variante « Azur éprouvé » place les deux compagnies de front d’Azur 1 à 75 de cohésion et sa réserve à 0. `TacticalAdvancePlaytest` supprime `PrepareMissions` et toute logique décisionnelle dans `UpdateMission` pour devenir un simple adaptateur d’affichage lisant les phases publiées par l’orchestrateur. `TacticalBattleWindow.cs` reste inchangé.

Créer le fichier du §2, saisir les blocs des §3 à §6 puis l’entrée du journal du §8 (en conservant `# COMMIT 4765bacecaf5da9806f5ac2a03c1cb315c3b6c9e #` déjà renseigné localement à `Journaux_Dev.md:9396`). Les numéros de ligne désignent **le commit de départ (`4765bac`)**.

## 2. Nouveau fichier : src/WoF.Simulation/Military/Combat/Tactical/TacticalBattalionWithdrawalCommandSystem.cs

Créer ce nouveau fichier avec le contenu complet ci-dessous.

```csharp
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

        if (occupiedSectors is null)
        {
            occupiedSectors = new HashSet<BattleSector>(ReferenceEqualityComparer.Instance);
            foreach (var deployment in _battle.Deployments)
                occupiedSectors.Add(deployment.Sector);
            foreach (var movement in _movements.PendingMovements)
                occupiedSectors.Add(movement.Destination);
        }

        var layout = _built.Layout;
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

    private bool TryGetRearSectors(
        Battalion battalion,
        out (int Id, TacticalPoint Center)[] rearSectors,
        out HashSet<int> rearSet)
    {
        if (battalion.ParentDivision is { } division)
        {
            if (_zones.EnteringDivisions.Any(d => ReferenceEquals(d, division)))
            {
                rearSectors = _enteringRearSectors;
                rearSet = _enteringRearSet;
                return rearSectors.Length > 0;
            }

            if (_zones.FacingDivisions.Any(d => ReferenceEquals(d, division)))
            {
                rearSectors = _facingRearSectors;
                rearSet = _facingRearSet;
                return rearSectors.Length > 0;
            }
        }

        rearSectors = Array.Empty<(int, TacticalPoint)>();
        rearSet = _enteringRearSet;
        return false;
    }

    private HashSet<int> GetRearSet(Battalion battalion)
    {
        if (battalion.ParentDivision is { } division
            && _zones.EnteringDivisions.Any(d => ReferenceEquals(d, division)))
        {
            return _enteringRearSet;
        }
        return _facingRearSet;
    }

    private static (int Id, TacticalPoint Center)[] IndexRearGrandSectors(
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
```

## 3. src/WoF.Simulation/Military/Combat/TacticalHourlyCombatOrchestrator.cs

### Bloc 1 · Exposer le commandement de décrochage et son bilan horaire

[TacticalHourlyCombatOrchestrator.cs:132](../src/WoF.Simulation/Military/Combat/TacticalHourlyCombatOrchestrator.cs#L132) · **Avant la ligne 132** (juste avant `private readonly Func<...>? _commandSituationCaptureOverride;`).

```csharp
    private TacticalBattalionWithdrawalCommandSystem?
        _automaticWithdrawalCommander;

    internal TacticalBattalionWithdrawalPhaseResult?
        LastBattalionWithdrawalPhase
    {
        get;
        private set;
    }

    internal TacticalBattalionWithdrawalStatus GetBattalionWithdrawalStatus(
        Battalion battalion)
    {
        ArgumentNullException.ThrowIfNull(battalion);
        return _automaticWithdrawalCommander?.GetStatus(battalion)
            ?? TacticalBattalionWithdrawalStatus.Idle;
    }

    internal void EnableAutomaticBattalionWithdrawals(
        EngagementBattleBuildResult built)
    {
        ArgumentNullException.ThrowIfNull(built);

        if (_lastCompletedHour is not null)
            throw new InvalidOperationException(
                "Automatic battalion withdrawals must be enabled before the first tactical hour.");

        if (ReactionExecution is null || _settings.BattalionAssessment is null
            || _settings.BattalionReactions is null)
        {
            throw new InvalidOperationException(
                "Automatic battalion withdrawals require movement, assessments and reactions.");
        }

        _automaticWithdrawalCommander =
            new TacticalBattalionWithdrawalCommandSystem(built, ReactionExecution);
    }
```

### Bloc 2 · Évaluer le décrochage collectif en fin de `Run(long hour)`

[TacticalHourlyCombatOrchestrator.cs:843–845](../src/WoF.Simulation/Military/Combat/TacticalHourlyCombatOrchestrator.cs#L843) · **Entre la fermeture de `if (_automaticReinforcementCommander is not null)` (ligne 843) et `return result;` (ligne 845).**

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
```

## 4. src/WoF.Simulation/Military/Combat/EngagementSystem.cs

### Bloc 3 · Attribuer les missions de grand secteur et activer le décrochage à l’attachement

[EngagementSystem.cs:1812–1815](../src/WoF.Simulation/Military/Combat/EngagementSystem.cs#L1812) · **Juste après la création de `var orchestrator = new TacticalHourlyCombatOrchestrator(...)` (ligne 1814), avant `var control = new TacticalSectorOccupationControl(...)`.**

```csharp
        if (settings.EnableAutomaticReinforcements)
        {
            EngagementBattleBuilder.AssignInitialBattalionMissions(built);
            orchestrator.EnableAutomaticBattalionWithdrawals(built);
        }
```

## 5. src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs

### Bloc 4 · Variante « Azur éprouvé » sur les deux compagnies de front

[TacticalAdvancePlaytest.cs:147–153](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L147) · **Remplacer les lignes 147 à 153.**

```csharp
        if (encounter && weakened)
        {
            // Le premier bataillon d'Azur commence avec son front et sa réserve éprouvés.
            var units = preparation.Companies.Where(p => ReferenceEquals(p.Battalion, battalion));
            foreach (var unit in units.Where(p => p.Role == CompanyDeploymentRole.FrontLine))
                unit.Company.Cohesion = 75;
            units.Single(p => p.Role == CompanyDeploymentRole.Reserve).Company.Cohesion = 0;
        }
```

### Bloc 5 · Remplacer la classe `Mission` décisionnelle par `BattalionViewRow` (affichage seul)

[TacticalAdvancePlaytest.cs:245–259](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L245) · **Remplacer les lignes 245 à 259.**

```csharp
    // Adaptateur d'affichage uniquement : les décisions de mission et de décrochage
    // appartiennent au moteur (EngagementBattleBuilder et TacticalBattalionWithdrawalCommandSystem).
    private sealed class BattalionViewRow(Battalion battalion, bool azure)
    {
        internal readonly Battalion Battalion = battalion;
        internal readonly bool Azure = azure;
        internal string Label => $"{(Azure ? "Azur" : "Ambre")} · {Battalion.Name}";
        internal string State = "En attente";
        internal string Action = "Aucun mouvement de réaction";
    }

    private readonly List<BattalionViewRow> _battalionRows = [];
```

### Bloc 6 · Placer les deux compagnies de front d’Ambre 1 face au grand secteur d’Azur 1

[TacticalAdvancePlaytest.cs:297–319](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L297) · **Remplacer les lignes 297 à 319.** Évite les cases boisées et les directions coupant le chemin de la réserve, puis recalcule `FacingDegrees` vers le vis-à-vis.

```csharp
        // Seule la rencontre déplace le front d'Ambre 1 au contact du front d'Azur 1 (grand secteur).
        _amber = amber;
        if (amber is not null)
        {
            preparation.EnsureCurrent();
            var prepared = preparation.Companies.ToArray();
            var azureFronts = placements.Where(p => p.Role == CompanyDeploymentRole.FrontLine)
                .OrderBy(p => p.Company.Id).ToArray();
            var amberBattalion = prepared.First(p => p.Role == CompanyDeploymentRole.FrontLine
                && ReferenceEquals(p.Battalion.ParentDivision, amber)).Battalion;
            var amberSlots = Enumerable.Range(0, prepared.Length)
                .Where(i => prepared[i].Role == CompanyDeploymentRole.FrontLine
                    && ReferenceEquals(prepared[i].Battalion, amberBattalion))
                .ToArray();
            if (amberSlots.Length < azureFronts.Length)
                throw new InvalidOperationException("Placement de rencontre indisponible.");

            int[] directions = [3, 4, 2, 1, 5, 0];
            for (int k = 0; k < azureFronts.Length; k++)
            {
                int cell = directions
                    .Select(d => grid.GetNeighborIndex(azureFronts[k].Cell, d))
                    .FirstOrDefault(candidate =>
                        candidate >= 0 && candidate != targetCell
                        && (grid.GetFeatures(candidate) & TerrainCellFeature.Woods) == 0
                        && prepared.All(p => p.Cell != candidate), -1);
                if (cell < 0)
                    throw new InvalidOperationException("Placement de rencontre indisponible.");

                double x = grid.GetCenterXMeters(cell), y = grid.GetCenterYMeters(cell);
                if (!grid.TryGetGroundElevation(x, y, out double z))
                    throw new InvalidOperationException("Altitude de rencontre inconnue.");

                int slot = amberSlots[k];
                double facing = EngagementCompanyPlacement.FaceNearest(
                    x, y, [(azureFronts[k].Point.XMeters, azureFronts[k].Point.YMeters)], 90);
                prepared[slot] = prepared[slot] with
                {
                    Cell = cell, Point = new TacticalPoint(x, y, z),
                    FacingDegrees = facing,
                    GrandSectorId = preparation.Field.Partition.GetSectorOfCell(cell).Id
                };
            }
            preparation = new EngagementBattlePreparation(preparation.Engagement, preparation.Zones, prepared);
        }
```

### Bloc 7 · Remplacer `PrepareMissions` par `InitializeBattalionRows`

1. [TacticalAdvancePlaytest.cs:348](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L348) · **Remplacer la ligne 348 :**

```csharp
        if (IsEncounter) InitializeBattalionRows();
```

2. [TacticalAdvancePlaytest.cs:371–416](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L371) · **Remplacer les lignes 371 à 416 :**

```csharp
    private void InitializeBattalionRows()
    {
        var battle = _built.Battle;
        var seen = new HashSet<Battalion>(ReferenceEqualityComparer.Instance);

        foreach (var deployment in battle.Deployments)
        {
            var battalion = deployment.Company.ParentBattalion!;
            if (!seen.Add(battalion)) continue;
            _battalionRows.Add(new BattalionViewRow(
                battalion, ReferenceEquals(battalion.ParentDivision, _order.Division)));
        }

        // À H0 les missions assignées par le moteur sont lisibles sans publier d'heure de combat.
        PublishBattalions(battle.BattalionAssessments.EvaluateAll(_orchestrator.BattalionAssessmentProfile!));
    }
```

### Bloc 8 · Remplacer `UpdateMission` par la lecture seule `SyncBattalionEvents` et mettre à jour `PublishBattalions`

1. [TacticalAdvancePlaytest.cs:447–455](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L447) · **Remplacer les lignes 447 à 455 :**

```csharp
        if (_orchestrator.LastBattalionReactionPhase is { } phase && phase.Hour == Hour)
        {
            if (IsActive)
                SyncBattalionEvents(phase);
            PublishBattalions(_orchestrator.LastBattalionAssessments);
        }
        else Battalions = [];
```

2. [TacticalAdvancePlaytest.cs:539–643](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L539) · **Remplacer les lignes 539 à 643 :**

```csharp
    private void SyncBattalionEvents(TacticalBattalionReactionPhaseResult phase)
    {
        var withdrawalPhase = _orchestrator.LastBattalionWithdrawalPhase;

        foreach (var row in _battalionRows)
        {
            var report = phase.Battalions.Single(r => ReferenceEquals(r.Battalion, row.Battalion));
            var status = _orchestrator.GetBattalionWithdrawalStatus(row.Battalion);

            void Change(string action)
            {
                if (row.Action == action) return;
                row.Action = action;
                Record($"{row.Label} · {action}");
            }

            string state = status switch
            {
                TacticalBattalionWithdrawalStatus.Withdrawing => "En repli",
                TacticalBattalionWithdrawalStatus.Completed => "À l’arrière",
                TacticalBattalionWithdrawalStatus.Interrupted => "Repli interrompu",
                _ => report.State switch
                {
                    TacticalBattalionFrontState.Holding => "Tient",
                    TacticalBattalionFrontState.Threatened => "Menacé",
                    TacticalBattalionFrontState.RuptureConfirmed => "Rupture confirmée",
                    _ => "Sans mission"
                }
            };

            if (state != row.State)
            {
                row.State = state;
                if (status is not (TacticalBattalionWithdrawalStatus.Withdrawing
                    or TacticalBattalionWithdrawalStatus.Completed
                    or TacticalBattalionWithdrawalStatus.Interrupted))
                {
                    Record($"{row.Label} · {state}");
                }
            }

            if (report.NewRequest?.Type == TacticalBattalionReactionType.Reinforce)
                Change("Réserve demandée");

            if (withdrawalPhase is not null && withdrawalPhase.Hour == Hour)
            {
                foreach (var transition in withdrawalPhase.Transitions)
                {
                    if (!ReferenceEquals(transition.Battalion, row.Battalion))
                        continue;

                    string? action = transition.Kind switch
                    {
                        TacticalBattalionWithdrawalTransitionKind.ReinforcementApproved => "Réserve engagée",
                        TacticalBattalionWithdrawalTransitionKind.ReinforcementUnavailable => "Réserve indisponible",
                        TacticalBattalionWithdrawalTransitionKind.ReinforcementArrived => "Réserve arrivée",
                        TacticalBattalionWithdrawalTransitionKind.ReinforcementInterrupted => "Renfort interrompu",
                        TacticalBattalionWithdrawalTransitionKind.SectorRecovered => "Secteur rétabli",
                        TacticalBattalionWithdrawalTransitionKind.WithdrawalStarted => "Décrochage en cours",
                        TacticalBattalionWithdrawalTransitionKind.WithdrawalBlocked => "Décrochage bloqué",
                        TacticalBattalionWithdrawalTransitionKind.WithdrawalCompleted => "Décrochage terminé",
                        TacticalBattalionWithdrawalTransitionKind.WithdrawalInterrupted => "Décrochage bloqué",
                        _ => null
                    };
                    if (action is not null)
                        Change(action);
                }
            }
        }
    }

    private void PublishBattalions(IReadOnlyList<TacticalBattalionAssessment> assessments)
    {
        var movements = _orchestrator.ReactionExecution!.PendingMovements;
        Battalions = Array.AsReadOnly(_battalionRows.Select(row =>
        {
            var assessment = assessments.Single(a => ReferenceEquals(a.Battalion, row.Battalion));
            var status = _orchestrator.GetBattalionWithdrawalStatus(row.Battalion);
            bool withdrawn = status is TacticalBattalionWithdrawalStatus.Withdrawing
                or TacticalBattalionWithdrawalStatus.Completed
                or TacticalBattalionWithdrawalStatus.Interrupted;
            var companies = _built.Battle.GetBattalionDeployments(row.Battalion).Select(d =>
                new EncounterCompany(d.Company.Name, d.Role, d.Company.Cohesion, d.Sector.Name,
                    _built.Map.GetPosition(d)!.Point, IsActive ? movements.SingleOrDefault(
                        move => ReferenceEquals(move.Company, d))?.Destination.Name : null)).ToArray();
            return new EncounterBattalion(row.Azure, row.Battalion.Name,
                withdrawn ? null : assessment.PrioritySector?.Name, assessment.Cohesion,
                withdrawn ? null : assessment.PrioritySectorReadiness, row.State, row.Action,
                Array.AsReadOnly(companies));
        }).ToArray());
    }
```

## 6. tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs

### Bloc 9 · Vérifier les grands secteurs dans `EncounterMissionsUseEightActualFronts`

[EngagementBattleAttachmentTests.cs:518–540](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs#L518) · **Remplacer les lignes 518 à 540.**

```csharp
    [Fact]
    public void EncounterMissionsUseEightActualFronts()
    {
        using var demo = TacticalPlaytestFactory.CreateProvincePlaytest(true);
        var built = BuiltFor(demo);
        var battle = built.Battle;
        Assert.Empty(demo.Events);
        Assert.Equal(8, demo.Battalions.Count);
        Assert.Equal(4, demo.Battalions.Count(b => b.Azure));
        Assert.All(demo.Battalions, b => Assert.NotNull(b.Priority));
        demo.Advance();
        var orchestrator = ReadField<TacticalHourlyCombatOrchestrator>(demo, "_orchestrator");
        var reports = battle.BattalionReactions.LastPhase!.Battalions;
        Assert.Equal(8, reports.Count);
        foreach (var r in reports)
        {
            var fronts = battle.GetBattalionDeployments(r.Battalion)
                .Where(d => d.Role == CompanyDeploymentRole.FrontLine).ToArray();
            var expectedGrands = fronts
                .Select(d => built.Layout.Partition.GetSectorOfCell(built.Layout.GetCellIndex(d.Sector)).Id)
                .Distinct().Order().ToArray();
            var assessment = Assert.Single(orchestrator.LastBattalionAssessments,
                a => ReferenceEquals(a.Battalion, r.Battalion));
            Assert.Same(fronts[0].Sector, r.Sector);
            Assert.Equal(expectedGrands, assessment.PriorityGrandSectorIds);
            bool azure = ReferenceEquals(r.Battalion.ParentDivision, AzureOne(demo).ParentDivision);
            var view = Assert.Single(demo.Battalions, b => b.Azure == azure && b.Name == r.Battalion.Name);
            Assert.Equal(fronts[0].Sector.Name, view.Priority);
            Assert.Equal(r.SectorReadiness, view.Readiness);
        }
    }
```

### Bloc 10 · Mettre à zéro le front complet du grand secteur dans les deux témoins de rencontre

[EngagementBattleAttachmentTests.cs:662–700](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs#L662) · **Remplacer les lignes 662 à 700** (`EncounterWithoutReserveWithdrawsOnConfirmedRupture` et `EncounterDoesNotDoubleBookTheAdvancingReserve`, sans réécrire la mission grand secteur par `SetCriticalSector`).

```csharp
    [Fact]
    public void EncounterWithoutReserveWithdrawsOnConfirmedRupture()
    {
        using var demo = TacticalPlaytestFactory.CreateProvincePlaytest(true);
        var built = BuiltFor(demo);
        var battalion = AzureOne(demo).ParentDivision!.Battalions[1];
        var units = built.Battle.GetBattalionDeployments(battalion);
        var reserve = units.Single(d => d.Role == CompanyDeploymentRole.Reserve);
        var fronts = units.Where(d => d.Role == CompanyDeploymentRole.FrontLine).ToArray();
        Relocate(built, reserve, fronts[0].Sector);
        reserve.ApplyMovementArrival(fronts[0].Sector, CompanyDeploymentRole.FrontLine);
        foreach (var unit in units) unit.Company.Cohesion = 0;
        demo.Advance();
        Assert.DoesNotContain(units, d => d.IsInTransit);
        demo.Advance();
        Assert.Contains(built.Battle.BattalionReactions.LastPhase!.Requests,
            r => ReferenceEquals(r.Battalion, battalion)
                && r.Type == TacticalBattalionReactionType.RequestWithdrawal);
        Assert.All(units, d => Assert.True(d.IsInTransit));
    }

    [Fact]
    public void EncounterDoesNotDoubleBookTheAdvancingReserve()
    {
        using var demo = TacticalPlaytestFactory.CreateProvincePlaytest(true);
        Until(demo, () => demo.Tracking.Stage == AdvanceStage.Moving);
        var hour = ReadField<TacticalHourlyCombatOrchestrator>(demo, "_orchestrator");
        var execution = hour.ReactionExecution!;
        var order = Assert.Single(execution.PendingMovements);
        var battalion = AzureOne(demo);
        foreach (var unit in hour.Battle.GetBattalionDeployments(battalion)
            .Where(d => d.Role == CompanyDeploymentRole.FrontLine))
        {
            unit.Company.Cohesion = 0;
        }
        demo.Advance();
        demo.Advance();
        Assert.Same(order, Assert.Single(execution.PendingMovements));
        Assert.Equal("Réserve indisponible", RowForAzure(demo).Action);
        Assert.Equal(AdvanceStage.Moving, demo.Tracking.Stage);
    }
```

### Bloc 11 · Mettre à jour les deux témoins de rencontre pour l’affrontement 2 vs 2

[EngagementBattleAttachmentTests.cs:865–902](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs#L865) · **Remplacer les lignes 865 à 902.**

```csharp
        var changes = original.Zip(before).Where(pair => pair.First != pair.Second).ToArray();
        Assert.Equal(2, changes.Length);
        Assert.All(changes, pair =>
        {
            Assert.False(pair.First.SameDivision);
            Assert.False(pair.Second.SameDivision);
        });
        Assert.Equal(control.Tracking.Destination, demo.Tracking.Destination);

        control.Advance();
        demo.Advance();
        Assert.Null(control.LastEncounter);
        Assert.DoesNotContain(control.CaptureOverview().Markers, m => m.Involved);
        // Les deux compagnies de front de chaque 1er bataillon agissent dès H1 et l'effectif concorde avec les pertes.
        var encounter = Assert.IsType<TacticalEncounterReport>(demo.LastEncounter);
        Assert.Equal(1L, encounter.Hour);
        Assert.Equal(2, encounter.Azure.ActiveCompanies);
        Assert.Equal(2, encounter.Azure.Salvos);
        Assert.Equal(1600 - encounter.Azure.Killed - encounter.Azure.Wounded, encounter.Azure.Available);
        Assert.Equal(2, encounter.Amber.ActiveCompanies);
        Assert.Equal(2, encounter.Amber.Salvos);
        Assert.Equal(1600 - encounter.Amber.Killed - encounter.Amber.Wounded, encounter.Amber.Available);
        var actors = demo.CaptureOverview().Markers.Where(m => m.Involved).ToArray();
        Assert.Equal(2, actors.Count(m => m.SameDivision));
        Assert.Equal(
            changes.Select(c => c.Second.Position).OrderBy(p => p.XMeters).ThenBy(p => p.YMeters).ToArray(),
            actors.Where(m => !m.SameDivision).Select(m => m.Position).OrderBy(p => p.XMeters).ThenBy(p => p.YMeters).ToArray());
        Assert.DoesNotContain(actors, m => m.IsTracked);
        Assert.DoesNotContain(before, m => m.Involved);
    }

    [Fact]
    public void AdvancePlaytestEncounterReplaysEachHourAlongsideTheAdvance()
    {
        using var first = TacticalPlaytestFactory.CreateProvincePlaytest(encounter: true);
        using var replay = TacticalPlaytestFactory.CreateProvincePlaytest(encounter: true);
        for (int hour = 1; hour <= 11; hour++)
        {
            first.Advance();
            replay.Advance();
            var report = Assert.IsType<TacticalEncounterReport>(first.LastEncounter);
            Assert.Equal(hour, report.Hour);
            Assert.Equal(2, report.Azure.Salvos);
            Assert.Equal(2, report.Amber.Salvos);
            Assert.Equal(report, replay.LastEncounter);
            Assert.Equal(first.CaptureOverview().Markers.ToArray(), replay.CaptureOverview().Markers.ToArray());
        }
        Assert.Equal(4L, first.Tracking.FirstMoveHour);
        Assert.Equal(11L, first.Tracking.ArrivalHour);
    }
```

### Bloc 12 · Ajouter les 3 tests génériques du moteur (hors `TacticalAdvancePlaytest`)

[EngagementBattleAttachmentTests.cs:2099](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs#L2099) · **Avant la ligne 2100** (après la fermeture de `GrandSectorMissionRejectsInvalidInputsWithoutMutation`, avant `private static Division StartReinforcement`).

```csharp
    [Fact]
    public void PreparedBattleAutomaticallyAssignsGrandSectorMissionsAndWithdrawsAfterFailedReinforcement()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(menPerCompany: 100, engine: engine);
        var built = scenario.System.AttachPreparedTacticalBattle(
            Prepare(scenario), new TacticalReactionMovementProfile(metersPerHour: 500));
        var battle = built.Battle;
        var orchestrator = RegisteredHour(scenario.System, scenario.Battle).Orchestrator;
        var profile = orchestrator.BattalionAssessmentProfile!;

        // Missions de grand secteur déjà assignées automatiquement dès l'attachement (hors scénario).
        var first = scenario.First.Battalions[0];
        var second = scenario.Second.Battalions[0];
        Assert.NotEmpty(battle.BattalionAssessments.Evaluate(first, profile).PriorityGrandSectorIds);
        Assert.NotEmpty(battle.BattalionAssessments.Evaluate(second, profile).PriorityGrandSectorIds);

        var units = battle.GetBattalionDeployments(first);
        var reserve = Assert.Single(units, d => d.Role == CompanyDeploymentRole.Reserve);
        var nonReserve = units.Where(d => !ReferenceEquals(d, reserve)).ToArray();

        // Maintenir le front et la réserve à 0 pour forcer un renfort insuffisant.
        void Exhaust() { foreach (var u in units) u.Company.Cohesion = 0; }
        Exhaust();

        engine.Tick(); // 1re heure critique
        Assert.Equal(TacticalBattalionWithdrawalStatus.Idle, orchestrator.GetBattalionWithdrawalStatus(first));
        Assert.Empty(orchestrator.LastBattalionWithdrawalPhase!.Transitions);

        Exhaust();
        engine.Tick(); // 2e heure critique -> rupture + renfort approuvé
        Assert.Equal(TacticalBattalionWithdrawalStatus.WaitingReinforcement,
            orchestrator.GetBattalionWithdrawalStatus(first));
        Assert.Contains(orchestrator.LastBattalionWithdrawalPhase!.Transitions,
            t => ReferenceEquals(t.Battalion, first)
                && t.Kind == TacticalBattalionWithdrawalTransitionKind.ReinforcementApproved);
        Assert.True(reserve.IsInTransit);
        Assert.All(nonReserve, d => Assert.False(d.IsInTransit));

        // Pendant le trajet du renfort (distance > 500 m), aucun décrochage ne démarre.
        Exhaust();
        engine.Tick();
        Assert.True(reserve.IsInTransit);
        Assert.Equal(TacticalBattalionWithdrawalStatus.WaitingReinforcement,
            orchestrator.GetBattalionWithdrawalStatus(first));
        Assert.All(nonReserve, d => Assert.False(d.IsInTransit));

        // Avancer jusqu'à l'arrivée effective du renfort.
        for (int i = 0; i < 20 && reserve.IsInTransit; i++)
        {
            Exhaust();
            engine.Tick();
        }
        Assert.False(reserve.IsInTransit);
        Assert.Equal(CompanyDeploymentRole.FrontLine, reserve.Role);
        Assert.Equal(TacticalBattalionWithdrawalStatus.ObservingAfterReinforcement,
            orchestrator.GetBattalionWithdrawalStatus(first));
        Assert.Contains(orchestrator.LastBattalionWithdrawalPhase!.Transitions,
            t => ReferenceEquals(t.Battalion, first)
                && t.Kind == TacticalBattalionWithdrawalTransitionKind.ReinforcementArrived);
        Assert.All(units, d => Assert.False(d.IsInTransit));

        // 1re nouvelle heure critique après arrivée : pas encore de décrochage.
        Exhaust();
        engine.Tick();
        Assert.Equal(TacticalBattalionWithdrawalStatus.ObservingAfterReinforcement,
            orchestrator.GetBattalionWithdrawalStatus(first));
        Assert.All(units, d => Assert.False(d.IsInTransit));

        // 2e nouvelle heure critique : décrochage collectif automatique.
        Exhaust();
        engine.Tick();
        Assert.Equal(TacticalBattalionWithdrawalStatus.Withdrawing,
            orchestrator.GetBattalionWithdrawalStatus(first));
        Assert.Contains(orchestrator.LastBattalionWithdrawalPhase!.Transitions,
            t => ReferenceEquals(t.Battalion, first)
                && t.Kind == TacticalBattalionWithdrawalTransitionKind.WithdrawalStarted);
        Assert.All(units, d => Assert.True(d.IsInTransit));
        Assert.Null(battle.BattalionAssessments.Evaluate(first, profile).PrioritySector);

        // Arrivée collective en zone arrière.
        for (int i = 0; i < 30 && units.Any(d => d.IsInTransit); i++)
            engine.Tick();

        Assert.Equal(TacticalBattalionWithdrawalStatus.Completed,
            orchestrator.GetBattalionWithdrawalStatus(first));
        Assert.Contains(orchestrator.LastBattalionWithdrawalPhase!.Transitions,
            t => ReferenceEquals(t.Battalion, first)
                && t.Kind == TacticalBattalionWithdrawalTransitionKind.WithdrawalCompleted);
        var rearIds = built.InitialZones!.EnteringRearSectorIds.ToHashSet();
        Assert.Equal(units.Count, units.Select(d => d.Sector).Distinct().Count());
        foreach (var unit in units)
        {
            Assert.Equal(CompanyDeploymentRole.Reserve, unit.Role);
            Assert.Contains(built.Layout.Partition.GetSectorOfCell(built.Layout.GetCellIndex(unit.Sector)).Id, rearIds);
        }
    }

    [Fact]
    public void PreparedBattleWithdrawalResetsAfterRecoveryAndTriggersImmediatelyWithoutReserve()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(menPerCompany: 100, engine: engine);
        var built = scenario.System.AttachPreparedTacticalBattle(
            Prepare(scenario), new TacticalReactionMovementProfile(metersPerHour: 1_000_000));
        var battle = built.Battle;
        var orchestrator = RegisteredHour(scenario.System, scenario.Battle).Orchestrator;

        // First : renfort en 1 h, puis 1 h critique, puis remontée >= 30, puis 1 h critique (insuffisant), puis 2e h -> repli.
        var first = scenario.First.Battalions[0];
        var firstUnits = battle.GetBattalionDeployments(first);
        void SetFirst(double c) { foreach (var u in firstUnits) u.Company.Cohesion = c; }
        SetFirst(0);

        // Second : sans réserve disponible, mais avec une compagnie déjà en transit -> bloque jusqu'à fin du transit.
        var second = scenario.Second.Battalions[0];
        var secondUnits = battle.GetBattalionDeployments(second);
        var secondReserve = Assert.Single(secondUnits, d => d.Role == CompanyDeploymentRole.Reserve);
        var secondFront = secondUnits.First(d => d.Role == CompanyDeploymentRole.FrontLine);
        Relocate(built, secondReserve, secondFront.Sector);
        secondReserve.ApplyMovementArrival(secondFront.Sector, CompanyDeploymentRole.FrontLine);
        void SetSecond(double c) { foreach (var u in secondUnits) u.Company.Cohesion = c; }
        SetSecond(0);

        engine.Tick(); // H2 : 1re heure critique pour First et Second
        SetFirst(0);
        SetSecond(0);
        // Mettre une compagnie de Second en transit manuel pour tester le refus pendant transit.
        var neighbor = battle.Battlefield.GetNeighbors(secondFront.Sector)
            .First(s => !ReferenceEquals(s, secondFront.Sector));
        Assert.True(orchestrator.TryOrderAdvance(second, secondFront, neighbor, engine.Clock.CurrentHour));

        engine.Tick(); // H3 : First engage sa réserve ; Second est en transit donc ne décroche pas encore (fin du transit au début de H3)
        // Vérifier le cas immédiat sans réserve sur une autre bataille propre.
        SetFirst(0);
        engine.Tick(); // H4 : arrivée réserve de First (ObservingAfterReinforcement)
        Assert.Equal(TacticalBattalionWithdrawalStatus.ObservingAfterReinforcement,
            orchestrator.GetBattalionWithdrawalStatus(first));

        SetFirst(0);
        engine.Tick(); // H5 : 1re heure critique post-renfort
        Assert.Equal(TacticalBattalionWithdrawalStatus.ObservingAfterReinforcement,
            orchestrator.GetBattalionWithdrawalStatus(first));

        SetFirst(40); // Remontée >= 30 (reste RuptureConfirmed par hystérésis) -> remet le compteur à 0
        engine.Tick(); // H6
        Assert.Equal(TacticalBattalionWithdrawalStatus.ObservingAfterReinforcement,
            orchestrator.GetBattalionWithdrawalStatus(first));

        SetFirst(0);
        engine.Tick(); // H7 : 1re nouvelle heure critique seulement -> pas encore de décrochage
        Assert.Equal(TacticalBattalionWithdrawalStatus.ObservingAfterReinforcement,
            orchestrator.GetBattalionWithdrawalStatus(first));

        SetFirst(0);
        engine.Tick(); // H8 : 2e nouvelle heure critique -> décrochage démarre
        Assert.Equal(TacticalBattalionWithdrawalStatus.Withdrawing,
            orchestrator.GetBattalionWithdrawalStatus(first));

        // Cas sans réserve + transit : tester séparation nette sur une seconde instance.
        var engine2 = new SimulationEngine();
        var scenario2 = new EngagementBattleTestScenario(menPerCompany: 100, engine: engine2);
        var built2 = scenario2.System.AttachPreparedTacticalBattle(
            Prepare(scenario2), new TacticalReactionMovementProfile(metersPerHour: 100));
        var orch2 = RegisteredHour(scenario2.System, scenario2.Battle).Orchestrator;
        var b1 = scenario2.First.Battalions[0];
        var u1 = built2.Battle.GetBattalionDeployments(b1);
        var r1 = Assert.Single(u1, d => d.Role == CompanyDeploymentRole.Reserve);
        var f1 = u1.First(d => d.Role == CompanyDeploymentRole.FrontLine);
        Relocate(built2, r1, f1.Sector);
        r1.ApplyMovementArrival(f1.Sector, CompanyDeploymentRole.FrontLine);

        var b2 = scenario2.Second.Battalions[0];
        var u2 = built2.Battle.GetBattalionDeployments(b2);
        var r2 = Assert.Single(u2, d => d.Role == CompanyDeploymentRole.Reserve);
        var f2 = u2.First(d => d.Role == CompanyDeploymentRole.FrontLine);
        Relocate(built2, r2, f2.Sector);
        r2.ApplyMovementArrival(f2.Sector, CompanyDeploymentRole.FrontLine);

        foreach (var u in u1) u.Company.Cohesion = 0;
        foreach (var u in u2) u.Company.Cohesion = 0;
        engine2.Tick(); // 1re heure critique

        // b2 a une compagnie en transit lent (200 m à 100 m/h = 2 h), donc encore en transit à la 2e heure critique.
        var dest2 = built2.Battle.Battlefield.GetNeighbors(f2.Sector)
            .First(s => !ReferenceEquals(s, f2.Sector));
        Assert.True(orch2.TryOrderAdvance(b2, f2, dest2, engine2.Clock.CurrentHour));

        foreach (var u in u1) u.Company.Cohesion = 0;
        foreach (var u in u2) u.Company.Cohesion = 0;
        engine2.Tick(); // 2e heure critique : b1 décroche immédiatement, b2 attend la fin du transit sans passer Blocked !
        Assert.Equal(TacticalBattalionWithdrawalStatus.Withdrawing, orch2.GetBattalionWithdrawalStatus(b1));
        Assert.Equal(TacticalBattalionWithdrawalStatus.Idle, orch2.GetBattalionWithdrawalStatus(b2));
        Assert.True(f2.IsInTransit);

        // Dès que le transit de f2 se termine, b2 (toujours critique) décroche enfin.
        foreach (var u in u2) u.Company.Cohesion = 0;
        engine2.Tick();
        Assert.Equal(TacticalBattalionWithdrawalStatus.Withdrawing, orch2.GetBattalionWithdrawalStatus(b2));
    }

    [Fact]
    public void PreparedBattleWithdrawalSelectsFreeRearCellsDynamicallyAndReportsBlocked()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(menPerCompany: 100, engine: engine);
        var built = scenario.System.AttachPreparedTacticalBattle(
            Prepare(scenario), new TacticalReactionMovementProfile(metersPerHour: 1_000_000));
        var battle = built.Battle;
        var orchestrator = RegisteredHour(scenario.System, scenario.Battle).Orchestrator;

        var first = scenario.First.Battalions[0];
        var units = battle.GetBattalionDeployments(first);
        var reserve = Assert.Single(units, d => d.Role == CompanyDeploymentRole.Reserve);
        var front = units.First(d => d.Role == CompanyDeploymentRole.FrontLine);
        Relocate(built, reserve, front.Sector);
        reserve.ApplyMovementArrival(front.Sector, CompanyDeploymentRole.FrontLine);

        // Un renfort ami vient occuper dynamiquement la case arrière la plus proche de l'origine de repli.
        var reinforcement = StartReinforcement(engine, scenario.Border, scenario.Province, scenario.Red);
        engine.Tick(); // Admission du renfort + H2
        var blocker = Assert.Single(battle.GetBattalionDeployments(reinforcement.Battalions[0]));
        var rearIds = built.InitialZones!.EnteringRearSectorIds.ToHashSet();
        var originPoint = built.Layout.GetCellCenter(units[0].Sector);
        int nearestRearCell = built.Layout.CellIndices
            .Where(cell => rearIds.Contains(built.Layout.Partition.GetSectorOfCell(cell).Id))
            .OrderBy(cell => built.Layout.GetCellCenter(built.Layout.GetSector(cell)).HorizontalDistanceTo(originPoint))
            .ThenBy(cell => cell).First();
        var occupiedRearSector = built.Layout.GetSector(nearestRearCell);
        Relocate(built, blocker, occupiedRearSector);

        // Vider Second pour forcer un refus dans TryWithdrawBattalion -> Blocked.
        var second = scenario.Second.Battalions[0];
        var secondUnits = battle.GetBattalionDeployments(second);
        var secondReserve = Assert.Single(secondUnits, d => d.Role == CompanyDeploymentRole.Reserve);
        var secondFront = secondUnits.First(d => d.Role == CompanyDeploymentRole.FrontLine);
        Relocate(built, secondReserve, secondFront.Sector);
        secondReserve.ApplyMovementArrival(secondFront.Sector, CompanyDeploymentRole.FrontLine);
        foreach (var u in secondUnits)
        {
            double depth = battle.PersonnelExposure.Get(u).ExposedDepthMeters;
            EngagementBattleTestScenario.Empty(u.Company);
            battle.PersonnelExposure.Set(u, new TacticalPersonnelExposure(0, 0, 0, depth));
        }

        foreach (var u in units) u.Company.Cohesion = 0;
        engine.Tick(); // H3 : 1re heure critique pour First et Second
        foreach (var u in units) u.Company.Cohesion = 0;
        engine.Tick(); // H4 : 2e heure critique -> First décroche en évitant blocker ; Second est Blocked.

        Assert.Equal(TacticalBattalionWithdrawalStatus.Withdrawing,
            orchestrator.GetBattalionWithdrawalStatus(first));
        var pending = orchestrator.ReactionExecution!.PendingMovements
            .Where(m => ReferenceEquals(m.Company.Company.ParentBattalion, first)).ToArray();
        Assert.Equal(units.Count, pending.Length);
        Assert.DoesNotContain(pending, m => ReferenceEquals(m.Destination, occupiedRearSector));
        Assert.All(pending, m => Assert.Contains(
            built.Layout.Partition.GetSectorOfCell(built.Layout.GetCellIndex(m.Destination)).Id, rearIds));

        Assert.Equal(TacticalBattalionWithdrawalStatus.Blocked,
            orchestrator.GetBattalionWithdrawalStatus(second));
        Assert.Contains(orchestrator.LastBattalionWithdrawalPhase!.Transitions,
            t => ReferenceEquals(t.Battalion, second)
                && t.Kind == TacticalBattalionWithdrawalTransitionKind.WithdrawalBlocked);

        // À l'heure suivante, Blocked ne réémet pas la transition.
        engine.Tick();
        Assert.Equal(TacticalBattalionWithdrawalStatus.Blocked,
            orchestrator.GetBattalionWithdrawalStatus(second));
        Assert.DoesNotContain(orchestrator.LastBattalionWithdrawalPhase!.Transitions,
            t => ReferenceEquals(t.Battalion, second)
                && t.Kind == TacticalBattalionWithdrawalTransitionKind.WithdrawalBlocked);
    }
```

## 7. Vérifier les blocs puis la saisie

### Vérification préalable en copie de travail isolée

**Contrôle du 14 décembre 2026 avant saisie.** Dans une archive Git de `4765bac` complétée par le nouveau fichier et les blocs ci-dessus sous Debian WSL, SDK 10.0.401 de [global.json](../global.json) :

| Vérification des blocs | Résultat dans la copie |
|---|---|
| Compilation Release de la solution | 0 avertissement, 0 erreur |
| 3 nouveaux tests moteur (hors `TacticalAdvancePlaytest`) | 3 réussis, 0 échoué, 0 ignoré |
| Classe `EngagementBattleAttachmentTests` | 74 réussis, 0 échoué, 0 ignoré |
| Suite complète `PrototypeWoF.slnx` | 1 225 réussis, 0 échoué, 0 ignoré |
| Mutations jetables (M1 à M16), une à la fois | 16 compilées, 16 détectées, 0 survivante |
| Build et suite complète après restauration | 0 avertissement, 0 erreur ; 1 225 réussis, 0 ignoré |

**Non vérifié.** Saisie réelle dans le dépôt, décision autonome du QG divisionnaire (retraite de division et clôture par jauge), raccordement automatique à `SimulationEngine.Tick()`, rendu natif Windows.

### Après saisie du créateur

Vérifier `git log -1`, `git status --short`, la création de `TacticalBattalionWithdrawalCommandSystem.cs`, les quatre fichiers C# modifiés et la mise à jour de `Journaux_Dev.md`. Sous Debian WSL avec le SDK 10.0.401 :

```bash
dotnet build PrototypeWoF.slnx -c Release --no-restore --nologo
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter 'FullyQualifiedName~PreparedBattleAutomaticallyAssignsGrandSectorMissionsAndWithdrawsAfterFailedReinforcement|FullyQualifiedName~PreparedBattleWithdrawalResetsAfterRecoveryAndTriggersImmediatelyWithoutReserve|FullyQualifiedName~PreparedBattleWithdrawalSelectsFreeRearCellsDynamicallyAndReportsBlocked'
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter 'FullyQualifiedName~EngagementBattleAttachmentTests'
dotnet test PrototypeWoF.slnx -c Release --no-build
```

Rejouer une par une les 16 mutations jetables dans une copie (recompiler à chaque fois ; un défaut de compilation ne compte pas comme détection ; restaurer entre chaque mutation) :

| N° | Changement jetable | Test qui doit échouer |
|---|---|---|
| M1 | Dans `EngagementSystem.AttachPreparedTacticalBattle`, omettre `AssignInitialBattalionMissions(built)` | `PreparedBattleAutomaticallyAssignsGrandSectorMissionsAndWithdrawsAfterFailedReinforcement` |
| M2 | Dans `EngagementSystem.AttachPreparedTacticalBattle`, omettre `orchestrator.EnableAutomaticBattalionWithdrawals(built)` | `PreparedBattleAutomaticallyAssignsGrandSectorMissionsAndWithdrawsAfterFailedReinforcement` |
| M3 | Dans `TacticalBattalionWithdrawalCommandSystem`, ne pas attendre la fin d’un renfort en transit | `PreparedBattleAutomaticallyAssignsGrandSectorMissionsAndWithdrawsAfterFailedReinforcement` |
| M4 | Dans `TacticalBattalionWithdrawalCommandSystem`, retirer le `continue;` après `ReinforcementArrived` | `PreparedBattleAutomaticallyAssignsGrandSectorMissionsAndWithdrawsAfterFailedReinforcement` |
| M5 | Dans `TacticalBattalionWithdrawalCommandSystem`, passer `PostReinforcementConfirmationHours` à `3` | `PreparedBattleAutomaticallyAssignsGrandSectorMissionsAndWithdrawsAfterFailedReinforcement` |
| M6 | Dans `TacticalBattalionWithdrawalCommandSystem`, désactiver le suivi d’achèvement de `Withdrawing` | `PreparedBattleAutomaticallyAssignsGrandSectorMissionsAndWithdrawsAfterFailedReinforcement` |
| M7 | Dans `TacticalBattalionWithdrawalCommandSystem`, ne pas remettre `CriticalAfterArrival` à `0` quand `!critical` | `PreparedBattleWithdrawalResetsAfterRecoveryAndTriggersImmediatelyWithoutReserve` |
| M8 | Dans `TacticalBattalionWithdrawalCommandSystem`, refuser le déclenchement immédiat sans renfort en observation | `PreparedBattleWithdrawalResetsAfterRecoveryAndTriggersImmediatelyWithoutReserve` |
| M9 | Dans `TacticalBattalionWithdrawalCommandSystem`, retirer `if (HasTransit(battalionUnits)) continue;` | `PreparedBattleWithdrawalResetsAfterRecoveryAndTriggersImmediatelyWithoutReserve` |
| M10 | Dans `TacticalBattalionWithdrawalCommandSystem.TrySelectRearDestinations`, retirer `occupiedSectors.Contains(sector)` | `PreparedBattleWithdrawalSelectsFreeRearCellsDynamicallyAndReportsBlocked` |
| M11 | Dans `TacticalBattalionWithdrawalCommandSystem.TryGetRearSectors`, renvoyer `_facingRearSectors` au camp entrant | `PreparedBattleWithdrawalSelectsFreeRearCellsDynamicallyAndReportsBlocked` |
| M12 | Dans `TacticalBattalionWithdrawalCommandSystem`, retirer `if (state.Status == TacticalBattalionWithdrawalStatus.Blocked) continue;` | `PreparedBattleWithdrawalSelectsFreeRearCellsDynamicallyAndReportsBlocked` |
| M13 | Dans `TacticalHourlyCombatOrchestrator.Run`, désactiver l’appel à `_automaticWithdrawalCommander` | `EncounterWaitsForReinforcementAndTwoFurtherHours` |
| M14 | Dans `TacticalAdvancePlaytest`, omettre `InitializeBattalionRows()` | `EncounterMissionsUseEightActualFronts` |
| M15 | Dans `TacticalAdvancePlaytest.SyncBattalionEvents`, ne pas lire `withdrawalPhase` | `EncounterWaitsForReinforcementAndTwoFurtherHours` |
| M16 | Dans `TacticalAdvancePlaytest.SyncBattalionEvents`, retourner `null` pour `WithdrawalCompleted` | `EncounterHistoryIsDatedAndReadOnlyAcrossReplays` |

## 8. Mise à jour à saisir dans `Journaux_Dev.md`

Conserver la ligne `# COMMIT 4765bacecaf5da9806f5ac2a03c1cb315c3b6c9e #` déjà renseignée localement à [Journaux_Dev.md:9396](../Journaux_Dev.md#L9396). À la fin du fichier (après la ligne 9418 `GrandSectorMissionRejectsInvalidInputsWithoutMutation`), ajouter le bloc suivant en laissant la nouvelle ligne `# COMMIT #` vide :

```markdown

# COMMIT #
**Étape 1b — Missions génériques et décrochage collectif dans le moteur**

Jusqu’ici, l’attribution initiale des missions de bataillon et le déclenchement du décrochage collectif après échec d’un renfort vivaient encore dans le scénario de débogage `TacticalAdvancePlaytest`. Cette itération rapatrie dans le moteur générique les trois seules briques absentes — sans dupliquer les mécanismes existants — et retire le code remplacé du scénario.

**Règle et modifications**

`TacticalBattalionWithdrawalCommandSystem` est introduit dans le moteur tactique (symétrique à `TacticalBattalionReinforcementCommandSystem`). Il suit par bataillon (par référence) les renforts approuvés, observe deux nouvelles heures consécutives sous `RiskThreshold` après l’arrivée effective d’un renfort (remise à zéro sur amélioration, déclenchement immédiat en rupture confirmée sans réserve disponible hors transit), sélectionne dynamiquement des cases arrière libres dans la zone arrière du camp, puis délègue toute validation et exécution atomique à `TacticalReactionExecutionState.TryWithdrawBattalion`. Pour tenir la montée en charge sur des milliers de compagnies, `EvaluateHour` traite chaque bataillon calme en temps constant $O(1)$ (aucun parcours d’unités ni de grille), construit paresseusement les index de déploiements et d’occupation au plus une fois par heure en cas de crise, et parcourt les grands secteurs arrière (~37 cases chacun) par distance croissante plutôt que toute la province.

`TacticalHourlyCombatOrchestrator` expose `EnableAutomaticBattalionWithdrawals(EngagementBattleBuildResult)`, appelle `EvaluateHour` en fin de `Run(long hour)` juste après l’approbation des renforts, et publie `LastBattalionWithdrawalPhase` ainsi que `GetBattalionWithdrawalStatus(Battalion)`. `EngagementSystem.AttachPreparedTacticalBattle` appelle automatiquement `EngagementBattleBuilder.AssignInitialBattalionMissions(built)` et `EnableAutomaticBattalionWithdrawals(built)` lorsque `settings.EnableAutomaticReinforcements` est actif, tout en préservant les appels sans mouvement ou sans renfort automatique.

`TacticalAdvancePlaytest` supprime `PrepareMissions` (missions sur case unique et pré-calcul figé des places arrière) et toute logique décisionnelle dans `UpdateMission`, pour ne conserver qu’un adaptateur de vue (`BattalionViewRow` + `SyncBattalionEvents`) lisant les phases publiées par l’orchestrateur. Pour correspondre à l’évaluation par grand secteur (1a), la rencontre Azur–Ambre place les deux compagnies de front d’Ambre 1 sur des cases voisines non boisées face aux deux compagnies de front d’Azur 1 (avec `FacingDegrees` orienté vers le vis-à-vis) et affaiblit les deux compagnies de front d’Azur 1 dans la variante « Azur éprouvé ». `TacticalBattleWindow` reste inchangé.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
|---|---|
| `PreparedBattleAutomaticallyAssignsGrandSectorMissionsAndWithdrawsAfterFailedReinforcement` | Prouver hors `TacticalAdvancePlaytest` l’attribution automatique des missions de grand secteur, l’attente du renfort en transit, les deux heures post-arrivée, le décrochage collectif et son achèvement en zone arrière. |
| `PreparedBattleWithdrawalResetsAfterRecoveryAndTriggersImmediatelyWithoutReserve` | Vérifier la remise à zéro du compteur sur amélioration, le décrochage immédiat sans réserve et l’attente sans blocage lorsqu’une compagnie est encore en transit. |
| `PreparedBattleWithdrawalSelectsFreeRearCellsDynamicallyAndReportsBlocked` | Vérifier le contournement dynamique d’une case arrière nouvellement occupée, le respect de la zone arrière du camp et la publication unique de l’état `Blocked`. |
```
