# WoF — Étape 1a · Missions de bataillon par grand secteur

[Reprise](ETAT_PROJET.md) · [Décision du 13–14 décembre 2026](CONCEPTION_CHAMP_DE_BATAILLE.md#L304) · [Vocabulaire spatial et hiérarchie](CONCEPTION_WOF.md#L23)

**Départ `c155cff36a2f611e66dd977c6b5b29150cbf64a6`** sur `Combat_Refonte_Universel`. Le guide du lot d’hygiène PRNG précédent reste consultable avec `git show c155cff:docs/ITERATION_EN_COURS.md`.

## 1. Saisie et comportement attendu

Le créateur a validé le 14 décembre 2026 le découpage de l’Étape 1 en **1a** (missions de bataillon par grand secteur dans le moteur) puis **1b** (rapatriement des trois briques encore absentes du moteur hors de `TacticalAdvancePlaytest` : appel générique aux missions, choix des cases arrière libres et déclenchement du décrochage après échec d’un renfort, sans dupliquer ce qui existe déjà dans le moteur).

Saisir les blocs C# des §2 à §5 puis la mise à jour du journal du §7. Le présent guide, la Reprise ([ETAT_PROJET.md](ETAT_PROJET.md)) et la conception du champ de bataille ([CONCEPTION_CHAMP_DE_BATAILLE.md](CONCEPTION_CHAMP_DE_BATAILLE.md)) sont déjà mis à jour. Aucun fichier à créer. Conserver les imports, l’encodage et les fins de ligne de chaque fichier.

Les numéros de ligne désignent **le commit de départ (`c155cff`)**. Après les premières insertions, suivre les repères textuels.

**Règle métier (décision du 13–14 décembre 2026).** Le bataillon agit au niveau de son ou ses **grands secteurs** (~1,4 km, 37 cases), tandis que chaque compagnie gère sa **tranche de 200 m** (`BattleSector`) sur le terrain :

- `TacticalBattalionAssessmentSystem.SetPriorityGrandSectors` assigne un ou plusieurs grands secteurs à un bataillon après validation complète avant toute écriture ; `SetPrioritySector` reste disponible comme cas à une case unique pour les mini-champs unitaires sans `ProvinceBattlefieldLayout`.
- `Evaluate` agrège dans `PrioritySectorReadiness` et dans le poids prioritaire **toutes** les compagnies `FrontLine` non en transit du bataillon déployées dans sa zone de mission (et non une seule case de 200 m). `TacticalBattalionAssessment` expose `PriorityGrandSectorIds` (triés, dédupliqués) et conserve une ancre stable `PrioritySector`.
- `EvaluateSectors` marque `IsPrioritySector = true` sur chaque case évaluée appartenant à la zone de mission, tout en conservant la capacité propre à chaque tranche de 200 m lorsque la mission porte sur plusieurs cases.
- `TacticalBattalionReactionState` identifie une mission de façon stable par son ancre et ses `PriorityGrandSectorIds`, rassemble dans `AffectedFrontline` toutes les compagnies `FrontLine` du bataillon dans sa zone de mission, et cible pour une demande `Reinforce` la case `FrontLine` stationnaire la plus affaiblie du grand secteur (départagée par plus petit `Sector.Id`, repli sur l’ancre si aucune compagnie stationnaire).
- `EngagementBattleBuilder.AssignInitialBattalionMissions` attribue de façon générique (hors scénario de débogage) sa mission de grand(s) secteur(s) à chaque bataillon déployé disposant d’au moins une compagnie `FrontLine`, en laissant les bataillons de réserve à `Unassigned`, et valide toute la bataille avant la première écriture.

## 2. src/WoF.Simulation/Military/Combat/Tactical/TacticalBattalionAssessmentSystem.cs

### Bloc 1 · Exposer `PriorityGrandSectorIds` sur `TacticalBattalionAssessment`

[TacticalBattalionAssessmentSystem.cs:18–27](../src/WoF.Simulation/Military/Combat/Tactical/TacticalBattalionAssessmentSystem.cs#L18) · **Remplacer les lignes 18 à 27.** Conserve la signature positionnelle existante grâce à la propriété `init` initialisée à vide.

```csharp
internal sealed record TacticalBattalionAssessment(
    Battalion Battalion,
    int CompanyCount,
    int AuthorizedPersonnel,
    int AvailablePersonnel,
    double Cohesion,
    double CombatReadiness,
    BattleSector? PrioritySector,
    double? PrioritySectorReadiness,
    TacticalBattalionMissionStatus MissionStatus)
{
    internal IReadOnlyList<int> PriorityGrandSectorIds { get; init; } = Array.Empty<int>();
}
```

### Bloc 2 · Représenter la zone de mission dans `_priorities`

[TacticalBattalionAssessmentSystem.cs:37–38](../src/WoF.Simulation/Military/Combat/Tactical/TacticalBattalionAssessmentSystem.cs#L37) · **Remplacer les lignes 37 à 38.** Unifie le cas historique à une case unique (`_zoneSectors == null`) et une mission par grand(s) secteur(s) (`_zoneSectors` en `HashSet<BattleSector>`).

```csharp
    private sealed class PriorityMission
    {
        internal BattleSector Anchor { get; }
        internal IReadOnlyList<int> GrandSectorIds { get; }
        private readonly HashSet<BattleSector>? _zoneSectors;

        internal PriorityMission(
            BattleSector anchor,
            IReadOnlyList<int> grandSectorIds,
            HashSet<BattleSector>? zoneSectors)
        {
            Anchor = anchor;
            GrandSectorIds = grandSectorIds;
            _zoneSectors = zoneSectors;
        }

        internal bool IsSingleSector => _zoneSectors is null;

        internal bool Contains(BattleSector sector) =>
            _zoneSectors is null
                ? ReferenceEquals(sector, Anchor)
                : _zoneSectors.Contains(sector);
    }

    private readonly Dictionary<Battalion, PriorityMission>
        _priorities = new(ReferenceEqualityComparer.Instance);
```

### Bloc 3 · Enregistrer les missions par case unique ou grands secteurs et tester l’appartenance

[TacticalBattalionAssessmentSystem.cs:70–71](../src/WoF.Simulation/Military/Combat/Tactical/TacticalBattalionAssessmentSystem.cs#L70) · **Remplacer les lignes 70 à 71** (fin de `SetPrioritySector`, juste avant `ClearPrioritySector`).

```csharp
        _priorities[battalion] = new PriorityMission(
            sector, Array.Empty<int>(), zoneSectors: null);
    }

    /// <summary>
    /// Configure les grands secteurs qu'un bataillon doit tenir.
    /// Toutes ses compagnies de première ligne dans ces grands secteurs
    /// contribuent à la capacité de sa mission.
    /// </summary>
    internal void SetPriorityGrandSectors(
        Battalion battalion,
        ProvinceBattlefieldLayout layout,
        IReadOnlyList<int> grandSectorIds,
        BattleSector? anchorSector = null)
    {
        ArgumentNullException.ThrowIfNull(battalion);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(grandSectorIds);

        if (!_battle.Engagement.IsActive)
            throw new InvalidOperationException(
                "Cannot assign a mission to an ended battle.");

        if (!ReferenceEquals(layout.Battlefield, _battle.Battlefield))
            throw new InvalidOperationException(
                "Layout does not belong to this battlefield.");

        var deployments = _battle.GetBattalionDeployments(battalion);
        if (deployments.Count == 0)
            throw new InvalidOperationException(
                "Battalion has no deployment in this battle.");

        if (grandSectorIds.Count == 0)
            throw new ArgumentException(
                "Priority grand sectors cannot be empty.",
                nameof(grandSectorIds));

        var sortedIds = new SortedSet<int>();
        var zoneSectors = new HashSet<BattleSector>(ReferenceEqualityComparer.Instance);

        foreach (int id in grandSectorIds)
        {
            if (!layout.Partition.ContainsSectorId(id))
                throw new InvalidOperationException(
                    "Priority grand sector is outside this battlefield.");

            bool hasBattlefieldCell = false;
            foreach (int cell in layout.Partition.GetSector(id).Cells)
            {
                if (layout.TryGetSector(cell, out var sector))
                {
                    zoneSectors.Add(sector);
                    hasBattlefieldCell = true;
                }
            }

            if (!hasBattlefieldCell)
                throw new InvalidOperationException(
                    "Priority grand sector is outside this battlefield.");

            sortedIds.Add(id);
        }

        BattleSector anchor;
        if (anchorSector is not null)
        {
            if (!_battle.Battlefield.ContainsSector(anchorSector)
                || !zoneSectors.Contains(anchorSector))
            {
                throw new InvalidOperationException(
                    "Anchor sector is outside the priority grand sectors.");
            }

            anchor = anchorSector;
        }
        else
        {
            var frontInZone = deployments.FirstOrDefault(d =>
                d.Role == CompanyDeploymentRole.FrontLine
                && zoneSectors.Contains(d.Sector));

            anchor = frontInZone?.Sector
                ?? layout.CellIndices
                    .Select(layout.GetSector)
                    .First(zoneSectors.Contains);
        }

        _priorities[battalion] = new PriorityMission(
            anchor, Array.AsReadOnly(sortedIds.ToArray()), zoneSectors);
    }

    internal bool IsInPriorityMission(Battalion battalion, BattleSector sector)
    {
        ArgumentNullException.ThrowIfNull(battalion);
        ArgumentNullException.ThrowIfNull(sector);

        return _priorities.TryGetValue(battalion, out var mission)
            && mission.Contains(sector);
    }
```

### Bloc 4 · Lire la mission dans `Evaluate`

[TacticalBattalionAssessmentSystem.cs:117–118](../src/WoF.Simulation/Military/Combat/Tactical/TacticalBattalionAssessmentSystem.cs#L117) · **Remplacer les lignes 117 à 118.**

```csharp
        _priorities.TryGetValue(
            battalion, out var mission);
        BattleSector? priority = mission?.Anchor;
```

### Bloc 5 · Agréger toutes les compagnies `FrontLine` présentes dans la zone de mission

[TacticalBattalionAssessmentSystem.cs:174–180](../src/WoF.Simulation/Military/Combat/Tactical/TacticalBattalionAssessmentSystem.cs#L174) · **Remplacer les lignes 174 à 180.**

```csharp
            bool holdsPriority =
                mission is not null
                && mission.Contains(deployment.Sector)
                && deployment.Role
                    == CompanyDeploymentRole.FrontLine
                && !deployment.IsInTransit;
```

### Bloc 6 · Publier `PriorityGrandSectorIds` dans le résultat de `Evaluate`

[TacticalBattalionAssessmentSystem.cs:241–250](../src/WoF.Simulation/Military/Combat/Tactical/TacticalBattalionAssessmentSystem.cs#L241) · **Remplacer les lignes 241 à 250.**

```csharp
        return new TacticalBattalionAssessment(
            Battalion: battalion,
            CompanyCount: battalion.Companies.Count,
            AuthorizedPersonnel: personnel.Authorized,
            AvailablePersonnel: personnel.Available,
            Cohesion: Math.Clamp(battalionCohesion, 0, 100),
            CombatReadiness: Math.Clamp(combatReadiness, 0, 100),
            PrioritySector: priority,
            PrioritySectorReadiness: priorityReadiness,
            MissionStatus: status)
        {
            PriorityGrandSectorIds = mission?.GrandSectorIds ?? Array.Empty<int>()
        };
```

### Bloc 7 · Préserver la lecture par tranche de 200 m dans `EvaluateSectors`

1. [TacticalBattalionAssessmentSystem.cs:308–310](../src/WoF.Simulation/Military/Combat/Tactical/TacticalBattalionAssessmentSystem.cs#L308) · **Remplacer les lignes 308 à 310 :**

```csharp
        _priorities.TryGetValue(
            battalion,
            out var mission);
        BattleSector? priority = mission?.Anchor;
```

2. [TacticalBattalionAssessmentSystem.cs:404–405](../src/WoF.Simulation/Military/Combat/Tactical/TacticalBattalionAssessmentSystem.cs#L404) · **Remplacer les lignes 404 à 405 :**

```csharp
            if (mission is { IsSingleSector: true }
                && ReferenceEquals(sector, priority))
                readiness = battalionAssessment.PrioritySectorReadiness!.Value;
```

3. [TacticalBattalionAssessmentSystem.cs:433–434](../src/WoF.Simulation/Military/Combat/Tactical/TacticalBattalionAssessmentSystem.cs#L433) · **Remplacer les lignes 433 à 434 :**

```csharp
                    IsPrioritySector: mission?.Contains(sector) ?? false,
```

## 3. src/WoF.Simulation/Military/Combat/Tactical/TacticalBattalionReactionState.cs

### Bloc 8 · Conserver `GrandSectorIds` dans l’état suivi (`Tracking`)

[TacticalBattalionReactionState.cs:14–20](../src/WoF.Simulation/Military/Combat/Tactical/TacticalBattalionReactionState.cs#L14) · **Remplacer les lignes 14 à 20.**

```csharp
    private readonly record struct Tracking(
        BattleSector? Sector,
        IReadOnlyList<int> GrandSectorIds,
        TacticalBattalionFrontState State,
        int CriticalHours,
        int RecoveryHours,
        TacticalBattalionReactionType? LastRequest,
        long Hour);
```

### Bloc 9 · Comparer l’identité complète de mission (`sameMission`)

[TacticalBattalionReactionState.cs:100–113](../src/WoF.Simulation/Military/Combat/Tactical/TacticalBattalionReactionState.cs#L100) · **Remplacer les lignes 100 à 113.**

```csharp
            Battalion battalion = assessment.Battalion;
            BattleSector? sector = assessment.PrioritySector;
            IReadOnlyList<int> grandSectors = assessment.PriorityGrandSectorIds;

            bool sameMission =
                _tracking.TryGetValue(battalion, out var previous)
                && ReferenceEquals(previous.Sector, sector)
                && SameGrandSectors(previous.GrandSectorIds, grandSectors);

            if (!sameMission)
            {
                previous = new Tracking(
                    sector,
                    grandSectors,
                    TacticalBattalionFrontState.Unassigned,
                    0, 0, null, hour - 1);
            }
```

### Bloc 10 · Rassembler toutes les compagnies `FrontLine` de la zone et cibler la tranche la plus affaiblie

1. [TacticalBattalionReactionState.cs:186–191](../src/WoF.Simulation/Military/Combat/Tactical/TacticalBattalionReactionState.cs#L186) · **Remplacer les lignes 186 à 191 :**

```csharp
            var frontline = deployments
                .Where(d =>
                    sector is not null
                    && (grandSectors.Count > 0
                        ? _battle.BattalionAssessments.IsInPriorityMission(battalion, d.Sector)
                        : ReferenceEquals(d.Sector, sector))
                    && d.Role == CompanyDeploymentRole.FrontLine)
                .ToArray();
```

2. [TacticalBattalionReactionState.cs:214–239](../src/WoF.Simulation/Military/Combat/Tactical/TacticalBattalionReactionState.cs#L214) · **Remplacer les lignes 214 à 239 :**

```csharp
            // Une nouvelle demande uniquement si l'etat
            // ou le type de reaction change.
            if (sector is not null
                && desired is TacticalBattalionReactionType type
                && (!sameMission
                    || previous.State != state
                    || previous.LastRequest != type))
            {
                BattleSector requestSector =
                    type == TacticalBattalionReactionType.Reinforce && grandSectors.Count > 0
                        ? SelectWeakestFrontSector(frontline, sector)
                        : sector;

                newRequest = new TacticalBattalionReactionRequest(
                    hour,
                    battalion,
                    requestSector,
                    type,
                    Array.AsReadOnly(frontline),
                    Array.AsReadOnly(reserves));

                requests.Add(newRequest);
            }

            next[battalion] = new Tracking(
                sector,
                grandSectors,
                state,
                criticalHours,
                recoveryHours,
                desired,
                hour);
```

### Bloc 11 · Valider `PriorityGrandSectorIds` et ajouter les aides déterministes

1. [TacticalBattalionReactionState.cs:306–317](../src/WoF.Simulation/Military/Combat/Tactical/TacticalBattalionReactionState.cs#L306) · **Remplacer les lignes 306 à 317 :**

```csharp
        if (assessment.PriorityGrandSectorIds is null)
        {
            throw new InvalidOperationException(
                "Invalid priority grand sectors.");
        }

        if (assessment.PrioritySector is null)
        {
            if (assessment.PrioritySectorReadiness is not null
                || assessment.PriorityGrandSectorIds.Count > 0
                || assessment.MissionStatus !=
                    TacticalBattalionMissionStatus.Unassigned)
            {
                throw new InvalidOperationException(
                    "Unassigned mission has an invalid status.");
            }

            return;
        }
```

2. [TacticalBattalionReactionState.cs:335–341](../src/WoF.Simulation/Military/Combat/Tactical/TacticalBattalionReactionState.cs#L335) · **Remplacer les lignes 335 à 341** (fin de la classe) :

```csharp
        if (assessment.MissionStatus != expected)
        {
            throw new InvalidOperationException(
                "Assessment mission status is inconsistent.");
        }
    }

    private static bool SameGrandSectors(
        IReadOnlyList<int> first,
        IReadOnlyList<int> second)
    {
        if (ReferenceEquals(first, second))
            return true;

        if (first.Count != second.Count)
            return false;

        for (int i = 0; i < first.Count; i++)
        {
            if (first[i] != second[i])
                return false;
        }

        return true;
    }

    private BattleSector SelectWeakestFrontSector(
        CompanyDeployment[] frontline,
        BattleSector fallback)
    {
        var stats = new Dictionary<BattleSector, (int Authorized, double Numerator)>(
            ReferenceEqualityComparer.Instance);

        foreach (var deployment in frontline)
        {
            if (deployment.IsInTransit)
                continue;

            var pool = deployment.Company.Composition!.Manpower;
            double cohesion = _battle.Cohesion.Get(deployment);

            stats.TryGetValue(deployment.Sector, out var current);
            stats[deployment.Sector] = (
                checked(current.Authorized + pool.Authorized),
                current.Numerator + pool.Current * cohesion);
        }

        BattleSector? weakest = null;
        double lowestReadiness = double.PositiveInfinity;

        foreach (var pair in stats)
        {
            double readiness = pair.Value.Authorized > 0
                ? pair.Value.Numerator / pair.Value.Authorized
                : 0.0;

            if (weakest is null
                || readiness < lowestReadiness - 1e-9
                || (Math.Abs(readiness - lowestReadiness) <= 1e-9
                    && pair.Key.Id < weakest.Id))
            {
                weakest = pair.Key;
                lowestReadiness = readiness;
            }
        }

        return weakest ?? fallback;
    }
}
```

## 4. src/WoF.Simulation/Military/Combat/Tactical/EngagementBattleBuilder.cs

### Bloc 12 · Ajouter `AssignInitialBattalionMissions`

[EngagementBattleBuilder.cs:119](../src/WoF.Simulation/Military/Combat/Tactical/EngagementBattleBuilder.cs#L119) · **Après la ligne 119** (après la fermeture de `BuildPrepared`, juste avant `PlacePreparedCompany`).

```csharp
    /// <summary>
    /// Attribue à chaque bataillon de première ligne la mission sur ses grands secteurs réels.
    /// Les bataillons sans compagnie de première ligne restent sans mission (réserve).
    /// Tout est validé avant la première écriture.
    /// </summary>
    internal static void AssignInitialBattalionMissions(EngagementBattleBuildResult built)
    {
        ArgumentNullException.ThrowIfNull(built);

        var battle = built.Battle;
        var layout = built.Layout;

        if (!battle.Engagement.IsActive)
            throw new InvalidOperationException("Cannot assign missions to an ended battle.");

        if (!ReferenceEquals(battle.Battlefield, layout.Battlefield))
            throw new InvalidOperationException("Layout does not belong to this tactical battle.");

        var planned = new List<(Battalion Battalion, int[] GrandSectorIds, BattleSector Anchor)>();
        var seen = new HashSet<Battalion>(ReferenceEqualityComparer.Instance);

        foreach (var deployment in battle.Deployments)
        {
            var battalion = deployment.Company.ParentBattalion
                ?? throw new InvalidOperationException("Deployment has no parent battalion.");

            if (!seen.Add(battalion))
                continue;

            var units = battle.GetBattalionDeployments(battalion);
            BattleSector? anchor = null;
            var grandSectors = new SortedSet<int>();

            foreach (var unit in units)
            {
                if (unit.Role != CompanyDeploymentRole.FrontLine)
                    continue;

                anchor ??= unit.Sector;
                int cell = layout.GetCellIndex(unit.Sector);
                grandSectors.Add(layout.Partition.GetSectorOfCell(cell).Id);
            }

            if (anchor is not null)
                planned.Add((battalion, grandSectors.ToArray(), anchor));
        }

        foreach (var (battalion, grandSectorIds, anchor) in planned)
        {
            battle.BattalionAssessments.SetPriorityGrandSectors(
                battalion, layout, grandSectorIds, anchor);
        }
    }
```

## 5. tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs

### Bloc 13 · Ajouter les 6 tests de mission par grand secteur

[EngagementBattleAttachmentTests.cs:1833](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs#L1833) · **Avant la ligne 1834** (juste après la fermeture de `PerceptionAcceptsDeploymentAddedByAdmission`, avant `private static Division StartReinforcement`).

```csharp
    [Fact]
    public void GrandSectorMissionAggregatesAllFrontLineCompaniesInSector()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(menPerCompany: 100, engine: engine);
        var built = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));
        var battle = built.Battle;
        var profile = RegisteredHour(scenario.System, scenario.Battle).Orchestrator.BattalionAssessmentProfile!;
        var battalion = scenario.First.Battalions[0];
        var front = battle.GetBattalionDeployments(battalion)
            .Where(d => d.Role == CompanyDeploymentRole.FrontLine)
            .OrderBy(d => d.Company.Id).ToArray();
        Assert.Equal(2, front.Length);
        Assert.NotSame(front[0].Sector, front[1].Sector);

        int grandSectorId = built.Layout.Partition.GetSectorOfCell(
            built.Layout.GetCellIndex(front[0].Sector)).Id;
        Assert.Equal(grandSectorId, built.Layout.Partition.GetSectorOfCell(
            built.Layout.GetCellIndex(front[1].Sector)).Id);

        battle.BattalionAssessments.SetPriorityGrandSectors(
            battalion, built.Layout, new[] { grandSectorId }, front[0].Sector);
        front[0].Company.Cohesion = 0;
        front[1].Company.Cohesion = 100;

        var assessment = battle.BattalionAssessments.Evaluate(battalion, profile);
        Assert.Same(front[0].Sector, assessment.PrioritySector);
        Assert.Equal(new[] { grandSectorId }, assessment.PriorityGrandSectorIds);
        Assert.Equal(50d, assessment.PrioritySectorReadiness);
        Assert.Equal(TacticalBattalionMissionStatus.AtRisk, assessment.MissionStatus);

        int otherCell = built.Layout.CellIndices.First(cell =>
            built.Layout.Partition.GetSectorOfCell(cell).Id != grandSectorId);
        Relocate(built, front[1], built.Layout.GetSector(otherCell));

        var afterRelocate = battle.BattalionAssessments.Evaluate(battalion, profile);
        Assert.Equal(0d, afterRelocate.PrioritySectorReadiness);
        Assert.Equal(TacticalBattalionMissionStatus.UnableToHold, afterRelocate.MissionStatus);
    }

    [Fact]
    public void GrandSectorEvaluateSectorsKeepsPerCellReadiness()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(menPerCompany: 100, engine: engine);
        var built = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));
        var battle = built.Battle;
        var profile = RegisteredHour(scenario.System, scenario.Battle).Orchestrator.BattalionAssessmentProfile!;
        var battalion = scenario.First.Battalions[0];
        var front = battle.GetBattalionDeployments(battalion)
            .Where(d => d.Role == CompanyDeploymentRole.FrontLine)
            .OrderBy(d => d.Company.Id).ToArray();
        int grandSectorId = built.Layout.Partition.GetSectorOfCell(
            built.Layout.GetCellIndex(front[0].Sector)).Id;

        battle.BattalionAssessments.SetPriorityGrandSectors(
            battalion, built.Layout, new[] { grandSectorId }, front[0].Sector);
        front[0].Company.Cohesion = 0;
        front[1].Company.Cohesion = 100;

        var sectors = battle.BattalionAssessments.EvaluateSectors(battalion, profile);
        var firstReport = Assert.Single(sectors, s => ReferenceEquals(s.Sector, front[0].Sector));
        var secondReport = Assert.Single(sectors, s => ReferenceEquals(s.Sector, front[1].Sector));
        Assert.True(firstReport.IsPrioritySector);
        Assert.Equal(0d, firstReport.FrontLineReadiness);
        Assert.True(secondReport.IsPrioritySector);
        Assert.Equal(100d, secondReport.FrontLineReadiness);
    }

    [Fact]
    public void GrandSectorReinforcementTargetsWeakestFrontCellAndJoinsReadiness()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(menPerCompany: 100, engine: engine);
        var built = scenario.System.AttachPreparedTacticalBattle(
            Prepare(scenario), new TacticalReactionMovementProfile(metersPerHour: 1_000_000));
        var battle = built.Battle;
        var orchestrator = RegisteredHour(scenario.System, scenario.Battle).Orchestrator;

        // Premier bataillon : l'ancre reste plus forte que la seconde tranche de 200 m.
        var first = scenario.First.Battalions[0];
        var firstUnits = battle.GetBattalionDeployments(first);
        var firstFront = firstUnits.Where(d => d.Role == CompanyDeploymentRole.FrontLine)
            .OrderBy(d => d.Company.Id).ToArray();
        var reserve = Assert.Single(firstUnits, d => d.Role == CompanyDeploymentRole.Reserve);
        int firstGrand = built.Layout.Partition.GetSectorOfCell(
            built.Layout.GetCellIndex(firstFront[0].Sector)).Id;
        battle.BattalionAssessments.SetPriorityGrandSectors(
            first, built.Layout, new[] { firstGrand }, firstFront[0].Sector);
        firstFront[0].Company.Cohesion = 40;
        firstFront[1].Company.Cohesion = 0;

        // Second bataillon : égalité parfaite entre les deux tranches, ancre sur le plus grand Id.
        var second = scenario.Second.Battalions[0];
        var secondFront = battle.GetBattalionDeployments(second)
            .Where(d => d.Role == CompanyDeploymentRole.FrontLine)
            .OrderBy(d => d.Sector.Id).ToArray();
        int secondGrand = built.Layout.Partition.GetSectorOfCell(
            built.Layout.GetCellIndex(secondFront[0].Sector)).Id;
        battle.BattalionAssessments.SetPriorityGrandSectors(
            second, built.Layout, new[] { secondGrand }, secondFront[1].Sector);
        secondFront[0].Company.Cohesion = 0;
        secondFront[1].Company.Cohesion = 0;

        engine.Tick(); // 1re heure critique
        Assert.DoesNotContain(orchestrator.LastBattalionReactionPhase!.Requests,
            r => r.Type == TacticalBattalionReactionType.Reinforce);

        engine.Tick(); // 2e heure critique -> rupture confirmée et demande de renfort
        var firstRequest = Assert.Single(orchestrator.LastBattalionReactionPhase!.Requests,
            r => ReferenceEquals(r.Battalion, first) && r.Type == TacticalBattalionReactionType.Reinforce);
        Assert.Same(firstFront[1].Sector, firstRequest.Sector);
        Assert.Equal(2, firstRequest.AffectedFrontline.Count);
        Assert.Contains(firstRequest.AffectedFrontline, d => ReferenceEquals(d, firstFront[0]));
        Assert.Contains(firstRequest.AffectedFrontline, d => ReferenceEquals(d, firstFront[1]));

        var secondRequest = Assert.Single(orchestrator.LastBattalionReactionPhase.Requests,
            r => ReferenceEquals(r.Battalion, second) && r.Type == TacticalBattalionReactionType.Reinforce);
        Assert.Same(secondFront[0].Sector, secondRequest.Sector);

        var decision = Assert.Single(orchestrator.LastAutomaticReinforcementPhase!.Decisions,
            d => ReferenceEquals(d.Request, firstRequest));
        Assert.Equal(TacticalAutomaticReinforcementStatus.Approved, decision.Status);
        Assert.Same(firstFront[1].Sector, decision.Movement!.Destination);

        engine.Tick(); // Arrivée de la réserve sur la tranche affaiblie
        Assert.Same(firstFront[1].Sector, reserve.Sector);
        Assert.Equal(CompanyDeploymentRole.FrontLine, reserve.Role);
        var afterArrival = Assert.Single(orchestrator.LastBattalionAssessments,
            a => ReferenceEquals(a.Battalion, first));
        Assert.True(afterArrival.PrioritySectorReadiness > 45d);
    }

    [Fact]
    public void GrandSectorReactionTrackingStaysStableWithinMissionAndResetsOnSectorChange()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(menPerCompany: 100, engine: engine);
        var built = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));
        var battle = built.Battle;
        var orchestrator = RegisteredHour(scenario.System, scenario.Battle).Orchestrator;
        var battalion = scenario.First.Battalions[0];
        var front = battle.GetBattalionDeployments(battalion)
            .Where(d => d.Role == CompanyDeploymentRole.FrontLine)
            .OrderBy(d => d.Company.Id).ToArray();
        int grandSectorId = built.Layout.Partition.GetSectorOfCell(
            built.Layout.GetCellIndex(front[0].Sector)).Id;
        int otherGrandSectorId = built.Layout.IncludedGrandSectorIds.First(id => id != grandSectorId);

        battle.BattalionAssessments.SetPriorityGrandSectors(
            battalion, built.Layout, new[] { grandSectorId }, front[0].Sector);
        front[0].Company.Cohesion = 0;
        front[1].Company.Cohesion = 20;

        engine.Tick();
        var h1 = Assert.Single(orchestrator.LastBattalionReactionPhase!.Battalions,
            r => ReferenceEquals(r.Battalion, battalion));
        Assert.Equal(TacticalBattalionFrontState.Threatened, h1.State);
        Assert.Equal(1, h1.ConsecutiveCriticalHours);

        // La tranche la plus faible change au sein du même grand secteur : les compteurs continuent.
        front[0].Company.Cohesion = 20;
        front[1].Company.Cohesion = 0;
        engine.Tick();
        var h2 = Assert.Single(orchestrator.LastBattalionReactionPhase!.Battalions,
            r => ReferenceEquals(r.Battalion, battalion));
        Assert.Equal(TacticalBattalionFrontState.RuptureConfirmed, h2.State);
        Assert.Equal(2, h2.ConsecutiveCriticalHours);

        // Changement des grands secteurs avec la même ancre : nouvelle mission, compteurs remis à zéro.
        battle.BattalionAssessments.SetPriorityGrandSectors(
            battalion, built.Layout, new[] { grandSectorId, otherGrandSectorId }, front[0].Sector);
        engine.Tick();
        var h3 = Assert.Single(orchestrator.LastBattalionReactionPhase!.Battalions,
            r => ReferenceEquals(r.Battalion, battalion));
        Assert.Equal(TacticalBattalionFrontState.Threatened, h3.State);
        Assert.Equal(1, h3.ConsecutiveCriticalHours);
    }

    [Fact]
    public void AssignInitialBattalionMissionsCoversFrontBattalionsAndLeavesReserveUnassigned()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(menPerCompany: 100, engine: engine);
        var built = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));
        var reinforcement = StartReinforcement(
            engine, scenario.Border, scenario.Province, scenario.Red, hours: 1, companies: 2);
        engine.Tick();

        var firstBattalion = scenario.First.Battalions[0];
        var secondBattalion = scenario.Second.Battalions[0];
        var reserveBattalion = reinforcement.Battalions[0];
        Assert.Equal(firstBattalion.Id, secondBattalion.Id);
        Assert.Equal(firstBattalion.Id, reserveBattalion.Id);

        EngagementBattleBuilder.AssignInitialBattalionMissions(built);
        var profile = RegisteredHour(scenario.System, scenario.Battle).Orchestrator.BattalionAssessmentProfile!;

        foreach (var battalion in new[] { firstBattalion, secondBattalion })
        {
            var front = built.Battle.GetBattalionDeployments(battalion)
                .Where(d => d.Role == CompanyDeploymentRole.FrontLine).ToArray();
            var expectedGrands = front
                .Select(d => built.Layout.Partition.GetSectorOfCell(built.Layout.GetCellIndex(d.Sector)).Id)
                .Distinct().Order().ToArray();

            var assessment = built.Battle.BattalionAssessments.Evaluate(battalion, profile);
            Assert.Same(front[0].Sector, assessment.PrioritySector);
            Assert.Equal(expectedGrands, assessment.PriorityGrandSectorIds);
            Assert.All(front, d => Assert.True(
                built.Battle.BattalionAssessments.IsInPriorityMission(battalion, d.Sector)));
        }

        var reserveAssessment = built.Battle.BattalionAssessments.Evaluate(reserveBattalion, profile);
        Assert.Null(reserveAssessment.PrioritySector);
        Assert.Empty(reserveAssessment.PriorityGrandSectorIds);
        Assert.Equal(TacticalBattalionMissionStatus.Unassigned, reserveAssessment.MissionStatus);
    }

    [Fact]
    public void GrandSectorMissionRejectsInvalidInputsWithoutMutation()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(menPerCompany: 100, engine: engine);
        var built = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));
        var otherEngine = new SimulationEngine();
        var otherScenario = new EngagementBattleTestScenario(menPerCompany: 100, engine: otherEngine);
        var otherBuilt = otherScenario.System.AttachPreparedTacticalBattle(Prepare(otherScenario));

        var battle = built.Battle;
        var profile = RegisteredHour(scenario.System, scenario.Battle).Orchestrator.BattalionAssessmentProfile!;
        var battalion = scenario.First.Battalions[0];
        var front = battle.GetBattalionDeployments(battalion)
            .First(d => d.Role == CompanyDeploymentRole.FrontLine);
        int grandSectorId = built.Layout.Partition.GetSectorOfCell(
            built.Layout.GetCellIndex(front.Sector)).Id;
        int otherCell = built.Layout.CellIndices.First(cell =>
            built.Layout.Partition.GetSectorOfCell(cell).Id != grandSectorId);
        var outsideAnchor = built.Layout.GetSector(otherCell);

        Assert.Throws<InvalidOperationException>(() =>
            battle.BattalionAssessments.SetPriorityGrandSectors(
                battalion, otherBuilt.Layout, new[] { grandSectorId }));
        Assert.Throws<InvalidOperationException>(() =>
            battle.BattalionAssessments.SetPriorityGrandSectors(
                battalion, built.Layout, new[] { 999_999 }));
        Assert.Throws<ArgumentException>(() =>
            battle.BattalionAssessments.SetPriorityGrandSectors(
                battalion, built.Layout, Array.Empty<int>()));
        Assert.Throws<InvalidOperationException>(() =>
            battle.BattalionAssessments.SetPriorityGrandSectors(
                battalion, built.Layout, new[] { grandSectorId }, outsideAnchor));
        Assert.Null(battle.BattalionAssessments.Evaluate(battalion, profile).PrioritySector);

        // Atomicité : si le second bataillon a une case hors layout, le premier reste sans mission.
        AddUnmappedSector(built.Layout);
        var unmapped = battle.Battlefield.Sectors[^1];
        var secondFront = battle.GetBattalionDeployments(scenario.Second.Battalions[0])
            .First(d => d.Role == CompanyDeploymentRole.FrontLine);
        secondFront.ApplyMovementArrival(unmapped, CompanyDeploymentRole.FrontLine, isInTransit: false);

        Assert.Throws<InvalidOperationException>(() =>
            EngagementBattleBuilder.AssignInitialBattalionMissions(built));
        Assert.Null(battle.BattalionAssessments.Evaluate(battalion, profile).PrioritySector);
    }
```

## 6. Vérifier les blocs puis la saisie

### Vérification préalable en copie de travail isolée

**Contrôle du 14 décembre 2026 avant saisie.** Dans une archive Git de `c155cff` complétée par les blocs C# ci-dessus sous Debian WSL, SDK 10.0.401 de [global.json](../global.json) :

| Vérification des blocs | Résultat dans la copie |
|---|---|
| Compilation Release de la solution | 0 avertissement, 0 erreur |
| 6 nouveaux tests de mission grand secteur | 6 réussis, 0 échoué, 0 ignoré |
| Classe `EngagementBattleAttachmentTests` | 71 réussis, 0 échoué, 0 ignoré |
| Suite complète `PrototypeWoF.slnx` | 1 222 réussis, 0 échoué, 0 ignoré |
| Mutations jetables (M1 à M15), une à la fois | 15 compilées, 15 détectées, 0 survivante |
| Build et suite complète après restauration | 0 avertissement, 0 erreur ; 1 222 réussis, 0 ignoré |

**Non vérifié.** Saisie réelle dans le dépôt, raccordement automatique dans `AttachPreparedTacticalBattle` et rapatriement du décrochage collectif hors de `TacticalAdvancePlaytest` (Étape 1b), rendu natif Windows.

### Après saisie du créateur

Vérifier `git log -1`, `git status --short`, la saisie des quatre fichiers C# et la mise à jour de `Journaux_Dev.md`. Sous Debian WSL avec le SDK 10.0.401 :

```bash
dotnet build PrototypeWoF.slnx -c Release --no-restore --nologo
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter 'FullyQualifiedName~GrandSectorMissionAggregatesAllFrontLineCompaniesInSector|FullyQualifiedName~GrandSectorEvaluateSectorsKeepsPerCellReadiness|FullyQualifiedName~GrandSectorReinforcementTargetsWeakestFrontCellAndJoinsReadiness|FullyQualifiedName~GrandSectorReactionTrackingStaysStableWithinMissionAndResetsOnSectorChange|FullyQualifiedName~AssignInitialBattalionMissionsCoversFrontBattalionsAndLeavesReserveUnassigned|FullyQualifiedName~GrandSectorMissionRejectsInvalidInputsWithoutMutation'
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter 'FullyQualifiedName~EngagementBattleAttachmentTests'
dotnet test PrototypeWoF.slnx -c Release --no-build
```

Rejouer une par une les 15 mutations jetables dans une copie (recompiler à chaque fois ; un défaut de compilation ne compte pas comme détection ; restaurer entre chaque mutation) :

| N° | Changement jetable | Test qui doit échouer |
|---|---|---|
| M1 | Dans `TacticalBattalionAssessmentSystem.Evaluate`, tester `ReferenceEquals(deployment.Sector, priority)` au lieu de `mission.Contains(deployment.Sector)` | `GrandSectorMissionAggregatesAllFrontLineCompaniesInSector` |
| M2 | Dans `TacticalBattalionAssessmentSystem.Evaluate`, remplacer `mission.Contains(deployment.Sector)` par `true` | `GrandSectorMissionAggregatesAllFrontLineCompaniesInSector` |
| M3 | Dans `TacticalBattalionAssessmentSystem.EvaluateSectors`, remplacer `if (mission is { IsSingleSector: true }` par `if (mission is not null` | `GrandSectorEvaluateSectorsKeepsPerCellReadiness` |
| M4 | Dans `TacticalBattalionAssessmentSystem.EvaluateSectors`, remplacer `mission?.Contains(sector) ?? false` par `ReferenceEquals(sector, priority)` | `GrandSectorEvaluateSectorsKeepsPerCellReadiness` |
| M5 | Dans `TacticalBattalionReactionState.ApplyHour`, remplacer `? SelectWeakestFrontSector(frontline, sector)` par `? sector` | `GrandSectorReinforcementTargetsWeakestFrontCellAndJoinsReadiness` |
| M6 | Dans `TacticalBattalionReactionState.ApplyHour`, remplacer `IsInPriorityMission(battalion, d.Sector)` par `ReferenceEquals(d.Sector, sector)` | `GrandSectorReinforcementTargetsWeakestFrontCellAndJoinsReadiness` |
| M7 | Dans `TacticalBattalionReactionState.SelectWeakestFrontSector`, inverser `pair.Key.Id < weakest.Id` en `pair.Key.Id > weakest.Id` | `GrandSectorReinforcementTargetsWeakestFrontCellAndJoinsReadiness` |
| M8 | Dans `TacticalBattalionReactionState.ApplyHour`, comparer `previous.Sector` à la case la plus faible au lieu de l’ancre stable `sector` | `GrandSectorReactionTrackingStaysStableWithinMissionAndResetsOnSectorChange` |
| M9 | Dans `TacticalBattalionReactionState.ApplyHour`, retirer `&& SameGrandSectors(previous.GrandSectorIds, grandSectors)` de `sameMission` | `GrandSectorReactionTrackingStaysStableWithinMissionAndResetsOnSectorChange` |
| M10 | Dans `EngagementBattleBuilder.AssignInitialBattalionMissions`, appeler `SetPrioritySector(battalion, anchor)` au lieu de `SetPriorityGrandSectors` | `AssignInitialBattalionMissionsCoversFrontBattalionsAndLeavesReserveUnassigned` |
| M11 | Dans `EngagementBattleBuilder.AssignInitialBattalionMissions`, dédupliquer les bataillons par `Id` au lieu de la référence | `AssignInitialBattalionMissionsCoversFrontBattalionsAndLeavesReserveUnassigned` |
| M12 | Dans `EngagementBattleBuilder.AssignInitialBattalionMissions`, retirer le filtre `unit.Role != CompanyDeploymentRole.FrontLine` | `AssignInitialBattalionMissionsCoversFrontBattalionsAndLeavesReserveUnassigned` |
| M13 | Dans `TacticalBattalionAssessmentSystem.SetPriorityGrandSectors`, retirer le contrôle `!ReferenceEquals(layout.Battlefield, _battle.Battlefield)` | `GrandSectorMissionRejectsInvalidInputsWithoutMutation` |
| M14 | Dans `TacticalBattalionAssessmentSystem.SetPriorityGrandSectors`, retirer le contrôle `!zoneSectors.Contains(anchorSector)` | `GrandSectorMissionRejectsInvalidInputsWithoutMutation` |
| M15 | Dans `EngagementBattleBuilder.AssignInitialBattalionMissions`, appeler `SetPriorityGrandSectors` dans la première boucle avant la fin des validations | `GrandSectorMissionRejectsInvalidInputsWithoutMutation` |

## 7. Mise à jour à saisir dans `Journaux_Dev.md`

1. À [Journaux_Dev.md:9376](../Journaux_Dev.md#L9376), remplacer `# COMMIT #` par :

```markdown
# COMMIT c155cff36a2f611e66dd977c6b5b29150cbf64a6 #
```

2. À la fin du fichier (après la ligne 9394 `RunPassesHashedPhaseSeedsToPersonnelAndEffectPhases`), ajouter le bloc suivant en laissant la ligne `# COMMIT #` vide :

```markdown

# COMMIT #
**Étape 1a — Missions de bataillon par grand secteur**

Le moteur n’évaluait jusqu’ici la mission d’un bataillon que sur une seule case hexagonale de 200 m (`BattleSector`), ce qui écartait ses autres compagnies de première ligne placées dans le même grand secteur. Cette itération introduit les missions de bataillon à l’échelle du grand secteur (~1,4 km) tout en gardant la gestion des compagnies à l’échelle de la tranche de 200 m.

**Règle et modifications**

`TacticalBattalionAssessmentSystem` remplace son dictionnaire de cases prioritaires par un enregistrement interne `PriorityMission` réunissant une case d’ancre stable (`Anchor`), la liste triée des identifiants de grands secteurs (`GrandSectorIds`) et un `HashSet<BattleSector>` de toutes les cases du champ appartenant à la mission (`null` pour le cas historique à une case unique via `SetPrioritySector`). `SetPriorityGrandSectors` valide l’état actif de la bataille, l’identité par référence de `layout.Battlefield`, la présence du bataillon, l’appartenance de chaque grand secteur au champ et celle d’une éventuelle ancre avant toute mutation. `Evaluate` inclut dans `holdsPriority` et `PrioritySectorReadiness` toutes les compagnies `FrontLine` non en transit du bataillon présentes dans sa zone de mission, et publie `PriorityGrandSectorIds` sur `TacticalBattalionAssessment`. `EvaluateSectors` marque `IsPrioritySector` sur chaque case de la zone tout en préservant la capacité individuelle de chaque tranche de 200 m sur les missions multi-cases.

`TacticalBattalionReactionState` stocke `GrandSectorIds` dans `Tracking` afin que `sameMission` reste stable tant que le bataillon garde la même mission et se réinitialise lors d’un changement de grand secteur, même à ancre identique. `AffectedFrontline` rassemble toutes les compagnies `FrontLine` du bataillon dans sa zone via `IsInPriorityMission`. Lors d’une demande `Reinforce` sur une mission de grand secteur, `SelectWeakestFrontSector` choisit de manière déterministe la tranche de 200 m stationnaire de plus faible capacité (départagée par plus petit `Sector.Id`, repli sur l’ancre) pour `request.Sector`, déjà consommé comme destination par `TacticalBattalionReinforcementCommandSystem` et `TacticalReactionExecutionState`.

`EngagementBattleBuilder.AssignInitialBattalionMissions` fournit l’attribution générique hors scénario : elle parcourt les bataillons déployés par référence, collecte les grands secteurs réels de leurs compagnies `FrontLine` dans `built.Layout`, laisse les bataillons sans première ligne à `Unassigned`, puis n’applique `SetPriorityGrandSectors` qu’après validation complète de toute la bataille.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
|---|---|
| `GrandSectorMissionAggregatesAllFrontLineCompaniesInSector` | Vérifier l’agrégation de toutes les compagnies de front d’un même grand secteur et l’exclusion d’une compagnie déplacée hors du grand secteur. |
| `GrandSectorEvaluateSectorsKeepsPerCellReadiness` | Vérifier que `EvaluateSectors` marque toutes les cases de la mission tout en conservant la capacité propre à chaque tranche de 200 m. |
| `GrandSectorReinforcementTargetsWeakestFrontCellAndJoinsReadiness` | Vérifier l’envoi du renfort vers la tranche de 200 m la plus affaiblie, le départage déterministe à égalité, le contenu de `AffectedFrontline` et la remontée de capacité à l’arrivée. |
| `GrandSectorReactionTrackingStaysStableWithinMissionAndResetsOnSectorChange` | Vérifier la continuité des compteurs lorsque la tranche faible change dans le même grand secteur et leur réinitialisation lors d’un changement de grand secteur à ancre égale. |
| `AssignInitialBattalionMissionsCoversFrontBattalionsAndLeavesReserveUnassigned` | Vérifier l’attribution générique par référence sur deux divisions de même identifiant de bataillon et le maintien des bataillons de réserve à `Unassigned`. |
| `GrandSectorMissionRejectsInvalidInputsWithoutMutation` | Vérifier le rejet sans mutation partielle d’un layout étranger, d’un grand secteur absent, d’une liste vide, d’une ancre hors zone et d’une case hors layout dans `AssignInitialBattalionMissions`. |
```
