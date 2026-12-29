# Itération en cours — Question n° 1, sous-lot Q1b : dissolution des divisions hiérarchiques à effectif nul (1B)

**Commit de départ :** `f210913078254434a632c4fe728b004836597b71` (*Permettre le déploiement (divisions) sans bord ami et limiter l'ouverture des combats à deux camps*)  
**Date :** 19 décembre 2026  
**Périmètre validé :** Question n° 1 — Sous-lot **Q1b (arbitrage 1B)** (3 fichiers de production + 3 fichiers de tests + `Journaux_Dev.md` + documentation). Ce sous-lot clôt définitivement les 3 questions préalables avant **3e.5a**.

---

## Règles introduites

1. **Dissolution d’une division hiérarchique vide (`Division.cs`).** `Division.HasNoDeployableManpower` teste en court-circuit $O(1)$ dès la première compagnie vivante si une division `Hierarchical` n’a plus aucun homme (`Manpower.Current > 0`). `Division.Dissolve()` (idempotente, refuse par exception si `IsEngaged`) marque `IsDissolved = true`, efface `IsBroken`, `RetreatPhase`, `PlannedRoute`, `Transit`, `CurrentProvince` et `EnteredFrom`. Une division dissoute ne peut ni démarrer un mouvement (`TryStartMovementInternal`), ni rejoindre un engagement (`JoinEngagement`), ni être réajoutée à `SimulationEngine.AddDivision`.
2. **Dissolution en cours de combat et exclusion directe (`EngagementSystem.cs`).** `IsExcludedFromEngagement` (`IsBroken || IsDissolved || HasNoDeployableManpower`) et `IsCombatCapable` unifient les contrôles de détection, de renforts, de capacité et de préparation horaire. Dans `ProcessEngagements` (tactique) et `ProcessEngagementTick` (Legacy), `DissolveOrDeferDepletedParticipants` retire les divisions hiérarchiques tombées à `0` homme : si la bataille continue (`CountCapableCountries > 1`), la division est immédiatement extraite (`LeaveEngagement`, `MarkExtracted`, `Orchestrator.ExtractDivision` en tactique, `ClearReinforcementWait`) et dissoute tout en restant dans `Engagement.Participants` pour le `BattleReport` final ; sinon `ResolveEngagementIfPossible` clôt immédiatement l’engagement puis `FinalizeDissolvedParticipants` dissout les participants épuisés. `OnDivisionDissolved` nettoie une éventuelle `ReinforcementWait`.
3. **Purge du moteur et exposition par tick (`SimulationEngine.cs`).** `SimulationEngine.DissolvedThisTick` expose dans l’ordre déterministe de `_divisions` les divisions dissoutes sur le tick courant. `PurgeDissolvedAndDepletedUnengagedDivisions()` s’exécute avant `PrepareTacticalHours` (pour purger les divisions vidées hors combat avant toute validation de retraite ou mouvement) et juste après `ProcessEngagements` (pour retirer de `_divisions` les divisions dissoutes en combat). `ProcessEndedEngagements` ignore les divisions dissoutes.
4. **Gardes pures conservées.** Les divisions en mode `Legacy` ne sont pas dissoutes ; `EngagementBattleRefusal.NoCompanies` et `EngagementReinforcementRefusal.NoCompanies` restent en place dans le constructeur pur `EngagementBattleBuilder` comme gardes défensives sur appels directs.

---

## 1. `src/WoF.Simulation/Military/Division.cs`

### 1a — Ajouter `IsDissolved` et `HasNoDeployableManpower`

**Emplacement :** juste après `public bool IsBroken { get; private set; }` (ligne 63 avant saisie) :

```csharp
    public bool IsBroken { get; private set; }

    public bool IsDissolved { get; private set; }

    internal bool HasNoDeployableManpower
    {
        get
        {
            if (ResourceMode != DivisionResourceMode.Hierarchical)
                return false;

            for (int b = 0; b < _battalions.Count; b++)
            {
                var companies = _battalions[b].Companies;
                for (int c = 0; c < companies.Count; c++)
                {
                    if (companies[c].Composition is { Manpower.Current: > 0 })
                        return false;
                }
            }

            return true;
        }
    }
```

### 1b — Garde dans `TryStartMovementInternal`

**Emplacement :** début de `TryStartMovementInternal` (ligne 221 avant saisie), avant `if (IsInTransit)` :

```csharp
        if (IsDissolved)
            return false;

        if (IsInTransit)
```

### 1c — Garde dans `JoinEngagement`

**Emplacement :** début de `JoinEngagement` (ligne 365 avant saisie) — **remplacer** `if (IsBroken)` par :

```csharp
        if (IsBroken || IsDissolved)
            return;
```

### 1d — Ajouter `Dissolve()`

**Emplacement :** juste après `LeaveEngagement` (ligne 432 avant saisie) :

```csharp
    internal void Dissolve()
    {
        if (IsDissolved)
            return;

        if (IsEngaged)
        {
            throw new InvalidOperationException(
                "Cannot dissolve a division that is still engaged.");
        }

        IsDissolved = true;
        IsBroken = false;
        RetreatPhase = RetreatPhase.None;
        PlannedRoute = null;
        Transit = null;
        CurrentProvince = null;
        EnteredFrom = null;
    }
```

---

## 2. `src/WoF.Simulation/Military/Combat/EngagementSystem.cs`

### 2a — Exclure les divisions dissoutes ou vides dans les détections et renforts

Effectuer ces remplacements ciblés de `!*.IsBroken` / `*.IsBroken` par `IsExcludedFromEngagement(...)` :

- **Ligne 181** (`DetectProvinceEngagements`, `stationedDivisions`) :
  `&& !division.IsBroken` → `&& !IsExcludedFromEngagement(division)`
- **Ligne 208** (`DetectProvinceEngagements`, `hasHostileStationed`) :
  `&& !candidate.IsBroken` → `&& !IsExcludedFromEngagement(candidate)`
- **Ligne 355** (`AddReinforcementsToProvinceEngagement`) :
  `if (candidate.IsEngaged || candidate.IsBroken || candidate.IsRetreating` → `if (candidate.IsEngaged || IsExcludedFromEngagement(candidate) || candidate.IsRetreating`
- **Ligne 601** (`TryGetValidReinforcementWait`) :
  `&& !division.IsBroken` → `&& !IsExcludedFromEngagement(division)`
- **Ligne 655** (`AddReinforcementsToTransitEngagements`, filtre `candidate`) :
  `|| candidate.IsBroken)` → `|| IsExcludedFromEngagement(candidate))`
- **Ligne 692** (`AddReinforcementsToTransitEngagements`, `facesEnemy` Legacy) :
  `!participant.IsBroken && AreHostile(candidate, participant));` → `!IsExcludedFromEngagement(participant) && AreHostile(candidate, participant));`
- **Ligne 729** (`DetectTransitEngagements`, `candidates`) :
  `&& !division.IsBroken` → `&& !IsExcludedFromEngagement(division)`
- **Ligne 899** (`AdmitTransitDivisionIntoProvinceBattle`) :
  `if (division.IsEngaged || division.IsBroken || division.IsRetreating || division.Transit is null)` → `if (division.IsEngaged || IsExcludedFromEngagement(division) || division.IsRetreating || division.Transit is null)`

### 2b — Ajouter `IsExcludedFromEngagement`, `IsCombatCapable` et les utiliser dans `HasHostileParticipant` / `IsHostileToBothActiveSides`

**Emplacement :** lignes 468–481 avant saisie — **remplacer** le début de `HasHostileParticipant` et `IsHostileToBothActiveSides` par :

```csharp
    private static bool IsExcludedFromEngagement(Division division) =>
        division.IsBroken
        || division.IsDissolved
        || division.HasNoDeployableManpower;

    private static bool IsCombatCapable(Division division) =>
        !IsExcludedFromEngagement(division)
        && division.Country is not null;

    private bool HasHostileParticipant(Engagement engagement, Division candidate) =>
        engagement.Participants.Any(participant =>
            !IsExcludedFromEngagement(participant)
            && ReferenceEquals(participant.CurrentEngagement, engagement)
            && AreHostile(candidate, participant));

    private bool IsHostileToBothActiveSides(Engagement engagement, Division candidate)
    {
        var hostileActive = engagement.Participants
            .Where(participant =>
                !IsExcludedFromEngagement(participant)
                && ReferenceEquals(participant.CurrentEngagement, engagement)
                && AreHostile(candidate, participant))
            .ToArray();
```

### 2c — Ajouter `OnDivisionDissolved`

**Emplacement :** juste après `ClearReinforcementWait` (ligne 630 avant saisie) :

```csharp
    internal void ClearReinforcementWait(Division division) =>
        _reinforcementWaits.Remove(division);

    internal void OnDivisionDissolved(Division division) =>
        ClearReinforcementWait(division);
```

### 2d — Dissolution des participants épuisés dans `ProcessEngagements` et `ProcessEngagementTick`

**Emplacement 1 :** branche tactique de `ProcessEngagements` (lignes 1012–1030 avant saisie) :

```csharp
            ApplyTacticalBattlefieldControl(engagement);

            var depleted = DissolveOrDeferDepletedParticipants(
                engagement,
                participants,
                isTactical: true);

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

            FinalizeDissolvedParticipants(depleted);

            continue;
```

**Emplacement 2 :** garde `if (participants.Count < 2)` de `ProcessEngagementTick` (lignes 1110–1119 avant saisie) :

```csharp
        if (participants.Count < 2)
        {
            var depletedSingle = DissolveOrDeferDepletedParticipants(
                engagement,
                participants,
                isTactical: false);

            ResolveEngagementIfPossible(
                engagement,
                participants,
                currentHour
            );

            FinalizeDissolvedParticipants(depletedSingle);

            return;
        }
```

**Emplacement 3 :** Phase 4 de `ProcessEngagementTick` (lignes 1370–1377 avant saisie) :

```csharp
    // =========================================================
    // PHASE 4
    // Vérification de la fin éventuelle de l'engagement.
    // =========================================================

        var depleted = DissolveOrDeferDepletedParticipants(
            engagement,
            participants,
            isTactical: false);

        ResolveEngagementIfPossible(
            engagement,
            participants,
            currentHour
        );

        FinalizeDissolvedParticipants(depleted);
    }
```

### 2e — Ajouter `DissolveOrDeferDepletedParticipants`, `FinalizeDissolvedParticipants` et unifier `CountCapableCountries` / `ResolveEngagementIfPossible`

**Emplacement :** juste avant `CountCapableCountries` (lignes 1652–1680 avant saisie) :

```csharp
    private List<Division>? DissolveOrDeferDepletedParticipants(
        Engagement engagement,
        List<Division> participants,
        bool isTactical)
    {
        List<Division>? depleted = null;

        for (int i = participants.Count - 1; i >= 0; i--)
        {
            var candidate = participants[i];
            if (!candidate.HasNoDeployableManpower)
                continue;

            depleted ??= new List<Division>();
            depleted.Add(candidate);
            participants.RemoveAt(i);
        }

        if (depleted is null)
            return null;

        bool battleContinues = CountCapableCountries(participants) > 1;
        if (!battleContinues)
            return depleted;

        _hourlyTacticalRegistrations.TryGetValue(engagement, out var registration);
        for (int i = 0; i < depleted.Count; i++)
        {
            var unit = depleted[i];
            unit.LeaveEngagement(engagement);
            engagement.MarkExtracted(unit);
            if (isTactical)
                registration?.Orchestrator.ExtractDivision(unit);
            ClearReinforcementWait(unit);
            unit.Dissolve();
        }

        return depleted;
    }

    private void FinalizeDissolvedParticipants(List<Division>? depleted)
    {
        if (depleted is null)
            return;

        for (int i = 0; i < depleted.Count; i++)
        {
            var unit = depleted[i];
            if (unit.IsDissolved)
                continue;

            ClearReinforcementWait(unit);
            unit.Dissolve();
        }
    }

    private static int CountCapableCountries(IEnumerable<Division> divisions)
    {
        return divisions
            .Where(IsCombatCapable)
            .Select(d => d.Country!.Id)
            .Distinct()
            .Take(2)
            .Count();
    }

    private void ResolveEngagementIfPossible(
    Engagement engagement,
    IReadOnlyCollection<Division> participants,
    long currentHour)
    {
        var combatCapableCountries =
            participants
                .Where(IsCombatCapable)
                .Select(
                    division =>
                        division.Country!
                )
```

### 2f — Unifier `ValidateTacticalHour` et `PrepareTacticalHours` avec `CountCapableCountries`

- **Ligne 2499** (`ValidateTacticalHour`) — **remplacer** le calcul `participants.Where(...).Count();` par :
  ```csharp
        int capableCountries = CountCapableCountries(participants);
  ```
- **Ligne 2618** (`PrepareTacticalHours`) — **remplacer** le calcul `engagement.Participants.Where(...).Count();` par :
  ```csharp
            int capableCountries = CountCapableCountries(
                engagement.Participants.Where(d => ReferenceEquals(d.CurrentEngagement, engagement)));
  ```

---

## 3. `src/WoF.Simulation/Core/SimulationEngine.cs`

### 3a — Exposer `DissolvedThisTick`

**Emplacement :** juste après `private readonly List<Division> _divisions = new();` (ligne 21 avant saisie) :

```csharp
    private readonly List<Division> _divisions = new();

    private readonly List<Division> _dissolvedThisTick = new();

    public IReadOnlyList<Division> DissolvedThisTick => _dissolvedThisTick;
```

### 3b — Garde dans `AddDivision` et purges dans `Tick()`

**Emplacement :** lignes 42–70 avant saisie :

```csharp
    public void AddDivision(Division division)
    {
        if (division.IsDissolved)
            return;

        if (!_divisions.Contains(division))
        {
            _divisions.Add(division);
        }
    }

    public void Tick()
    {
        _dissolvedThisTick.Clear();
        PurgeDissolvedAndDepletedUnengagedDivisions();

        long nextHour = checked(Clock.CurrentHour+1);
```

Et juste après `Engagements.ProcessEngagements(Clock.CurrentHour, _divisions, SupplyNetwork.Links);` (ligne 66 avant saisie) :

```csharp
        Engagements.ProcessEngagements(Clock.CurrentHour, _divisions, SupplyNetwork.Links);

        PurgeDissolvedAndDepletedUnengagedDivisions();

        var arrivals = new List<Division>();
```

### 3c — Ignorer les divisions dissoutes dans `ProcessEndedEngagements`

**Emplacement :** ligne 454 avant saisie — **remplacer** `if (engagement.WasExtractedBeforeEnd(division))` par :

```csharp
                if (engagement.WasExtractedBeforeEnd(division) || division.IsDissolved)
                    continue;
```

### 3d — Ajouter `PurgeDissolvedAndDepletedUnengagedDivisions`

**Emplacement :** juste avant `private void ProcessRetreatTransitions()` (ligne 519 avant saisie) :

```csharp
    private void PurgeDissolvedAndDepletedUnengagedDivisions()
    {
        bool anyRemoved = false;

        for (int i = 0; i < _divisions.Count; i++)
        {
            var division = _divisions[i];
            if (!division.IsDissolved)
            {
                if (division.IsEngaged || !division.HasNoDeployableManpower)
                    continue;

                Engagements.OnDivisionDissolved(division);
                division.Dissolve();
            }

            _dissolvedThisTick.Add(division);
            anyRemoved = true;
        }

        if (anyRemoved)
            _divisions.RemoveAll(division => division.IsDissolved);
    }
```

---

## 4. `tests/WoF.Simulation.Tests/Combat/Tactical/Deployment/EngagementBattleAttachmentTests.cs`

### 4a — Ajouter `using WoF.Simulation.Military.Composition;`

**Emplacement :** ligne 7 avant saisie (juste après `using WoF.Simulation.Military.Combat.Tactical;`).

### 4b — Migrer `DeployedDivisionAtZeroPersonnelStillCompletesNextTick`

**Emplacement :** lignes 1247–1278 avant saisie — **remplacer** toute la méthode par :

```csharp
    [Fact]
    public void DeployedDivisionAtZeroPersonnelDissolvesAndClosesBattleWithWinner()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(menPerCompany: 8, engine: engine);
        var built = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));
        var battalion = scenario.First.Battalions[0];
        engine.Tick();
        long hour = engine.Clock.CurrentHour + 1;

        var deployments = built.Battle.GetBattalionDeployments(battalion).ToArray();
        Assert.Equal(battalion.Companies.Count, deployments.Length);
        foreach (var deployment in deployments)
        {
            double depth = built.Battle.PersonnelExposure.Get(deployment).ExposedDepthMeters;
            EngagementBattleTestScenario.Empty(deployment.Company);
            built.Battle.PersonnelExposure.Set(deployment, new TacticalPersonnelExposure(0, 0, 0, depth));
        }

        Assert.False(scenario.First.IsBroken);
        engine.Tick();

        Assert.Equal(hour, engine.Clock.CurrentHour);
        Assert.False(scenario.Battle.IsActive);
        Assert.Same(scenario.Blue, scenario.Battle.WinnerCountry);
        Assert.Same(scenario.Blue, scenario.Province.Controller);
        Assert.True(scenario.First.IsDissolved);
        Assert.Null(scenario.First.CurrentEngagement);
        Assert.Null(scenario.First.CurrentProvince);
        Assert.False(scenario.First.IsRetreating);
        Assert.DoesNotContain(scenario.First, engine.Divisions);
        Assert.Equal(new[] { scenario.First }, engine.DissolvedThisTick);
        var report = Assert.Single(engine.Engagements.History.Reports);
        Assert.Contains(report.Participants, p => p.DivisionName == scenario.First.Name);

        engine.Tick();
        Assert.Empty(engine.DissolvedThisTick);
    }
```

### 4c — Migrer les 6 tests `ReinforcementWait` (remplacer `EmptyReinforcement` par un tiers vivant en `ParticipantWithoutSide`)

**Emplacement :** lignes 1531–1748 avant saisie — **remplacer** les six méthodes (du `[Fact]` de `WaitingProvinceReinforcementRetriesNextHourWithArrivalRole` jusqu’à `var unreachable = ...` dans `ProvinceWaitWithdrawalCommitsOnlyOnAnEffectiveDeparture`) par :

```csharp
    [Fact]
    public void WaitingProvinceReinforcementRetriesNextHourWithArrivalRole()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine);
        // Le pays tiers ne peut recevoir le rôle d'attaquant que grâce au contexte d'arrivée.
        scenario.Battle.AddParticipant(scenario.First, scenario.Battle.StartHour, EngagementRole.Attacker);
        scenario.Battle.AddParticipant(scenario.Second, scenario.Battle.StartHour, EngagementRole.Defender);
        var built = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));
        var third = new Country(3, "Vert");
        scenario.Diplomacy.DeclareWar(third, scenario.Blue);
        // En guerre contre les deux camps au premier essai : ParticipantWithoutSide place le renfort en attente.
        scenario.Diplomacy.DeclareWar(third, scenario.Red);
        var reinforcement = StartReinforcement(engine, scenario.Border, scenario.Province, third);
        var company = Assert.Single(reinforcement.Battalions[0].Companies);
        reinforcement.ReplacePlannedRoute(new[] { scenario.Border });

        engine.Tick();
        long hour = engine.Clock.CurrentHour;

        Assert.True(scenario.System.IsWaitingForReinforcement(reinforcement));
        Assert.Null(reinforcement.CurrentEngagement);
        Assert.Null(built.Battle.FindDeployment(company));
        Assert.Same(scenario.Blue, scenario.Province.Controller);
        Assert.Null(reinforcement.Transit);
        Assert.Same(scenario.Border, reinforcement.NextQueuedDestination);

        Assert.True(scenario.Diplomacy.MakePeace(third, scenario.Red));
        scenario.System.DetectProvinceEngagements(engine.Divisions, hour, new[] { reinforcement });
        Assert.True(scenario.System.IsWaitingForReinforcement(reinforcement));
        Assert.Null(reinforcement.CurrentEngagement);

        engine.Tick();

        Assert.False(scenario.System.IsWaitingForReinforcement(reinforcement));
        Assert.Same(scenario.Battle, reinforcement.CurrentEngagement);
        Assert.Equal(hour + 1, scenario.Battle.GetJoinHour(reinforcement));
        Assert.Equal(EngagementRole.Attacker, scenario.Battle.GetRole(reinforcement));
        Assert.Same(scenario.Border, scenario.Battle.GetEntryProvince(reinforcement));
        Assert.NotNull(built.Battle.FindDeployment(company));
        Assert.Null(reinforcement.Transit);

        engine.Tick();
        Assert.Equal(hour + 2, built.Battle.DirectFire.LastCasualtyPhase?.Hour);
    }

    [Fact]
    public void WaitingProvinceReinforcementDoesNotCaptureRetroactivelyAtClosure()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine);
        scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));
        var third = new Country(3, "Vert");
        scenario.Diplomacy.DeclareWar(third, scenario.Red);
        scenario.Diplomacy.DeclareWar(third, scenario.Blue);
        var reinforcement = StartReinforcement(engine, scenario.Border, scenario.Province, third);

        engine.Tick();
        Assert.True(scenario.System.IsWaitingForReinforcement(reinforcement));
        Assert.Same(scenario.Blue, scenario.Province.Controller);

        // Terminer sans vainqueur ni adversaire disponible pour un nouvel engagement.
        scenario.First.LoseOrganization(scenario.First.Organization);
        scenario.Second.LoseOrganization(scenario.Second.Organization);
        engine.Tick();

        Assert.False(scenario.Battle.IsActive);
        Assert.False(scenario.System.IsWaitingForReinforcement(reinforcement));
        Assert.Null(reinforcement.CurrentEngagement);
        Assert.Same(scenario.Province, reinforcement.CurrentProvince);
        Assert.Same(scenario.Blue, scenario.Province.Controller);
    }

    [Fact]
    public void WaitingReinforcementIsReleasedWhenHostilityEnds()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine);
        scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));
        var third = new Country(3, "Vert");
        scenario.Diplomacy.DeclareWar(third, scenario.Red);
        scenario.Diplomacy.DeclareWar(third, scenario.Blue);
        var reinforcement = StartReinforcement(engine, scenario.Border, scenario.Province, third);

        engine.Tick();
        Assert.True(scenario.System.IsWaitingForReinforcement(reinforcement));

        Assert.True(scenario.Diplomacy.MakePeace(third, scenario.Red));
        Assert.True(scenario.Diplomacy.MakePeace(third, scenario.Blue));
        engine.Tick();

        Assert.False(scenario.System.IsWaitingForReinforcement(reinforcement));
        Assert.Same(scenario.Battle, Assert.Single(scenario.System.ActiveEngagements));
        Assert.True(scenario.Diplomacy.AreAtWar(scenario.Red, scenario.Blue));
        Assert.Null(reinforcement.CurrentEngagement);
        Assert.Same(scenario.Province, reinforcement.CurrentProvince);
        Assert.Same(scenario.Blue, scenario.Province.Controller);
    }

    [Fact]
    public void TransitWaitKeepsItsContactAndExcludesNewMeetings()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(meeting: true, engine: engine);
        var built = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));
        var third = new Country(3, "Vert");
        var passerbyCountry = new Country(4, "Orange");
        scenario.Diplomacy.DeclareWar(third, scenario.Red);
        scenario.Diplomacy.DeclareWar(third, scenario.Blue);
        scenario.Diplomacy.DeclareWar(third, passerbyCountry);
        var reinforcement = StartReinforcement(
            engine, scenario.Border, scenario.Province, third, hours: 2, fuel: 5);
        var company = Assert.Single(reinforcement.Battalions[0].Companies);

        engine.Tick();
        var transit = Assert.IsType<TransitState>(reinforcement.Transit);
        double fuel = reinforcement.Fuel;
        Assert.Equal(0.5d, transit.Progress);
        Assert.False(transit.IsPaused);
        Assert.True(scenario.System.IsWaitingForReinforcement(reinforcement));

        var exit = new Province(3, "Sortie neutre", TerrainType.Plains);
        scenario.Province.ConnectTo(exit);
        Assert.False(engine.TryOrderMoveTo(reinforcement, exit));
        Assert.False(engine.TryOrderExplicitPath(reinforcement, new[] { exit }));
        Assert.Null(reinforcement.PlannedRoute);
        Assert.Same(transit, reinforcement.Transit);

        // Ce voyageur a un ennemi au point d'attente et aucun dans la bataille existante.
        var passerby = StartReinforcement(engine, scenario.Province, scenario.Border, passerbyCountry);
        engine.Tick();

        Assert.Equal(fuel, reinforcement.Fuel);
        Assert.Equal(0.5d, transit.Progress);
        Assert.False(transit.IsPaused);
        Assert.True(scenario.System.IsWaitingForReinforcement(reinforcement));
        Assert.Same(scenario.Battle, Assert.Single(scenario.System.ActiveEngagements));
        Assert.Null(passerby.CurrentEngagement);
        Assert.Same(scenario.Border, passerby.CurrentProvince);

        Assert.True(engine.StopDivisionMovement(reinforcement));
        engine.Tick();
        Assert.Equal(fuel, reinforcement.Fuel);
        Assert.Equal(0.5d, transit.Progress);
        Assert.True(transit.IsPaused);
        Assert.True(scenario.System.IsWaitingForReinforcement(reinforcement));

        long hour = engine.Clock.CurrentHour;
        Assert.True(scenario.Diplomacy.MakePeace(third, scenario.Red));
        scenario.System.DetectTransitEngagements(engine.Divisions, hour);
        Assert.True(scenario.System.IsWaitingForReinforcement(reinforcement));
        Assert.Null(reinforcement.CurrentEngagement);

        engine.Tick();
        Assert.False(scenario.System.IsWaitingForReinforcement(reinforcement));
        Assert.Same(scenario.Battle, reinforcement.CurrentEngagement);
        Assert.Equal(hour + 1, scenario.Battle.GetJoinHour(reinforcement));
        Assert.Same(scenario.Border, scenario.Battle.GetEntryProvince(reinforcement));
        Assert.NotNull(built.Battle.FindDeployment(company));
    }

    [Fact]
    public void CompletedTransitWaitFinalizesWithoutExtraFuelAtClosure()
    {
        var engine = new SimulationEngine();
        var red = new Country(1, "Rouge");
        var blue = new Country(2, "Bleu");
        var third = new Country(3, "Vert");
        var destination = new Province(1, "Champ", TerrainType.Plains, blue);
        var origin = new Province(2, "Voisine", TerrainType.Plains, red);
        destination.ConnectTo(origin);
        engine.Diplomacy.DeclareWar(red, blue);
        engine.Diplomacy.DeclareWar(third, red);
        engine.Diplomacy.DeclareWar(third, blue);
        var first = StartReinforcement(engine, origin, destination, red);
        var second = StartReinforcement(engine, destination, origin, blue);
        // La rencontre a lieu à l'extrémité atteinte par Rouge, avant que Bleu démarre.
        first.AdvanceOneHour();
        engine.Clock.AdvanceOneHour();
        engine.Engagements.DetectTransitEngagements(engine.Divisions, engine.Clock.CurrentHour);
        var engagement = Assert.Single(engine.Engagements.ActiveEngagements);
        Assert.Equal(1d, first.Transit!.Progress);

        var catalog = new ProvinceTerrainCatalog(20261125);
        catalog.SetBorders(destination, new[] { new ProvinceNeighborBorder(origin.Id, 90, 1) });
        catalog.SetBorders(origin, new[] { new ProvinceNeighborBorder(destination.Id, 270, 1) });
        var field = new ProvinceBattlefieldGridCache(catalog).GetOrGenerate(engagement);
        Assert.True(EngagementBattleBuilder.TryBuild(
            field, engagement, out var preparation, out _, engine.Diplomacy));
        engine.Engagements.AttachPreparedTacticalBattle(preparation);
        var reinforcement = StartReinforcement(engine, origin, destination, third, fuel: 5);
        double startingFuel = reinforcement.Fuel;

        engine.Tick();

        Assert.Equal(startingFuel - 5, reinforcement.Fuel);
        Assert.Equal(1d, reinforcement.Transit!.Progress);
        Assert.Null(reinforcement.CurrentProvince);
        Assert.True(engine.Engagements.IsWaitingForReinforcement(reinforcement));

        second.LoseOrganization(second.Organization);
        engine.Tick();

        Assert.False(engagement.IsActive);
        Assert.False(engine.Engagements.IsWaitingForReinforcement(reinforcement));
        Assert.Null(reinforcement.Transit);
        Assert.Same(destination, reinforcement.CurrentProvince);
        Assert.Equal(startingFuel - 5, reinforcement.Fuel);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ProvinceWaitWithdrawalCommitsOnlyOnAnEffectiveDeparture(bool explicitPath)
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine);
        scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));
        var third = new Country(3, "Vert");
        scenario.Diplomacy.DeclareWar(third, scenario.Red);
        scenario.Diplomacy.DeclareWar(third, scenario.Blue);
        var reinforcement = StartReinforcement(engine, scenario.Border, scenario.Province, third);
        reinforcement.ReplacePlannedRoute(new[] { scenario.Border });
        var oldRoute = reinforcement.PlannedRoute;

        var exit = new Province(3, "Sortie", TerrainType.Plains, third);
        var next = new Province(4, "Étape suivante", TerrainType.Plains, third);
        var unreachable = new Province(5, "Sans liaison", TerrainType.Plains, third);
```

### 4d — Adapter `PreparedBattleWithdrawalSelectsFreeRearCellsDynamicallyAndReportsBlocked` et supprimer `EmptyReinforcement`

**Emplacement 1 :** début de `PreparedBattleWithdrawalSelectsFreeRearCellsDynamicallyAndReportsBlocked` (lignes 2327–2359 avant saisie) — **remplacer** jusqu’à `var secondUnits = battle.GetBattalionDeployments(second);` inclus par :

```csharp
    [Fact]
    public void PreparedBattleWithdrawalSelectsFreeRearCellsDynamicallyAndReportsBlocked()
    {
        var engine = new SimulationEngine();
        var red = new Country(1, "Rouge");
        var blue = new Country(2, "Bleu");
        var province = new Province(1, "Champ", TerrainType.Plains, blue);
        var border = new Province(2, "Voisine", TerrainType.Plains, red);
        province.ConnectTo(border);
        var catalog = new ProvinceTerrainCatalog(20261125);
        catalog.SetBorders(province, new[] { new ProvinceNeighborBorder(border.Id, 90, 1) });
        catalog.SetBorders(border, new[] { new ProvinceNeighborBorder(province.Id, 270, 1) });
        var cache = new ProvinceBattlefieldGridCache(catalog);

        var firstDiv = EngagementBattleTestScenario.Formation(province, red, menPerCompany: 100, companiesPerBattalion: 4);
        // La division bleue garde un second bataillon vivant afin que vider le premier teste
        // WithdrawalBlocked sans dissoudre la division entière.
        var secondDiv = new Division("Bleu", province, 100, 100, country: blue,
            composition: new DivisionComposition(manpower: 500, infantryEquipment: 0, artillery: 0, tanks: 0));
        var second = new Battalion(1, "B1", BattalionType.Infantry);
        for (int i = 1; i <= 4; i++)
            second.AddCompany(new Company(i, $"Bleu-{i}", CompanyType.Infantry, new CompanyComposition(manpower: 100)));
        var secondAnchor = new Battalion(2, "B2", BattalionType.Infantry);
        secondAnchor.AddCompany(new Company(5, "Bleu-Anchor", CompanyType.Infantry, new CompanyComposition(manpower: 100)));
        secondDiv.AddBattalion(second);
        secondDiv.AddBattalion(secondAnchor);
        secondDiv.EnableHierarchicalResources();

        engine.DeclareWar(red, blue);
        engine.AddDivision(firstDiv);
        engine.AddDivision(secondDiv);
        engine.Clock.AdvanceOneHour();
        engine.Engagements.DetectProvinceEngagements(new[] { firstDiv, secondDiv }, currentHour: 1);
        var engagement = Assert.Single(engine.Engagements.ActiveEngagements);
        Assert.True(EngagementBattleBuilder.TryBuild(
            cache.GetOrGenerate(engagement), engagement, out var preparation, out _, engine.Diplomacy));
        var built = engine.Engagements.AttachPreparedTacticalBattle(
            preparation!, new TacticalReactionMovementProfile(metersPerHour: 1_000_000));
        var battle = built.Battle;
        var orchestrator = RegisteredHour(engine.Engagements, engagement).Orchestrator;

        var first = firstDiv.Battalions[0];
        var units = battle.GetBattalionDeployments(first);
        var reserve = Assert.Single(units, d => d.Role == CompanyDeploymentRole.Reserve);
        var front = units.First(d => d.Role == CompanyDeploymentRole.FrontLine);
        Relocate(built, reserve, front.Sector);
        reserve.ApplyMovementArrival(front.Sector, CompanyDeploymentRole.FrontLine);

        // Un renfort ami vient occuper dynamiquement la case arrière la plus proche de l'origine de repli.
        var reinforcement = StartReinforcement(engine, border, province, red);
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

        // Vider le premier bataillon bleu pour forcer un refus dans TryWithdrawBattalion -> Blocked.
        var secondUnits = battle.GetBattalionDeployments(second);
```

**Emplacement 2 :** lignes 2411–2416 avant saisie — **supprimer** la méthode privée `EmptyReinforcement(Division division)` désormais inutilisée.

---

## 5. `tests/WoF.Simulation.Tests/Combat/Tactical/Deployment/SingleProvinceBattleCoherenceTests.cs`

### 5a — Migrer le renfort `waitingRed` dans `SecondMeetingOnSameBattlefieldProvincePromotesAndMergesIntoSingleTacticalBattle`

**Emplacement 1 :** lignes 282–290 avant saisie — **remplacer** la création de `waitingRed` par :

```csharp
        // Placer un renfort vivant tiers (en guerre contre Rouge et Bleu -> ParticipantWithoutSide)
        // en ReinforcementWait en transit sur l'ancien MeetingEngagement (BorderA -> Province).
        // Avec DurationHours: 4 et 2h déjà avancées (0,50 -> 0,75 sur le tick), il touche exactement le point 0,75.
        var third = new Country(3, "Vert");
        s.Engine.DeclareWar(third, s.Red);
        s.Engine.DeclareWar(third, s.Blue);
        var waitingRed = EngagementBattleTestScenario.Formation(s.BorderA, third, menPerCompany: 10, companiesPerBattalion: 1);
        Assert.True(waitingRed.TryStartMovement(s.Province, new MovementPlan(DurationHours: 4, FuelPerHour: 0)));
        waitingRed.AdvanceOneHour();
        waitingRed.AdvanceOneHour();
        s.Engine.AddDivision(waitingRed);
```

**Emplacement 2 :** commentaire ligne 352 avant saisie :

```csharp
        // waitingRed a pu avancer de 0,75 à 1,0 et arriver dans Province (tiers hostile aux deux camps -> attente provinciale).
```

**Emplacement 3 :** ligne 360 avant saisie (juste avant `second.LoseOrganization(second.Organization);`) :

```csharp
        // Clôturer la bataille promue (rompre le camp Bleu) : _activeBattlefieldEngagements doit être nettoyé.
        // Mettre fin à la guerre tiers/Rouge pour éviter l'ouverture immédiate d'une bataille Rouge vs Vert sur ce tick.
        s.Engine.MakePeace(third, s.Red);
        second.LoseOrganization(second.Organization);
```

---

## 6. Nouveau fichier `tests/WoF.Simulation.Tests/Combat/Tactical/Deployment/HierarchicalDivisionDissolutionTests.cs`

Créer le fichier avec le contenu complet suivant :

```csharp
using WoF.Simulation.Core;
using WoF.Simulation.Diplomacy;
using WoF.Simulation.Military;
using WoF.Simulation.Military.Combat;
using WoF.Simulation.Military.Combat.Losses;
using WoF.Simulation.Military.Combat.Tactical;
using WoF.Simulation.World;
using WoF.Simulation.World.Terrain;

namespace WoF.Simulation.Tests.Combat.Tactical;

public sealed class HierarchicalDivisionDissolutionTests
{
    private static void EmptyDivision(Division division)
    {
        foreach (var battalion in division.Battalions)
        {
            foreach (var company in battalion.Companies)
                EngagementBattleTestScenario.Empty(company);
        }
    }

    private static EngagementBattlePreparation Prepare(EngagementBattleTestScenario scenario)
    {
        Assert.True(EngagementBattleBuilder.TryBuild(
            scenario.Field, scenario.Battle, out var ready, out _, scenario.Diplomacy));
        return ready!;
    }

    [Fact]
    public void EmptyHierarchicalDivisionOutsideCombatIsDissolvedAndRemovedFromEngine()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(menPerCompany: 8, engine: engine);
        scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));

        // 1. Division stationnée vide, 2. Division en transit vide, 3. Division en ReinforcementWait vidée ensuite.
        var emptyStationed = EngagementBattleTestScenario.Formation(scenario.Border, scenario.Red, menPerCompany: 4, companiesPerBattalion: 1);
        EmptyDivision(emptyStationed);

        var emptyTransit = EngagementBattleTestScenario.Formation(scenario.Border, scenario.Red, menPerCompany: 4, companiesPerBattalion: 1);
        Assert.True(emptyTransit.TryStartMovement(scenario.Province, new MovementPlan(DurationHours: 3, FuelPerHour: 0)));
        EmptyDivision(emptyTransit);

        var third = new Country(3, "Vert");
        engine.DeclareWar(third, scenario.Red);
        engine.DeclareWar(third, scenario.Blue);
        var waitingThenEmptied = EngagementBattleTestScenario.Formation(scenario.Border, third, menPerCompany: 4, companiesPerBattalion: 1);
        Assert.True(waitingThenEmptied.TryStartMovement(scenario.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));

        engine.AddDivision(emptyStationed);
        engine.AddDivision(emptyTransit);
        engine.AddDivision(waitingThenEmptied);

        // Tick 1 : emptyStationed et emptyTransit sont dissoutes dès le début du tick ;
        // waitingThenEmptied (vivante) entre en ReinforcementWait.
        engine.Tick();

        Assert.Equal(new[] { emptyStationed, emptyTransit }, engine.DissolvedThisTick);
        Assert.DoesNotContain(emptyStationed, engine.Divisions);
        Assert.DoesNotContain(emptyTransit, engine.Divisions);
        Assert.True(emptyStationed.IsDissolved);
        Assert.True(emptyTransit.IsDissolved);
        Assert.Null(emptyStationed.CurrentProvince);
        Assert.Null(emptyTransit.CurrentProvince);
        Assert.Null(emptyTransit.Transit);
        Assert.False(emptyStationed.TryStartMovement(scenario.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));

        // Une division dissoute ne peut ni être réajoutée au moteur ni être engagée.
        engine.AddDivision(emptyStationed);
        Assert.DoesNotContain(emptyStationed, engine.Divisions);
        emptyStationed.JoinEngagement(scenario.Battle);
        Assert.Null(emptyStationed.CurrentEngagement);
        emptyStationed.Dissolve(); // Idempotent.
        Assert.Throws<InvalidOperationException>(() => scenario.First.Dissolve());

        Assert.True(engine.Engagements.IsWaitingForReinforcement(waitingThenEmptied));

        // Tick 2 : waitingThenEmptied perd tous ses hommes -> attente nettoyée et dissolution.
        EmptyDivision(waitingThenEmptied);
        engine.Tick();

        Assert.True(waitingThenEmptied.IsDissolved);
        Assert.False(engine.Engagements.IsWaitingForReinforcement(waitingThenEmptied));
        Assert.Equal(new[] { waitingThenEmptied }, engine.DissolvedThisTick);
        Assert.DoesNotContain(waitingThenEmptied, engine.Divisions);
        Assert.Same(scenario.Blue, scenario.Province.Controller);

        // Une division ennemie vidée présente sur la province de sortie est dissoute AVANT
        // ProcessEngagements et ne bloque pas la validation de retraite sur ce tick.
        var departurePlan = new MovementPlan(DurationHours: 2, FuelPerHour: 0);
        Assert.True(scenario.System.TryRequestDeparture(
            scenario.Battle, scenario.First, scenario.Border, departurePlan, engine.Divisions));
        var emptyEnemyOnBorder = EngagementBattleTestScenario.Formation(
            scenario.Border, scenario.Blue, menPerCompany: 4, companiesPerBattalion: 1);
        EmptyDivision(emptyEnemyOnBorder);
        engine.AddDivision(emptyEnemyOnBorder);

        engine.Tick();

        Assert.True(emptyEnemyOnBorder.IsDissolved);
        Assert.Contains(emptyEnemyOnBorder, engine.DissolvedThisTick);
        Assert.False(scenario.Battle.IsActive);
        Assert.True(scenario.First.IsRetreating);
        Assert.Same(scenario.Border, scenario.First.Transit?.Destination);
    }

    [Fact]
    public void EmptyHierarchicalDivisionCannotOpenOrReinforceEngagementsDirectly()
    {
        var red = new Country(1, "Rouge");
        var blue = new Country(2, "Bleu");
        var p = new Province(1, "P", TerrainType.Plains, blue);
        var east = new Province(2, "E", TerrainType.Plains, red);
        p.ConnectTo(east);

        var diplomacy = new DiplomacySystem();
        diplomacy.DeclareWar(red, blue);
        var system = new EngagementSystem(diplomacy);

        // 1. Province : division hiérarchique vide n'ouvre pas de bataille.
        var emptyRed = EngagementBattleTestScenario.Formation(p, red, menPerCompany: 4, companiesPerBattalion: 1);
        EmptyDivision(emptyRed);
        var blueDiv = EngagementBattleTestScenario.Formation(p, blue, menPerCompany: 8, companiesPerBattalion: 1);
        system.DetectProvinceEngagements(new[] { emptyRed, blueDiv }, currentHour: 1);
        Assert.Empty(system.ActiveEngagements);

        // 2. Transit : croisement avec une division hiérarchique vide n'ouvre pas de rencontre.
        var emptyTransitRed = EngagementBattleTestScenario.Formation(east, red, menPerCompany: 4, companiesPerBattalion: 1);
        var movingBlue = EngagementBattleTestScenario.Formation(p, blue, menPerCompany: 8, companiesPerBattalion: 1);
        Assert.True(emptyTransitRed.TryStartMovement(p, new MovementPlan(DurationHours: 2, FuelPerHour: 0)));
        Assert.True(movingBlue.TryStartMovement(east, new MovementPlan(DurationHours: 2, FuelPerHour: 0)));
        emptyTransitRed.AdvanceOneHour();
        movingBlue.AdvanceOneHour();
        EmptyDivision(emptyTransitRed);
        system.DetectTransitEngagements(new[] { emptyTransitRed, movingBlue }, currentHour: 1);
        Assert.Empty(system.ActiveEngagements);

        // 3. Renfort dans une bataille existante : une division hiérarchique vide n'entre pas.
        var livingRed = EngagementBattleTestScenario.Formation(p, red, menPerCompany: 8, companiesPerBattalion: 1);
        system.DetectProvinceEngagements(new[] { livingRed, blueDiv }, currentHour: 1);
        var active = Assert.Single(system.ActiveEngagements);
        system.DetectProvinceEngagements(new[] { livingRed, blueDiv, emptyRed }, currentHour: 2);
        Assert.DoesNotContain(emptyRed, active.Participants);
        Assert.Null(emptyRed.CurrentEngagement);
    }

    [Fact]
    public void DepletedAllyInMultiDivisionTacticalBattleIsExtractedAndDissolvedWhileBattleContinues()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(menPerCompany: 8, engine: engine);
        var built = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));

        // Renfort allié rouge vivant : la bataille devient 2 vs 1.
        var allyRed = EngagementBattleTestScenario.Formation(scenario.Border, scenario.Red, menPerCompany: 8, companiesPerBattalion: 2);
        engine.AddDivision(allyRed);
        Assert.True(allyRed.TryStartMovement(scenario.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));

        engine.Tick(); // H2 : allyRed est admis dans la bataille tactique.
        Assert.Same(scenario.Battle, allyRed.CurrentEngagement);
        Assert.Equal(2, built.Battle.GetDivisionDeployments(allyRed).Count);

        // Vider complètement First (tout en mettant à jour son exposition tactique).
        foreach (var dep in built.Battle.GetDivisionDeployments(scenario.First).ToArray())
        {
            double depth = built.Battle.PersonnelExposure.Get(dep).ExposedDepthMeters;
            EngagementBattleTestScenario.Empty(dep.Company);
            built.Battle.PersonnelExposure.Set(dep, new TacticalPersonnelExposure(0, 0, 0, depth));
        }

        // H3 : First est extraite et dissoute ; la bataille tactique continue (allyRed vs Second).
        engine.Tick();
        long h3 = engine.Clock.CurrentHour;

        Assert.True(scenario.Battle.IsActive);
        Assert.Equal(h3, built.Battle.DirectFire.LastCasualtyPhase?.Hour);
        Assert.True(scenario.First.IsDissolved);
        Assert.Null(scenario.First.CurrentEngagement);
        Assert.Null(scenario.First.CurrentProvince);
        Assert.False(scenario.First.IsRetreating);
        Assert.True(scenario.Battle.WasExtractedBeforeEnd(scenario.First));
        Assert.Empty(built.Battle.GetDivisionDeployments(scenario.First));
        Assert.DoesNotContain(scenario.First, engine.Divisions);
        Assert.Equal(new[] { scenario.First }, engine.DissolvedThisTick);

        // H4 : la bataille tactique poursuit son cycle horaire sans erreur sur les unités restantes.
        engine.Tick();
        Assert.True(scenario.Battle.IsActive);
        Assert.Equal(h3 + 1, built.Battle.DirectFire.LastCasualtyPhase?.Hour);
        Assert.Empty(engine.DissolvedThisTick);

        // H5 : rupture de Second -> clôture, vainqueur Rouge, et First figure toujours au BattleReport.
        scenario.Second.LoseOrganization(scenario.Second.Organization);
        engine.Tick();

        Assert.False(scenario.Battle.IsActive);
        Assert.Same(scenario.Red, scenario.Battle.WinnerCountry);
        var report = Assert.Single(engine.Engagements.History.Reports);
        Assert.Contains(report.Participants, p => p.DivisionName == scenario.First.Name);
    }

    [Fact]
    public void HierarchicalDivisionDepletedInLegacyBattleIsDissolvedAndClosesOrContinuesBattle()
    {
        // 1. Bataille Legacy 1 vs 1 : la division hiérarchique vidée est dissoute et clôt la bataille.
        var engine = new SimulationEngine();
        var red = new Country(1, "Rouge");
        var blue = new Country(2, "Bleu");
        var p = new Province(1, "P", TerrainType.Plains, blue);
        engine.DeclareWar(red, blue);

        var dRed = EngagementBattleTestScenario.Formation(p, red, menPerCompany: 10, companiesPerBattalion: 1);
        var dBlue = EngagementBattleTestScenario.Formation(p, blue, menPerCompany: 10, companiesPerBattalion: 1);
        engine.AddDivision(dRed);
        engine.AddDivision(dBlue);
        engine.Tick(); // Ouverture Legacy.
        var battle = Assert.Single(engine.Engagements.ActiveEngagements);
        Assert.Equal(EngagementCombatMode.LegacyOperational, engine.Engagements.GetCombatMode(battle));

        EmptyDivision(dRed);
        engine.Tick();

        Assert.False(battle.IsActive);
        Assert.Same(blue, battle.WinnerCountry);
        Assert.True(dRed.IsDissolved);
        Assert.Null(dRed.CurrentEngagement);
        Assert.False(dRed.IsRetreating);
        Assert.DoesNotContain(dRed, engine.Divisions);
        Assert.Equal(new[] { dRed }, engine.DissolvedThisTick);

        // 2. Bataille Legacy 2 vs 1 : la division vidée est extraite et dissoute pendant que la bataille continue.
        var engine2 = new SimulationEngine();
        var p2 = new Province(2, "P2", TerrainType.Plains, blue);
        engine2.DeclareWar(red, blue);
        var r1 = EngagementBattleTestScenario.Formation(p2, red, menPerCompany: 10, companiesPerBattalion: 1);
        var r2 = EngagementBattleTestScenario.Formation(p2, red, menPerCompany: 10, companiesPerBattalion: 1);
        var b1 = EngagementBattleTestScenario.Formation(p2, blue, menPerCompany: 10, companiesPerBattalion: 1);
        engine2.AddDivision(r1);
        engine2.AddDivision(r2);
        engine2.AddDivision(b1);
        engine2.Tick();
        var battle2 = Assert.Single(engine2.Engagements.ActiveEngagements);

        EmptyDivision(r1);
        engine2.Tick();

        Assert.True(battle2.IsActive);
        Assert.True(r1.IsDissolved);
        Assert.True(battle2.WasExtractedBeforeEnd(r1));
        Assert.DoesNotContain(r1, engine2.Divisions);
        Assert.Equal(new[] { r1 }, engine2.DissolvedThisTick);

        // 3. Annihilation mutuelle : les deux camps tombent à 0 -> clôture sans vainqueur, deux dissolutions.
        EmptyDivision(r2);
        EmptyDivision(b1);
        engine2.Tick();

        Assert.False(battle2.IsActive);
        Assert.Null(battle2.WinnerCountry);
        Assert.True(r2.IsDissolved);
        Assert.True(b1.IsDissolved);
        Assert.Empty(engine2.Divisions);
        Assert.Equal(new[] { r2, b1 }, engine2.DissolvedThisTick);

        // 4. Appel direct à EngagementSystem.ProcessEngagements (hors SimulationEngine) :
        //    FinalizeDissolvedParticipants dissout directement le participant vidé à la clôture.
        var directDiplomacy = new DiplomacySystem();
        directDiplomacy.DeclareWar(red, blue);
        var directSystem = new EngagementSystem(directDiplomacy);
        var p3 = new Province(3, "P3", TerrainType.Plains, blue);
        var directRed = EngagementBattleTestScenario.Formation(p3, red, menPerCompany: 10, companiesPerBattalion: 1);
        var directBlue = EngagementBattleTestScenario.Formation(p3, blue, menPerCompany: 10, companiesPerBattalion: 1);
        directSystem.DetectProvinceEngagements(new[] { directRed, directBlue }, currentHour: 1);
        var directBattle = Assert.Single(directSystem.ActiveEngagements);
        EmptyDivision(directRed);
        directSystem.ProcessEngagements(currentHour: 2);

        Assert.False(directBattle.IsActive);
        Assert.Same(blue, directBattle.WinnerCountry);
        Assert.True(directRed.IsDissolved);
        Assert.Null(directRed.CurrentProvince);
    }

    [Fact]
    public void PartiallyDepletedHierarchicalAndLegacyDivisionsAreNotDissolved()
    {
        var engine = new SimulationEngine();
        var red = new Country(1, "Rouge");
        var blue = new Country(2, "Bleu");
        var p = new Province(1, "P", TerrainType.Plains, blue);
        engine.DeclareWar(red, blue);

        // Division hiérarchique : compagnie 0 vidée, compagnie 1 garde 1 homme -> vivante.
        var partial = EngagementBattleTestScenario.Formation(p, red, menPerCompany: 1, companiesPerBattalion: 2);
        EngagementBattleTestScenario.Empty(partial.Battalions[0].Companies[0]);

        // Division Legacy à 0 homme : hors périmètre de dissolution hiérarchique -> reste vivante.
        var legacyZero = new Division("LegacyZero", p, 100, 100, country: blue);
        legacyZero.Composition.Manpower.ApplyCasualties(
            new PersonnelCasualtyReport(legacyZero.Composition.Manpower.Current, 0, 0));
        Assert.Equal(0, legacyZero.Composition.Manpower.Current);

        engine.AddDivision(partial);
        engine.AddDivision(legacyZero);

        engine.Tick();

        Assert.False(partial.IsDissolved);
        Assert.False(legacyZero.IsDissolved);
        Assert.Empty(engine.DissolvedThisTick);
        Assert.Equal(2, engine.Divisions.Count);
        Assert.Single(engine.Engagements.ActiveEngagements);
    }
}
```

---

## 7. Entrée à saisir dans `Journaux_Dev.md`

Penser d’abord à reporter le hash `f210913078254434a632c4fe728b004836597b71` sur l’entrée précédente (**Q1a**), puis ajouter en fin de `Journaux_Dev.md` (laisser `# COMMIT #` vide) :

```markdown
# COMMIT #
**Question n° 1 (sous-lot Q1b : 1B) — Dissolution définitive des divisions hiérarchiques à effectif nul**

Dernier refus opérationnel de la Question n° 1 avant 3e.5a : une division hiérarchique tombée à zéro homme ne pouvait plus être déployée (`NoCompanies`) mais subsistait comme instance fantôme dans le moteur ou dans un combat actif. Ce sous-lot dissout définitivement toute division hiérarchique sans homme déployable, hors combat comme en cours de bataille, en conservant `NoCompanies` uniquement comme garde défensive pure dans `EngagementBattleBuilder`.

### Règle et modifications

- **État de dissolution sur `Division` ([Division.cs](src/WoF.Simulation/Military/Division.cs)).** `Division.HasNoDeployableManpower` contrôle en court-circuit $O(1)$ dès la première compagnie à effectif positif si une division `Hierarchical` est entièrement vide (renvoie toujours `false` en mode `Legacy`). `Division.Dissolve()` est idempotente, refuse par `InvalidOperationException` toute division encore engagée (`IsEngaged`), passe `IsDissolved = true` et efface `IsBroken`, `RetreatPhase`, `PlannedRoute`, `Transit`, `CurrentProvince` et `EnteredFrom`. `TryStartMovementInternal` et `JoinEngagement` rejettent toute division dissoute.
- **Dissolution en cours de combat et exclusion directe ([EngagementSystem.cs](src/WoF.Simulation/Military/Combat/EngagementSystem.cs)).** `IsExcludedFromEngagement` (`IsBroken || IsDissolved || HasNoDeployableManpower`) et `IsCombatCapable` unifient les contrôles des détections (`DetectProvinceEngagements`, `DetectTransitEngagements`), des renforts (`AddReinforcementsToProvinceEngagement`, `AddReinforcementsToTransitEngagements`, `AdmitTransitDivisionIntoProvinceBattle`, `TryGetValidReinforcementWait`), des décomptes de camps capables (`CountCapableCountries`, `ResolveEngagementIfPossible`, `ValidateTacticalHour`, `PrepareTacticalHours`) et des filtres d’hostilité. Dans `ProcessEngagements` (tactique) et `ProcessEngagementTick` (Legacy), `DissolveOrDeferDepletedParticipants` retire les participants hiérarchiques épuisés : si la bataille se poursuit (`CountCapableCountries > 1`), chaque division vidée quitte l’engagement (`LeaveEngagement`), est marquée extraite (`MarkExtracted`), est purgée de la `TacticalBattle` par `Orchestrator.ExtractDivision` en mode tactique et est dissoute tout en restant tracée dans `Engagement.Participants` pour le `BattleReport` final ; sinon `ResolveEngagementIfPossible` clôt immédiatement la bataille puis `FinalizeDissolvedParticipants` dissout les participants vidés. `OnDivisionDissolved` supprime une éventuelle `ReinforcementWait`.
- **Purge et exposition par tick ([SimulationEngine.cs](src/WoF.Simulation/Core/SimulationEngine.cs)).** `SimulationEngine.DissolvedThisTick` expose dans l’ordre de `_divisions` les divisions dissoutes durant le tick courant, `AddDivision` ignore les divisions déjà dissoutes, `ProcessEndedEngagements` ignore les divisions dissoutes (pas de retraite fantôme ni reprise de transit), et `PurgeDissolvedAndDepletedUnengagedDivisions()` s’exécute avant `PrepareTacticalHours` (pour purger les divisions vidées hors combat avant les contrôles de sortie/retraite) et juste après `ProcessEngagements` (pour retirer de `_divisions` les divisions dissoutes en combat).
- **Migrations de tests ([EngagementBattleAttachmentTests.cs](tests/WoF.Simulation.Tests/Combat/Tactical/Deployment/EngagementBattleAttachmentTests.cs), [SingleProvinceBattleCoherenceTests.cs](tests/WoF.Simulation.Tests/Combat/Tactical/Deployment/SingleProvinceBattleCoherenceTests.cs)).** Les 7 tests d’attente en renfort qui utilisaient une division hiérarchique vidée (`EmptyReinforcement`) placent désormais un renfort vivant en `ReinforcementWait` via `ParticipantWithoutSide`, `DeployedDivisionAtZeroPersonnelStillCompletesNextTick` devient `DeployedDivisionAtZeroPersonnelDissolvesAndClosesBattleWithWinner`, et `PreparedBattleWithdrawalSelectsFreeRearCellsDynamicallyAndReportsBlocked` conserve un second bataillon vivant afin de tester `WithdrawalBlocked` sur un bataillon vide sans dissoudre la division.

### Tests ajoutés et raison d’être

| Test | Raison d’être |
|---|---|
| `EmptyHierarchicalDivisionOutsideCombatIsDissolvedAndRemovedFromEngine` | Vérifier la dissolution hors combat (stationnée, en transit, en `ReinforcementWait`), le retrait de `SimulationEngine.Divisions`, l’exposition dans `DissolvedThisTick`, le refus de réajout/mouvement/engagement, l’exception si engagée, et la purge avant `ProcessEngagements` sur une province de sortie. |
| `EmptyHierarchicalDivisionCannotOpenOrReinforceEngagementsDirectly` | Prouver que les appels directs à `DetectProvinceEngagements` et `DetectTransitEngagements` ignorent une division hiérarchique vide à l’ouverture comme en renfort. |
| `DeployedDivisionAtZeroPersonnelDissolvesAndClosesBattleWithWinner` (migré) | Vérifier qu’une division déployée tombée à zéro homme dans une bataille tactique 1 vs 1 est dissoute sans retraite fantôme, ferme la bataille avec vainqueur, figure encore dans `BattleReport` et disparaît de `DissolvedThisTick` au tick suivant. |
| `DepletedAllyInMultiDivisionTacticalBattleIsExtractedAndDissolvedWhileBattleContinues` | Prouver qu’en bataille tactique 2 vs 1, un allié tombé à zéro homme est extrait de `TacticalBattle`, dissous et retiré de `SimulationEngine.Divisions` tandis que la bataille poursuit ses heures suivantes puis inclut encore la division dissoute au `BattleReport`. |
| `HierarchicalDivisionDepletedInLegacyBattleIsDissolvedAndClosesOrContinuesBattle` | Vérifier la dissolution en bataille Legacy (1 vs 1, 2 vs 1, annihilation mutuelle sans vainqueur, et appel direct à `EngagementSystem.ProcessEngagements` hors `SimulationEngine`). |
| `PartiallyDepletedHierarchicalAndLegacyDivisionsAreNotDissolved` | Garantir qu’une division hiérarchique gardant au moins un homme dans une autre compagnie et une division en mode `Legacy` à zéro homme ne sont jamais dissoutes. |
```

---

## Preuves avant saisie (copie isolée de `f210913`)

Environnement : Debian WSL, SDK `10.0.401` ([global.json](../global.json)), configuration `Release`, cache NuGet hors ligne (`--source "$HOME/.nuget/packages" -p:NuGetAudit=false`).

- **Build Release :** `dotnet build PrototypeWoF.slnx -c Release` → **0 avertissement, 0 erreur**.
- **Tests ciblés :** `HierarchicalDivisionDissolutionTests` + `EngagementBattleAttachmentTests` + `SingleProvinceBattleCoherenceTests` → **83 / 83 réussis** (`0` échec, `0` ignoré).
- **Suite complète :** `dotnet test PrototypeWoF.slnx -c Release --no-build` → **1 257 / 1 257 réussis** (`0` échec, `0` ignoré, durée 16 s).
- **Mutations jetables (passe continue, référence `BASELINE OK`, 16 / 16 détectées, 0 survivante, 0 échec de compilation) :**
  - `M01` Désactiver `Division.HasNoDeployableManpower` → **DÉTECTÉE**.
  - `M02` Appliquer `HasNoDeployableManpower` au mode `Legacy` → **DÉTECTÉE**.
  - `M03` Dissoudre dès la première compagnie vide (court-circuit inversé) → **DÉTECTÉE**.
  - `M04` Autoriser `Division.Dissolve()` pendant `IsEngaged` → **DÉTECTÉE**.
  - `M05` Conserver `Transit` et `CurrentProvince` dans `Dissolve()` → **DÉTECTÉE**.
  - `M06` Autoriser `JoinEngagement` sur une division dissoute → **DÉTECTÉE**.
  - `M07` Ignorer `HasNoDeployableManpower` dans `IsExcludedFromEngagement` → **DÉTECTÉE**.
  - `M08` Court-circuiter `DissolveOrDeferDepletedParticipants` en branche tactique → **DÉTECTÉE**.
  - `M09` Omettre `Orchestrator.ExtractDivision` en 2 vs 1 tactique → **DÉTECTÉE**.
  - `M10` Omettre `engagement.MarkExtracted` en 2 vs 1 → **DÉTECTÉE**.
  - `M11` Court-circuiter `DissolveOrDeferDepletedParticipants` en branche Legacy → **DÉTECTÉE**.
  - `M12` Omettre `FinalizeDissolvedParticipants` à la clôture directe → **DÉTECTÉE**.
  - `M13` Autoriser `SimulationEngine.AddDivision` sur une division dissoute → **DÉTECTÉE**.
  - `M14` Omettre la purge pré-`PrepareTacticalHours` dans `SimulationEngine.Tick()` → **DÉTECTÉE**.
  - `M15` Omettre la purge post-`ProcessEngagements` dans `SimulationEngine.Tick()` → **DÉTECTÉE**.
  - `M16` Omettre `_dissolvedThisTick.Clear()` en début de `Tick()` → **DÉTECTÉE**.
- **Après restauration des 16 mutations :** build Release **0 avertissement, 0 erreur** ; **1 257 / 1 257 tests** réussis.

### Non vérifié dans Q1b

- Dissolution d’une division en mode `Legacy` à effectif nul (hors périmètre, Legacy étant destiné au retrait).
- Reconstitution stratégique ultérieure d’une division dissoute ou restitution d’équipements résiduels en dépôt.
- Raccordement automatique des batailles tactiques dans `SimulationEngine.Tick()` (**3e.5a**) et rendu natif Windows / Avalonia.
