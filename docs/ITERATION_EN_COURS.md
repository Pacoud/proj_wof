# Itération en cours — Question n° 3 : cohérence « une bataille = une province » (fusion et promotion)

- **Commit de départ :** `d3c2d7f9fae2d5f70ec396b2ba67ee4d56c52dad` (*Retraite automatique (Divisions) en transit inter province et retraite individuelle par division permise en combat multi divisions*).
- **Date :** 18 décembre 2026.
- **Périmètre validé :** **Option A** (fusion en une seule bataille active par `BattlefieldProvince` avec promotion atomique `MeetingEngagement → ProvinceBattle` et index `_activeBattlefieldEngagements` ouvert au futur débordement inter-provinces) + **Choix 1** (adaptation du test `MeetingEngagementEncircledOriginFallsBackAndExitsWhenOriginReopens` afin que le bloqueur occupe la province arrière `MeetingBorderNeighbor` et non `BattlefieldProvince`). **3 fichiers de production**, **2 fichiers de tests**, `Journaux_Dev.md` et documentation.
- **Rappel de méthode (`AGENTS.md`) :** Les 5 fichiers C# ci-dessous ont déjà été vérifiés intégralement en copie isolée (build Release, 1 249 tests, 16/16 mutations détectées). Une fois votre saisie terminée et votre build/tests confirmés localement, un contrôle par `diff` entre votre saisie et ces blocs suffira à clôturer le lot.

---

## Bloc 1 — `src/WoF.Simulation/Military/Division.cs`

**Emplacement :** Juste après `FinalizeArrival()` (lignes 604–624), avant `GetHierarchicalResourceTotals()`.

**Rôle :** Bascule physiquement une division en transit sur une liaison incidente dans la province du champ de bataille, en conservant `EnteredFrom = Transit.Origin` si elle entrait vers `province` et `EnteredFrom = null` si elle sortait de `province`, tout en préservant `CurrentEngagement`, `PlannedRoute` et `RetreatPhase`.

```csharp
    internal void EnterProvinceFromTransit(Province province)
    {
        ArgumentNullException.ThrowIfNull(province);

        if (Transit == null)
        {
            throw new InvalidOperationException(
                "Cannot enter a province from transit when no transit is active.");
        }

        if (!ReferenceEquals(Transit.Origin, province)
            && !ReferenceEquals(Transit.Destination, province))
        {
            throw new InvalidOperationException(
                "Target province does not belong to the active transit connection.");
        }

        EnteredFrom = ReferenceEquals(Transit.Origin, province)
            ? null
            : Transit.Origin;
        CurrentProvince = province;
        Transit = null;
    }
```

---

## Bloc 2 — `src/WoF.Simulation/Military/Combat/Engagement.cs`

### 2a — Setters privés pour la promotion atomique

**Emplacement :** Lignes 31–47. Remplacer les propriétés en lecture seule (`Type`, `Province`, `ConnectionA`, `ConnectionB`, `MeetingBorderNeighbor`, `ConnectionProgress`) par :

```csharp
    public EngagementType Type { get; private set; }

    public Province? Province { get; private set; }

    public Province? ConnectionA { get; private set; }

    public Province? ConnectionB { get; private set; }

    /// <summary>Province du champ, fixée lors de la création de cet engagement.</summary>
    public Province BattlefieldProvince { get; }

    /// <summary>Sur une liaison, province voisine désignant le bord du champ.</summary>
    public Province? MeetingBorderNeighbor { get; private set; }

    public TerrainType BattleTerrain => BattlefieldProvince.Terrain;

    public double? ConnectionProgress { get; private set; }
```

### 2b — Méthode `PromoteToProvinceBattle()`

**Emplacement :** Juste après `WasExtractedBeforeEnd(Division division)` (lignes 152–156), avant `GetInitialSnapshot`.

```csharp
    internal void PromoteToProvinceBattle()
    {
        if (!IsActive)
            throw new InvalidOperationException("Cannot promote an ended engagement.");

        if (Type != EngagementType.MeetingEngagement)
            throw new InvalidOperationException("Only a meeting engagement can be promoted to a province battle.");

        Type = EngagementType.ProvinceBattle;
        Province = BattlefieldProvince;
        ConnectionA = null;
        ConnectionB = null;
        ConnectionProgress = null;
        MeetingBorderNeighbor = null;
    }
```

---

## Bloc 3 — `src/WoF.Simulation/Military/Combat/EngagementSystem.cs`

### 3a — Remplacer `_activeProvinceEngagements` par `_activeBattlefieldEngagements`

**Emplacement :** Lignes 104–105. Remplacer `_activeProvinceEngagements` par :

```csharp
    // Index unique par province de champ de bataille : au plus un engagement actif par province.
    // Plusieurs provinces pourront pointer vers le même engagement lors d'un débordement inter-provinces.
    private readonly Dictionary<Province, Engagement> _activeBattlefieldEngagements =
            new(ReferenceEqualityComparer.Instance);
```

### 3b — Fusion et promotion dans `DetectProvinceEngagements`

**Emplacement :** Lignes 195–210 (recherche de `existing` dans `DetectProvinceEngagements`). Remplacer le bloc `_activeProvinceEngagements.TryGetValue(...)` jusqu’à `continue;` par :

```csharp
            _activeBattlefieldEngagements.TryGetValue(
                province,
                out Engagement? existing 
                );

            if (existing != null)
            {
                if (existing.Type == EngagementType.MeetingEngagement)
                {
                    bool hasHostileStationed = divisionsHere.Any(candidate =>
                        !candidate.IsEngaged
                        && !candidate.IsBroken
                        && !candidate.IsRetreating
                        && !existing.WasExtractedBeforeEnd(candidate)
                        && HasHostileParticipant(existing, candidate));

                    if (!hasHostileStationed)
                        continue;

                    PromoteMeetingToProvinceBattle(existing);
                }

                AddReinforcementsToProvinceEngagement(
                    existing,
                    divisionsHere,
                    arrivalSet,
                    currentHour
                );

                continue;
            }
```

### 3c — Fusion lors d’un croisement en transit dans `DetectNewTransitEngagements` et aides associées

**Emplacement :** Dans `DetectNewTransitEngagements` (lignes 611–677), ajouter la garde `first.Transit is null || second.Transit is null`, résoudre `battlefieldProvince` avant de créer un `MeetingEngagement`, déléguer à `TryMergeTransitPairIntoBattlefieldEngagement` si la province est déjà occupée, et ajouter les 5 aides juste après `DetectNewTransitEngagements` (avant `AreTravellingOppositeDirections`).

```csharp
                if (first.IsEngaged
                    || second.IsEngaged
                    || first.Transit is null
                    || second.Transit is null
                    || IsWaitingForReinforcement(first)
                    || IsWaitingForReinforcement(second))
                {
                    continue;
                }

                if (!AreHostile(
                        first,
                        second))
                {
                    continue;
                }

                if (!AreTravellingOppositeDirections(
                        first,
                        second))
                {
                    continue;
                }

                if (!TryCalculateMeetingPoint(
                        first,
                        second,
                        out Province connectionA,
                        out Province connectionB,
                        out  double contactProgress))
                {
                    continue;
                }

                Province battlefieldProvince =
                    BattleTerrainResolver.ResolveMeetingProvince(
                        connectionA,
                        connectionB,
                        contactProgress);

                if (_activeBattlefieldEngagements.TryGetValue(
                        battlefieldProvince,
                        out Engagement? existing))
                {
                    TryMergeTransitPairIntoBattlefieldEngagement(
                        existing,
                        battlefieldProvince,
                        first,
                        second,
                        currentHour);
                    continue;
                }

                 SynchronizeDivisionToMeetingPoint(
                    first,
                    connectionA,
                    contactProgress
                );

                SynchronizeDivisionToMeetingPoint(
                    second,
                    connectionA,
                    contactProgress
                );

                var engagement =
                    new Engagement(
                        _nextEngagementId++,
                        currentHour,
                        connectionA,
                        connectionB,
                        contactProgress
                    );

                engagement.AddParticipant(
                    first,
                    currentHour
                );

                engagement.AddParticipant(
                    second,
                    currentHour
                );

                RegisterEngagement(engagement);
            }
        }
    }

    internal bool TryGetActiveBattlefieldEngagement(
        Province province,
        [NotNullWhen(true)] out Engagement? engagement)
    {
        ArgumentNullException.ThrowIfNull(province);
        return _activeBattlefieldEngagements.TryGetValue(province, out engagement);
    }

    internal bool HasActiveMeetingOnRoute(Province from, Province to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        return _activeMeetingEngagements.ContainsKey((from, to));
    }

    private void TryMergeTransitPairIntoBattlefieldEngagement(
        Engagement existing,
        Province battlefieldProvince,
        Division first,
        Division second,
        long currentHour)
    {
        bool firstEligible = !existing.WasExtractedBeforeEnd(first);
        bool secondEligible = !existing.WasExtractedBeforeEnd(second);
        bool firstHostile = firstEligible && HasHostileParticipant(existing, first);
        bool secondHostile = secondEligible && HasHostileParticipant(existing, second);

        if (!firstHostile && !secondHostile)
            return;

        if (existing.Type == EngagementType.MeetingEngagement)
            PromoteMeetingToProvinceBattle(existing);

        if (firstHostile)
            AdmitTransitDivisionIntoProvinceBattle(existing, battlefieldProvince, first, currentHour);

        if (secondHostile || (secondEligible && HasHostileParticipant(existing, second)))
            AdmitTransitDivisionIntoProvinceBattle(existing, battlefieldProvince, second, currentHour);

        if (!firstHostile && firstEligible && HasHostileParticipant(existing, first))
            AdmitTransitDivisionIntoProvinceBattle(existing, battlefieldProvince, first, currentHour);
    }

    private void AdmitTransitDivisionIntoProvinceBattle(
        Engagement engagement,
        Province battlefieldProvince,
        Division division,
        long currentHour)
    {
        if (division.IsEngaged || division.IsBroken || division.IsRetreating || division.Transit is null)
            return;

        division.EnterProvinceFromTransit(battlefieldProvince);
        TryAdmitReinforcement(
            engagement,
            division,
            arrived: division.EnteredFrom is not null,
            currentHour);
    }

    private void PromoteMeetingToProvinceBattle(Engagement engagement)
    {
        if (!engagement.IsActive || engagement.Type != EngagementType.MeetingEngagement)
            return;

        Province a = engagement.ConnectionA!;
        Province b = engagement.ConnectionB!;

        RemoveMeetingFromRoute(a, b, engagement);
        if (!ReferenceEquals(a, b))
            RemoveMeetingFromRoute(b, a, engagement);

        engagement.PromoteToProvinceBattle();

        Province province = engagement.BattlefieldProvince;
        foreach (var participant in engagement.Participants)
        {
            if (ReferenceEquals(participant.CurrentEngagement, engagement)
                && participant.Transit is not null)
            {
                participant.EnterProvinceFromTransit(province);
            }
        }

        // Libérer les attentes en transit attachées à l'ancienne rencontre pour éviter tout gel.
        List<Division>? staleTransitWaits = null;
        foreach (var (waitingDivision, wait) in _reinforcementWaits)
        {
            if (ReferenceEquals(wait.Engagement, engagement) && wait.Contact is not null)
            {
                staleTransitWaits ??= new List<Division>();
                staleTransitWaits.Add(waitingDivision);
            }
        }

        if (staleTransitWaits is not null)
        {
            for (int i = 0; i < staleTransitWaits.Count; i++)
                _reinforcementWaits.Remove(staleTransitWaits[i]);
        }
    }
```

### 3d — Indexation unifiée dans `RegisterEngagement` et `UnregisterEndedEngagement`

**Emplacement :** Dans `RegisterEngagement` (lignes 1912–1944 avant saisie), remplacer le bloc `if / else if / else` par :

```csharp
        if (engagement.Type == EngagementType.ProvinceBattle)
        {
            if (engagement.Province is null)
                throw new InvalidOperationException(
                    "Province battle has no province.");

            RegisterBattlefieldProvince(engagement.BattlefieldProvince, engagement);
        }
        else if (engagement.Type == EngagementType.MeetingEngagement)
        {
            Province a = engagement.ConnectionA
                ?? throw new InvalidOperationException(
                    "Meeting engagement has no origin.");

            Province b = engagement.ConnectionB
                ?? throw new InvalidOperationException(
                    "Meeting engagement has no destination.");

            RegisterBattlefieldProvince(engagement.BattlefieldProvince, engagement);

            AddMeetingToRoute(a, b, engagement);

            if (!ReferenceEquals(a, b))
                AddMeetingToRoute(b, a, engagement);
        }
        else
        {
            throw new InvalidOperationException(
                "Unsupported engagement type.");
        }
```

**Emplacement :** Dans `UnregisterEndedEngagement` (lignes 1990–2014 avant saisie), remplacer la fin de la méthode et ajouter `RegisterBattlefieldProvince` et `UnregisterBattlefieldProvinces` juste avant `RemoveMeetingFromRoute` :

```csharp
        UnregisterBattlefieldProvinces(engagement);

        if (engagement.Type == EngagementType.MeetingEngagement)
        {
            Province a = engagement.ConnectionA!;
            Province b = engagement.ConnectionB!;

            RemoveMeetingFromRoute(a, b, engagement);

            if (!ReferenceEquals(a, b))
                RemoveMeetingFromRoute(b, a, engagement);
        }
    }

    private void RegisterBattlefieldProvince(
        Province province,
        Engagement engagement)
    {
        if (!_activeBattlefieldEngagements.TryAdd(province, engagement))
        {
            throw new InvalidOperationException(
                "An active battle already exists here.");
        }
    }

    private void UnregisterBattlefieldProvinces(Engagement engagement)
    {
        Province province = engagement.BattlefieldProvince;

        if (!_activeBattlefieldEngagements.TryGetValue(
            province, out var indexed)
            || !ReferenceEquals(indexed, engagement))
        {
            throw new InvalidOperationException(
                "Battlefield province engagement index is inconsistent.");
        }

        _activeBattlefieldEngagements.Remove(province);
    }
```

### 3e — Garde d’unicité de `BattlefieldProvince` dans `AttachTacticalBattle`

**Emplacement :** Dans `AttachTacticalBattle` (ligne 2132 avant saisie), juste avant `_activeTacticalBattles.Add(engagement, battle);` :

```csharp
        if (!_activeBattlefieldEngagements.TryGetValue(
                engagement.BattlefieldProvince, out var indexedOwner)
            || !ReferenceEquals(indexedOwner, engagement))
        {
            throw new InvalidOperationException(
                "Another active battle occupies this battlefield province.");
        }
```

---

## Bloc 4 — `tests/WoF.Simulation.Tests/Combat/Tactical/Command/TacticalDivisionCommandTests.cs`

**Emplacement :** Remplacer `MeetingEngagementEncircledOriginFallsBackAndExitsWhenOriginReopens` (lignes 652–696) pour bloquer la vraie province arrière `MeetingBorderNeighbor` (extérieure à `BattlefieldProvince`), conformément au Choix 1 validé.

```csharp
    [Fact]
    public void MeetingEngagementEncircledOriginFallsBackAndExitsWhenOriginReopens()
    {
        var s = CreateSlowMeetingScenario(metersPerHour: 1_000_000, marchDurationHours: 6);

        // Tester le blocage sur la division entrante dont la province d'origine est MeetingBorderNeighbor
        // (province arrière distincte de BattlefieldProvince ; une division ennemie dans BattlefieldProvince
        // rejoindrait et promouvrait la bataille provinciale).
        var enteringDivision = Assert.Single(s.Built.InitialZones!.EnteringDivisions);
        var enteringOrigin = enteringDivision.Transit!.Origin;
        Assert.Same(s.Battle.MeetingBorderNeighbor, enteringOrigin);
        Assert.NotSame(s.Battle.BattlefieldProvince, enteringOrigin);
        var enteringCountry = enteringDivision.Country!;
        var enemyCountry = ReferenceEquals(enteringCountry, s.Red) ? s.Blue : s.Red;

        // Rendre la province d'origine de la division entrante ennemie : pas de sortie sûre possible.
        enteringOrigin.ChangeController(enemyCountry);

        var battalion = enteringDivision.Battalions[0];
        MoveReserveToFront(s.Built, battalion);
        ExhaustBattalionUntilCompleted(s.Engine, s.Built.Battle, s.Orchestrator, battalion);

        for (int i = 0; i < 4; i++)
            s.Engine.Tick();

        Assert.True(s.Battle.IsActive);
        Assert.Equal(TacticalDivisionRetreatStatus.EncircledFallback,
            s.Orchestrator.GetDivisionRetreatStatus(enteringDivision));
        Assert.Same(s.Battle, enteringDivision.CurrentEngagement);
        Assert.False(enteringDivision.IsRetreating);

        // Réouverture politique de la province d'origine mais occupée par une division hostile -> toujours encerclée.
        enteringOrigin.ChangeController(enteringCountry);
        var blocker = EngagementBattleTestScenario.Formation(enteringOrigin, enemyCountry, menPerCompany: 10, companiesPerBattalion: 1);
        s.Engine.AddDivision(blocker);

        s.Engine.Tick();
        Assert.True(s.Battle.IsActive);
        Assert.Equal(EngagementType.MeetingEngagement, s.Battle.Type);
        Assert.Equal(TacticalDivisionRetreatStatus.EncircledFallback,
            s.Orchestrator.GetDivisionRetreatStatus(enteringDivision));

        // Libération physique de la province d'origine (le bloqueur sort) -> la division évacue et rentre à son origine.
        var enemyRear = new Province(3, "Arriere-Ennemi", TerrainType.Plains, enemyCountry);
        enteringOrigin.ConnectTo(enemyRear);
        Assert.True(blocker.TryStartMovement(enemyRear, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));

        for (int i = 0; i < 12 && s.Battle.IsActive; i++)
            s.Engine.Tick();

        Assert.False(s.Battle.IsActive);
        Assert.Equal(TacticalDivisionRetreatStatus.Exited,
            s.Orchestrator.GetDivisionRetreatStatus(enteringDivision));
        Assert.True(enteringDivision.IsRetreating);
        Assert.Same(enteringOrigin, enteringDivision.Transit!.Destination);
    }
```

---

## Bloc 5 — Nouveau fichier `tests/WoF.Simulation.Tests/Combat/Tactical/Deployment/SingleProvinceBattleCoherenceTests.cs`

**Emplacement :** Créer ce nouveau fichier avec le contenu complet ci-dessous.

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

public sealed class SingleProvinceBattleCoherenceTests
{
    private sealed record ThreeProvinceSetup(
        SimulationEngine Engine,
        Country Red,
        Country Blue,
        Province Province,
        Province BorderA,
        Province BorderB,
        ProvinceBattlefieldGridCache Cache);

    private static ThreeProvinceSetup CreateThreeProvinceSetup()
    {
        var engine = new SimulationEngine();
        var red = new Country(1, "Rouge");
        var blue = new Country(2, "Bleu");
        var province = new Province(1, "Champ", TerrainType.Plains, blue);
        var borderA = new Province(2, "Est", TerrainType.Plains, red);
        var borderB = new Province(3, "Ouest", TerrainType.Plains, red);
        province.ConnectTo(borderA);
        province.ConnectTo(borderB);

        var catalog = new ProvinceTerrainCatalog(20261218);
        catalog.SetBorders(province, new[]
        {
            new ProvinceNeighborBorder(borderA.Id, 90, 1),
            new ProvinceNeighborBorder(borderB.Id, 270, 1)
        });
        catalog.SetBorders(borderA, new[] { new ProvinceNeighborBorder(province.Id, 270, 1) });
        catalog.SetBorders(borderB, new[] { new ProvinceNeighborBorder(province.Id, 90, 1) });
        var cache = new ProvinceBattlefieldGridCache(catalog);

        engine.DeclareWar(red, blue);
        return new ThreeProvinceSetup(engine, red, blue, province, borderA, borderB, cache);
    }

    private static Engagement StartMeetingInProvince(
        SimulationEngine engine,
        Province border,
        Province province,
        Division fromBorder,
        Division fromProvince)
    {
        engine.AddDivision(fromBorder);
        engine.AddDivision(fromProvince);
        engine.Clock.AdvanceOneHour();

        // fromBorder part de border (4h) avec 2h d'avance (0,50 -> 0,75 depuis border = 0,25 depuis province) ;
        // fromProvince part de province (4h) (0,00 -> 0,25 depuis province).
        // Le croisement a lieu strictement dans la moitié appartenant à province (0,25 < 0,50).
        var march4 = new MovementPlan(DurationHours: 4, FuelPerHour: 0);
        Assert.True(fromBorder.TryStartMovement(province, march4));
        fromBorder.AdvanceOneHour();
        fromBorder.AdvanceOneHour();

        Assert.True(fromProvince.TryStartMovement(border, march4));
        fromBorder.AdvanceOneHour();
        fromProvince.AdvanceOneHour();

        engine.Engagements.DetectTransitEngagements(new[] { fromBorder, fromProvince }, currentHour: 1);
        var battle = Assert.Single(engine.Engagements.ActiveEngagements);
        Assert.Equal(EngagementType.MeetingEngagement, battle.Type);
        Assert.Same(province, battle.BattlefieldProvince);
        return battle;
    }

    private static EngagementBattleBuildResult AttachPrepared(
        ThreeProvinceSetup setup,
        Engagement engagement,
        TacticalReactionMovementProfile? movement = null)
    {
        var field = setup.Cache.GetOrGenerate(engagement);
        Assert.True(
            EngagementBattleBuilder.TryBuild(
                field, engagement, out var preparation, out var refusal, setup.Engine.Diplomacy),
            $"Preparation refused: {refusal}");
        return setup.Engine.Engagements.AttachPreparedTacticalBattle(preparation!, movement);
    }

    private static TacticalHourlyCombatOrchestrator OrchestratorOf(EngagementSystem system, Engagement engagement)
    {
        Assert.True(system.TryGetHourlyRegistration(engagement, out var registration));
        return registration!.Orchestrator;
    }

    private static void Relocate(EngagementBattleBuildResult built, CompanyDeployment unit, BattleSector target)
    {
        unit.ApplyMovementArrival(target, unit.Role, isInTransit: false);
        built.Map.RelocateCompany(unit, target, built.Layout.GetCellCenter(target));
    }

    private static void MoveReserveToFront(EngagementBattleBuildResult built, Battalion battalion)
    {
        var units = built.Battle.GetBattalionDeployments(battalion);
        var frontSector = units.First(u => u.Role == CompanyDeploymentRole.FrontLine).Sector;
        foreach (var unit in units.Where(u => u.Role == CompanyDeploymentRole.Reserve))
        {
            Relocate(built, unit, frontSector);
            unit.ApplyMovementArrival(frontSector, CompanyDeploymentRole.FrontLine);
        }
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

    [Fact]
    public void TransitContactOnProvinceSideJoinsActiveProvinceBattleWithoutCreatingSecondEngagement()
    {
        var s = CreateThreeProvinceSetup();

        // Préparer une division Bleue déjà sortie de Province avant la bataille,
        // encore dans la moitié côté Province sur la liaison Province -> BorderB (progress = 1/6).
        var outgoingBlue1 = EngagementBattleTestScenario.Formation(s.Province, s.Blue, menPerCompany: 40, companiesPerBattalion: 1);
        s.Engine.AddDivision(outgoingBlue1);
        Assert.True(outgoingBlue1.TryStartMovement(s.BorderB, new MovementPlan(DurationHours: 6, FuelPerHour: 0)));

        // Ouvrir un ProvinceBattle tactique dans Province avec 2 divisions Red (entrées par BorderA) vs 1 Blue.
        var extractedRed = EngagementBattleTestScenario.Formation(s.BorderA, s.Red, menPerCompany: 60, companiesPerBattalion: 1);
        var allyRed = EngagementBattleTestScenario.Formation(s.BorderA, s.Red, menPerCompany: 60, companiesPerBattalion: 1);
        var defenderBlue = EngagementBattleTestScenario.Formation(s.Province, s.Blue, menPerCompany: 100, companiesPerBattalion: 4);
        s.Engine.AddDivision(extractedRed);
        s.Engine.AddDivision(allyRed);
        s.Engine.AddDivision(defenderBlue);

        Assert.True(extractedRed.TryStartMovement(s.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));
        Assert.True(allyRed.TryStartMovement(s.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));

        s.Engine.Tick();

        var battle = Assert.Single(s.Engine.Engagements.ActiveEngagements);
        Assert.Equal(EngagementType.ProvinceBattle, battle.Type);
        Assert.Same(s.Province, battle.BattlefieldProvince);
        Assert.True(s.Engine.Engagements.TryGetActiveBattlefieldEngagement(s.Province, out var indexed));
        Assert.Same(battle, indexed);

        var built = AttachPrepared(s, battle);

        // Extraire extractedRed vers BorderA pendant que la bataille continue.
        Assert.True(outgoingBlue1.StopMovement());
        Assert.True(s.Engine.Engagements.TryRequestDeparture(
            battle, extractedRed, s.BorderA, new MovementPlan(DurationHours: 1, FuelPerHour: 0), s.Engine.Divisions));
        s.Engine.Tick();

        Assert.True(battle.IsActive);
        Assert.True(battle.WasExtractedBeforeEnd(extractedRed));
        Assert.Same(s.BorderA, extractedRed.CurrentProvince);
        Assert.False(extractedRed.IsRetreating);

        // Cas 1a : Contact côté Province sur BorderB <-> Province entre incomingRed (BorderB -> Province)
        // et outgoingBlue1 (Province -> BorderB, progress = 1/6 depuis Province).
        // Aucun 2e engagement ne doit naître : incomingRed entre par le bord BorderB (disjoint de BorderA)
        // et outgoingBlue1 entre en zone arrière Bleue dans la MÊME TacticalBattle.
        var incomingRed = EngagementBattleTestScenario.Formation(s.BorderB, s.Red, menPerCompany: 50, companiesPerBattalion: 1);
        s.Engine.AddDivision(incomingRed);
        Assert.True(incomingRed.TryStartMovement(s.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));
        Assert.True(outgoingBlue1.ResumeMovement());

        s.Engine.Tick();

        Assert.Same(battle, Assert.Single(s.Engine.Engagements.ActiveEngagements));
        Assert.Same(battle, incomingRed.CurrentEngagement);
        Assert.Same(battle, outgoingBlue1.CurrentEngagement);
        Assert.Same(s.Province, incomingRed.CurrentProvince);
        Assert.Same(s.BorderB, incomingRed.EnteredFrom);
        Assert.Null(incomingRed.Transit);
        Assert.Same(s.Province, outgoingBlue1.CurrentProvince);
        Assert.Null(outgoingBlue1.EnteredFrom);
        Assert.Null(outgoingBlue1.Transit);

        var incomingUnit = Assert.Single(built.Battle.GetDivisionDeployments(incomingRed));
        var borderBCells = built.Layout.Grid.GetBorderCells(s.BorderB.Id).ToHashSet();
        Assert.Contains(built.Layout.GetCellIndex(incomingUnit.Sector), borderBCells);

        var outgoingUnit = Assert.Single(built.Battle.GetDivisionDeployments(outgoingBlue1));
        var facingRearSet = built.InitialZones!.FacingRearSectorIds.ToHashSet();
        Assert.Contains(
            built.Layout.Partition.GetSectorOfCell(built.Layout.GetCellIndex(outgoingUnit.Sector)).Id,
            facingRearSet);

        // Cas 1b : Contact dans la moitié appartenant à BorderB (libre : aucune division stationnée)
        // -> ouvre un MeetingEngagement indépendant sur BorderB.
        var blueNearBorderB = EngagementBattleTestScenario.Formation(s.Province, s.Blue, menPerCompany: 40, companiesPerBattalion: 1);
        Assert.True(blueNearBorderB.TryStartMovement(s.BorderB, new MovementPlan(DurationHours: 6, FuelPerHour: 0)));
        for (int h = 0; h < 5; h++)
            blueNearBorderB.AdvanceOneHour(); // progress = 5/6 vers BorderB -> côté BorderB (< 0,5 depuis BorderB)
        s.Engine.AddDivision(blueNearBorderB);

        var redFromBorderB = EngagementBattleTestScenario.Formation(s.BorderB, s.Red, menPerCompany: 40, companiesPerBattalion: 1);
        s.Engine.AddDivision(redFromBorderB);
        Assert.True(redFromBorderB.TryStartMovement(s.Province, new MovementPlan(DurationHours: 6, FuelPerHour: 0)));
        s.Engine.Tick();

        Assert.Equal(2, s.Engine.Engagements.ActiveEngagements.Count());
        Assert.True(s.Engine.Engagements.TryGetActiveBattlefieldEngagement(s.BorderB, out var borderBMeeting));
        Assert.Equal(EngagementType.MeetingEngagement, borderBMeeting!.Type);
        Assert.Same(s.BorderB, borderBMeeting.BattlefieldProvince);
        Assert.Same(borderBMeeting, redFromBorderB.CurrentEngagement);
        Assert.Same(borderBMeeting, blueNearBorderB.CurrentEngagement);

        // Cas 1c : Vérifier WasExtractedBeforeEnd lors d'un contact transit côté Province.
        var s2 = CreateThreeProvinceSetup();
        var extRed = EngagementBattleTestScenario.Formation(s2.BorderB, s2.Red, menPerCompany: 50, companiesPerBattalion: 1);
        var keepRed = EngagementBattleTestScenario.Formation(s2.BorderA, s2.Red, menPerCompany: 50, companiesPerBattalion: 1);
        var defBlue = EngagementBattleTestScenario.Formation(s2.Province, s2.Blue, menPerCompany: 80, companiesPerBattalion: 2);
        s2.Engine.AddDivision(extRed);
        s2.Engine.AddDivision(keepRed);
        s2.Engine.AddDivision(defBlue);
        Assert.True(keepRed.TryStartMovement(s2.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));
        s2.Engine.Tick(); // keepRed + defBlue ouvrent le ProvinceBattle ; extRed reste à BorderB.

        var b2 = Assert.Single(s2.Engine.Engagements.ActiveEngagements);
        Assert.Equal(EngagementType.ProvinceBattle, b2.Type);
        AttachPrepared(s2, b2);

        // Faire entrer extRed par BorderB puis l'extraire vers BorderB (WasExtractedBeforeEnd == true).
        Assert.True(extRed.TryStartMovement(s2.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));
        s2.Engine.Tick();
        Assert.Same(b2, extRed.CurrentEngagement);

        Assert.True(s2.Engine.Engagements.TryRequestDeparture(
            b2, extRed, s2.BorderB, new MovementPlan(DurationHours: 1, FuelPerHour: 0), s2.Engine.Divisions));
        s2.Engine.Tick();
        Assert.True(b2.WasExtractedBeforeEnd(extRed));
        Assert.Same(s2.BorderB, extRed.CurrentProvince);

        // Préparer outBlue déjà en transit sortant Province -> BorderB côté Province (1/6 depuis Province),
        // puis faire repartir extRed (BorderB -> Province) : elles se croisent à ~0,71 (côté Province).
        // outBlue rejoint b2, mais extRed n'est PAS réadmise et aucun 2e engagement n'est créé !
        var outBlue = EngagementBattleTestScenario.Formation(s2.Province, s2.Blue, menPerCompany: 40, companiesPerBattalion: 1);
        Assert.True(outBlue.TryStartMovement(s2.BorderB, new MovementPlan(DurationHours: 6, FuelPerHour: 0)));
        outBlue.AdvanceOneHour();
        s2.Engine.AddDivision(outBlue);

        Assert.True(extRed.TryStartMovement(s2.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));
        s2.Engine.Tick();

        Assert.Same(b2, Assert.Single(s2.Engine.Engagements.ActiveEngagements));
        Assert.Same(b2, outBlue.CurrentEngagement);
        Assert.Null(extRed.CurrentEngagement);
    }

    [Fact]
    public void SecondMeetingOnSameBattlefieldProvincePromotesAndMergesIntoSingleTacticalBattle()
    {
        var s = CreateThreeProvinceSetup();

        // Démarrer un MeetingEngagement tactique sur BorderA <-> Province strictement côté Province (0,25 depuis Province).
        var first = EngagementBattleTestScenario.Formation(s.BorderA, s.Red, menPerCompany: 80, companiesPerBattalion: 2);
        var second = EngagementBattleTestScenario.Formation(s.Province, s.Blue, menPerCompany: 80, companiesPerBattalion: 2);
        var battle = StartMeetingInProvince(s.Engine, s.BorderA, s.Province, first, second);
        var built = AttachPrepared(s, battle);

        // Placer un renfort vide en ReinforcementWait en transit sur l'ancien MeetingEngagement (BorderA -> Province).
        // Avec DurationHours: 4 et 2h déjà avancées (0,50 -> 0,75 sur le tick), il touche exactement le point 0,75.
        var waitingRed = EngagementBattleTestScenario.Formation(s.BorderA, s.Red, menPerCompany: 10, companiesPerBattalion: 1);
        EngagementBattleTestScenario.Empty(waitingRed.Battalions[0].Companies[0]);
        Assert.True(waitingRed.TryStartMovement(s.Province, new MovementPlan(DurationHours: 4, FuelPerHour: 0)));
        waitingRed.AdvanceOneHour();
        waitingRed.AdvanceOneHour();
        s.Engine.AddDivision(waitingRed);

        // Préparer une division Blue sortant de Province -> BorderB (progress = 1/6, côté Province).
        var blueOutToB = EngagementBattleTestScenario.Formation(s.Province, s.Blue, menPerCompany: 40, companiesPerBattalion: 1);
        s.Engine.AddDivision(blueOutToB);
        Assert.True(blueOutToB.TryStartMovement(s.BorderB, new MovementPlan(DurationHours: 6, FuelPerHour: 0)));

        s.Engine.Tick(); // waitingRed atteint 0,75 et passe en ReinforcementWait sur battle ; blueOutToB avance à 1/6.
        Assert.True(s.Engine.Engagements.IsWaitingForReinforcement(waitingRed));
        Assert.Equal(EngagementType.MeetingEngagement, battle.Type);
        Assert.True(s.Engine.Engagements.HasActiveMeetingOnRoute(s.BorderA, s.Province));
        Assert.True(s.Engine.Engagements.HasActiveMeetingOnRoute(s.Province, s.BorderA));

        // Maintenant une 2e paire (redFromB: BorderB -> Province et blueOutToB: Province -> BorderB)
        // se croise côté Province -> promotion de battle en ProvinceBattle et fusion dans la même TacticalBattle !
        var redFromB = EngagementBattleTestScenario.Formation(s.BorderB, s.Red, menPerCompany: 50, companiesPerBattalion: 1);
        s.Engine.AddDivision(redFromB);
        Assert.True(redFromB.TryStartMovement(s.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));

        s.Engine.Tick();

        Assert.Same(battle, Assert.Single(s.Engine.Engagements.ActiveEngagements));
        Assert.Equal(EngagementType.ProvinceBattle, battle.Type);
        Assert.Same(s.Province, battle.Province);
        Assert.Null(battle.ConnectionA);
        Assert.Null(battle.ConnectionB);
        Assert.Null(battle.ConnectionProgress);
        Assert.Null(battle.MeetingBorderNeighbor);
        Assert.False(s.Engine.Engagements.HasActiveMeetingOnRoute(s.BorderA, s.Province));
        Assert.False(s.Engine.Engagements.HasActiveMeetingOnRoute(s.Province, s.BorderA));

        // Les anciens participants du MeetingEngagement sont désormais stationnés dans Province.
        Assert.Same(s.Province, first.CurrentProvince);
        Assert.Same(s.BorderA, first.EnteredFrom);
        Assert.Null(first.Transit);
        Assert.Same(s.Province, second.CurrentProvince);
        Assert.Null(second.EnteredFrom);
        Assert.Null(second.Transit);

        // Les deux nouvelles divisions ont rejoint l'unique TacticalBattle (redFromB sur le bord BorderB).
        Assert.Same(battle, redFromB.CurrentEngagement);
        Assert.Same(battle, blueOutToB.CurrentEngagement);
        var redFromBUnit = Assert.Single(built.Battle.GetDivisionDeployments(redFromB));
        var borderBCells = built.Layout.Grid.GetBorderCells(s.BorderB.Id).ToHashSet();
        Assert.Contains(built.Layout.GetCellIndex(redFromBUnit.Sector), borderBCells);
        Assert.Single(built.Battle.GetDivisionDeployments(blueOutToB));

        // L'attente en transit sur l'ancien MeetingEngagement a été nettoyée : waitingRed n'est plus gelée à 0,75.
        Assert.False(s.Engine.Engagements.IsWaitingForReinforcement(waitingRed));

        // Une division traversant BorderA -> Province franchit l'ancien point de contact 0,75 sans être
        // interceptée par une entrée fantôme dans _activeMeetingEngagements.
        var lateRed = EngagementBattleTestScenario.Formation(s.BorderA, s.Red, menPerCompany: 40, companiesPerBattalion: 1);
        Assert.True(lateRed.TryStartMovement(s.Province, new MovementPlan(DurationHours: 4, FuelPerHour: 0)));
        lateRed.AdvanceOneHour();
        lateRed.AdvanceOneHour(); // 0,50 -> 0,75 sur le prochain tick (ne termine pas encore à 1,0)
        s.Engine.AddDivision(lateRed);

        s.Engine.Tick();

        // waitingRed a pu avancer de 0,75 à 1,0 et arriver dans Province (toujours vide -> attente provinciale).
        Assert.Same(s.Province, waitingRed.CurrentProvince);
        Assert.Null(waitingRed.Transit);
        // lateRed est à 0,75 sur BorderA -> Province, NON interceptée par l'ancien MeetingEngagement !
        Assert.Null(lateRed.CurrentEngagement);
        Assert.NotNull(lateRed.Transit);
        Assert.Equal(0.75, lateRed.Transit!.Progress, 3);

        // Clôturer la bataille promue (rompre le camp Bleu) : _activeBattlefieldEngagements doit être nettoyé.
        second.LoseOrganization(second.Organization);
        blueOutToB.LoseOrganization(blueOutToB.Organization);
        s.Engine.Tick();

        Assert.False(battle.IsActive);
        Assert.False(s.Engine.Engagements.TryGetActiveBattlefieldEngagement(s.Province, out _));

        // Une nouvelle bataille peut immédiatement s'ouvrir sur Province après la clôture.
        var freshBlue = EngagementBattleTestScenario.Formation(s.Province, s.Blue, menPerCompany: 50, companiesPerBattalion: 1);
        s.Engine.AddDivision(freshBlue);
        s.Engine.Tick();
        var nextBattle = Assert.Single(s.Engine.Engagements.ActiveEngagements);
        Assert.NotSame(battle, nextBattle);
        Assert.Equal(EngagementType.ProvinceBattle, nextBattle.Type);
        Assert.Same(s.Province, nextBattle.BattlefieldProvince);
    }

    [Fact]
    public void ProvinceArrivalOrGarrisonPromotesActiveMeetingOnSameBattlefieldProvince()
    {
        // Partie A : sur une grille provinciale réelle avec BorderA et BorderB,
        // une division neutre dans Province ne promeut PAS le MeetingEngagement,
        // tandis qu'une arrivée hostile depuis BorderB le promeut en ProvinceBattle et entre par BorderB.
        var s = CreateThreeProvinceSetup();
        var green = new Country(3, "Vert");

        var first = EngagementBattleTestScenario.Formation(s.BorderA, s.Red, menPerCompany: 80, companiesPerBattalion: 2);
        var second = EngagementBattleTestScenario.Formation(s.Province, s.Blue, menPerCompany: 80, companiesPerBattalion: 2);
        var battle = StartMeetingInProvince(s.Engine, s.BorderA, s.Province, first, second);
        var built = AttachPrepared(s, battle);

        // Division neutre stationnée dans Province : aucune promotion !
        var neutral = EngagementBattleTestScenario.Formation(s.Province, green, menPerCompany: 30, companiesPerBattalion: 1);
        s.Engine.AddDivision(neutral);
        s.Engine.Tick();

        Assert.Same(battle, Assert.Single(s.Engine.Engagements.ActiveEngagements));
        Assert.Equal(EngagementType.MeetingEngagement, battle.Type);
        Assert.Null(battle.Province);
        Assert.Null(neutral.CurrentEngagement);

        // Arrivée d'un renfort Rouge depuis BorderB -> promotion en ProvinceBattle, déploiement sur BorderB,
        // et pas de capture sauvage hors combat par ResolveProvinceControl.
        var arrivingRed = EngagementBattleTestScenario.Formation(s.BorderB, s.Red, menPerCompany: 50, companiesPerBattalion: 1);
        s.Engine.AddDivision(arrivingRed);
        Assert.True(arrivingRed.TryStartMovement(s.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));

        s.Engine.Tick();

        Assert.Same(battle, Assert.Single(s.Engine.Engagements.ActiveEngagements));
        Assert.Equal(EngagementType.ProvinceBattle, battle.Type);
        Assert.Same(s.Province, battle.Province);
        Assert.Same(battle, arrivingRed.CurrentEngagement);
        Assert.Same(s.Province, first.CurrentProvince);
        Assert.Same(s.Province, second.CurrentProvince);
        Assert.Null(first.Transit);
        Assert.Null(second.Transit);
        Assert.Same(s.Blue, s.Province.Controller);

        var arrivingUnit = Assert.Single(built.Battle.GetDivisionDeployments(arrivingRed));
        var borderBCells = built.Layout.Grid.GetBorderCells(s.BorderB.Id).ToHashSet();
        Assert.Contains(built.Layout.GetCellIndex(arrivingUnit.Sector), borderBCells);

        // Partie B : petite grille tactique où la jauge est déjà sur Rouge (>= 60 %) :
        // tant que c'est un MeetingEngagement, Province.Controller reste Bleu ;
        // dès qu'une garnison hostile dans Province promeut la rencontre en ProvinceBattle,
        // ApplyTacticalBattlefieldControl transfère immédiatement Province.Controller à Rouge.
        var engine2 = new SimulationEngine();
        var red2 = new Country(1, "Rouge");
        var blue2 = new Country(2, "Bleu");
        var prov2 = new Province(1, "Champ", TerrainType.Plains, blue2);
        var border2 = new Province(2, "Est", TerrainType.Plains, red2);
        var west2 = new Province(3, "Ouest", TerrainType.Plains, blue2);
        prov2.ConnectTo(border2);
        prov2.ConnectTo(west2);
        engine2.DeclareWar(red2, blue2);

        const int cols = 24, rows = 8;
        int cellCount = cols * rows;
        var redPool = new Queue<Company>(cellCount);
        var redDiv = new Division("Red", border2, fuel: 100, ammunition: 100, country: red2,
            composition: new DivisionComposition((1 + cellCount) * 10, 0, 0, 0));
        var mainBat = new Battalion(1, "R-B1", BattalionType.Infantry);
        mainBat.AddCompany(new Company(1, "R-1", CompanyType.Infantry, new CompanyComposition(10)));
        redDiv.AddBattalion(mainBat);
        var poolBat = new Battalion(2, "R-Pool", BattalionType.Infantry);
        for (int i = 0; i < cellCount; i++)
        {
            var c = new Company(i + 2, $"R-P{i}", CompanyType.Infantry, new CompanyComposition(10));
            poolBat.AddCompany(c);
            redPool.Enqueue(c);
        }
        redDiv.AddBattalion(poolBat);
        redDiv.EnableHierarchicalResources();
        foreach (var c in redPool) EngagementBattleTestScenario.Empty(c);

        var blueDiv = EngagementBattleTestScenario.Formation(prov2, blue2, menPerCompany: 20, companiesPerBattalion: 1);
        var m2 = StartMeetingInProvince(engine2, border2, prov2, redDiv, blueDiv);

        var descriptor = new ProvinceTerrainDescriptor(prov2.Id, 20261218, TerrainType.Plains,
            new[] { new ProvinceNeighborBorder(border2.Id, 90, 1), new ProvinceNeighborBorder(west2.Id, 270, 1) });
        var grid = new ProvinceHexGrid(descriptor, cols, rows);
        for (int cell = 0; cell < grid.CellCount; cell++) grid.SetTerrain(cell, TerrainType.Plains);
        grid.SetBorderCells(0, Enumerable.Range(0, rows).Select(r => r * cols + (cols - 1)).ToArray());
        grid.SetBorderCells(1, Enumerable.Range(0, rows).Select(r => r * cols).ToArray());
        var field = new ProvinceBattlefieldGrid(prov2, grid, GrandSectorPartition.Build(grid));

        Assert.True(EngagementBattleBuilder.TryBuild(field, m2, out var prep2, out _, engine2.Diplomacy));
        var built2 = engine2.Engagements.AttachPreparedTacticalBattle(prep2!, out var gauge2);

        // Placer Rouge sur >= 60 % des grands secteurs hors zone arrière Bleue (pour laisser de la place à garrisonBlue).
        foreach (var d in built2.Battle.Deployments) d.SetInTransit(true);
        var blueRearSet = built2.InitialZones!.FacingRearSectorIds.ToHashSet();
        int totalCells = built2.Layout.Partition.Sectors.Sum(gs => gs.Cells.Count);
        int takenByRed = 0;
        foreach (var gs in built2.Layout.Partition.Sectors)
        {
            if (blueRearSet.Contains(gs.Id))
                continue;
            foreach (int cell in gs.Cells)
            {
                var sec = built2.Layout.GetSector(cell);
                var c = redPool.Dequeue();
                c.Composition!.Manpower.Reinforce(10);
                var dep = built2.Battle.DeployCompany(c, sec, CompanyDeploymentRole.FrontLine);
                built2.Map.PlaceCompany(dep, built2.Map.GetSectorCenterPoint(sec), facingDegrees: 90, frontageMeters: 20);
                takenByRed++;
            }
            if (takenByRed * 10 >= totalCells * 7)
                break;
        }

        // Avant promotion : MeetingEngagement -> jauge sur Rouge, mais prov2.Controller reste Bleu !
        engine2.Tick();
        Assert.Equal(EngagementType.MeetingEngagement, m2.Type);
        Assert.Same(red2, gauge2.Controller);
        Assert.Same(blue2, prov2.Controller);

        // Une garnison Bleue dans prov2 promeut m2 en ProvinceBattle -> au tick suivant, la jauge transfère prov2.Controller à Rouge !
        var garrisonBlue = EngagementBattleTestScenario.Formation(prov2, blue2, menPerCompany: 20, companiesPerBattalion: 1);
        engine2.AddDivision(garrisonBlue);
        engine2.Tick();
        Assert.Equal(EngagementType.ProvinceBattle, m2.Type);
        Assert.Same(m2, garrisonBlue.CurrentEngagement);
        engine2.Tick();
        Assert.True(m2.IsActive);
        Assert.Same(red2, prov2.Controller);
    }

    [Fact]
    public void MeetingPromotionUpdatesFacingDivisionRetreatExitAndThirdPartyPairDoesNotDuplicateBattle()
    {
        // Partie A : sur un MeetingEngagement tactique, la division faisant face (Blue, Transit.Origin == Province)
        // entre en RetreatingToBorder vers Province ; pendant sa marche, un renfort Red dans Province promeut la
        // bataille en ProvinceBattle -> le QG Blue recalcule automatiquement sa sortie vers la voisine amie BlueRear.
        var engine = new SimulationEngine();
        var red = new Country(1, "Rouge");
        var blue = new Country(2, "Bleu");
        var province = new Province(1, "Champ", TerrainType.Plains, blue);
        var borderA = new Province(2, "Est", TerrainType.Plains, red);
        var blueRear = new Province(3, "Arriere-Bleu", TerrainType.Plains, blue);
        province.ConnectTo(borderA);
        province.ConnectTo(blueRear);

        var catalog = new ProvinceTerrainCatalog(20261218);
        catalog.SetBorders(province, new[]
        {
            new ProvinceNeighborBorder(borderA.Id, 90, 1),
            new ProvinceNeighborBorder(blueRear.Id, 270, 1)
        });
        catalog.SetBorders(borderA, new[] { new ProvinceNeighborBorder(province.Id, 270, 1) });
        catalog.SetBorders(blueRear, new[] { new ProvinceNeighborBorder(province.Id, 90, 1) });
        var cache = new ProvinceBattlefieldGridCache(catalog);

        engine.DeclareWar(red, blue);
        var first = EngagementBattleTestScenario.Formation(borderA, red, true, menPerCompany: 100, companiesPerBattalion: 4, withRegiment: true);
        var second = EngagementBattleTestScenario.Formation(province, blue, true, menPerCompany: 100, companiesPerBattalion: 4, withRegiment: true);
        var battle = StartMeetingInProvince(engine, borderA, province, first, second);

        var field = cache.GetOrGenerate(battle);
        Assert.True(EngagementBattleBuilder.TryBuild(field, battle, out var prep, out _, engine.Diplomacy));
        var built = engine.Engagements.AttachPreparedTacticalBattle(
            prep!, new TacticalReactionMovementProfile(metersPerHour: 10_000));
        var orch = OrchestratorOf(engine.Engagements, battle);

        var facingDiv = Assert.Single(built.InitialZones!.FacingDivisions);
        Assert.Same(second, facingDiv);
        var facingBat = facingDiv.Battalions[0];
        var frontCellBefore = built.Layout.Partition.GetSector(built.InitialZones.FacingFrontSectorIds[0]).Cells[0];
        var frontSectorBefore = built.Layout.GetSector(frontCellBefore);
        MoveReserveToFront(built, facingBat);
        ExhaustBattalionUntilCompleted(engine, built.Battle, orch, facingBat);

        // Avant que le rapport Completed n'atteigne le QG divisionnaire, replacer une compagnie de facingDiv
        // hors de sa zone arrière afin que la retraite vers Province prenne plusieurs heures (RetreatingToBorder).
        var facingUnit = built.Battle.GetBattalionDeployments(facingBat)[0];
        Relocate(built, facingUnit, frontSectorBefore);

        // Attendre que facingDiv passe en RetreatingToBorder (ciblant encore Province), puis promouvoir juste avant sortie !
        bool promoted = false;
        for (int i = 0; i < 6 && battle.IsActive; i++)
        {
            engine.Tick();
            if (!promoted
                && orch.GetDivisionRetreatStatus(facingDiv) == TacticalDivisionRetreatStatus.RetreatingToBorder)
            {
                Assert.Same(province, orch.GetDivisionExitDestination(facingDiv));
                var redGarrison = EngagementBattleTestScenario.Formation(province, red, menPerCompany: 40, companiesPerBattalion: 1);
                engine.AddDivision(redGarrison);
                promoted = true;
            }
        }

        Assert.True(promoted);
        // Laisser un tick pour que DetectProvinceEngagements promeuve battle, puis laisser facingDiv achever
        // sa marche arrière, détecter que Province n'est plus une sortie voisine et évacuer vers blueRear.
        for (int i = 0; i < 200 && battle.IsActive; i++)
            engine.Tick();

        Assert.Equal(EngagementType.ProvinceBattle, battle.Type);
        Assert.Same(province, battle.Province);
        Assert.False(battle.IsActive);
        Assert.Equal(TacticalDivisionRetreatStatus.Exited, orch.GetDivisionRetreatStatus(facingDiv));
        Assert.True(facingDiv.IsRetreating);
        Assert.Same(blueRear, facingDiv.Transit!.Destination);
        Assert.Same(red, battle.WinnerCountry);

        // Partie B : une paire de camps tiers indépendants (Vert vs Jaune, en guerre uniquement entre eux)
        // se croisant côté Province alors qu'un ProvinceBattle Rouge vs Bleu occupe Province
        // ne crée PAS de 2e engagement sur Province et n'est pas forcée dans le combat Rouge vs Bleu.
        var s3 = CreateThreeProvinceSetup();
        var green = new Country(3, "Vert");
        var yellow = new Country(4, "Jaune");
        s3.Engine.DeclareWar(green, yellow);

        var yellowOut = EngagementBattleTestScenario.Formation(s3.Province, yellow, menPerCompany: 30, companiesPerBattalion: 1);
        Assert.True(yellowOut.TryStartMovement(s3.BorderA, new MovementPlan(DurationHours: 6, FuelPerHour: 0)));
        yellowOut.AdvanceOneHour(); // progress = 1/6 depuis Province (côté Province)
        Assert.True(yellowOut.StopMovement());
        s3.Engine.AddDivision(yellowOut);

        var r3 = EngagementBattleTestScenario.Formation(s3.Province, s3.Red, menPerCompany: 50, companiesPerBattalion: 1);
        var b3 = EngagementBattleTestScenario.Formation(s3.Province, s3.Blue, menPerCompany: 50, companiesPerBattalion: 1);
        s3.Engine.AddDivision(r3);
        s3.Engine.AddDivision(b3);
        s3.Engine.Tick();

        var existingBattle = Assert.Single(s3.Engine.Engagements.ActiveEngagements);
        Assert.Equal(EngagementType.ProvinceBattle, existingBattle.Type);
        Assert.True(s3.Engine.Engagements.TryGetActiveBattlefieldEngagement(s3.Province, out var activeOwner));
        Assert.Same(existingBattle, activeOwner);

        var greenIn = EngagementBattleTestScenario.Formation(s3.BorderA, green, menPerCompany: 30, companiesPerBattalion: 1);
        s3.Engine.AddDivision(greenIn);
        Assert.True(greenIn.TryStartMovement(s3.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));
        Assert.True(yellowOut.ResumeMovement());

        s3.Engine.Tick();

        Assert.Same(existingBattle, Assert.Single(s3.Engine.Engagements.ActiveEngagements));
        Assert.Null(greenIn.CurrentEngagement);
        Assert.Null(yellowOut.CurrentEngagement);
    }
}
```

---

## Bloc 6 — Entrée à ajouter en fin de `Journaux_Dev.md`

```markdown
# COMMIT #
**Question n° 3 — Cohérence « une bataille = une province » (fusion et promotion sur `BattlefieldProvince`)**

Jusqu’ici, `EngagementSystem` n’indexait par province que les `ProvinceBattle`, laissant plusieurs `MeetingEngagement` (ou un `MeetingEngagement` et un `ProvinceBattle`) coexister sur la même `BattlefieldProvince` dans des champs tactiques aveugles l’un à l’autre. Cette itération impose au plus un engagement actif par province de champ de bataille en fusionnant les nouveaux contacts dans la bataille existante (avec promotion atomique en `ProvinceBattle`), tout en gardant l’index ouvert à un futur débordement inter-provinces.

### Règle et modifications

- **Index unique par province de champ de bataille ([EngagementSystem.cs](src/WoF.Simulation/Military/Combat/EngagementSystem.cs)).** `_activeProvinceEngagements` est remplacé par `_activeBattlefieldEngagements` (`Dictionary<Province, Engagement>` par référence), géré via `RegisterBattlefieldProvince`, `UnregisterBattlefieldProvinces` et `TryGetActiveBattlefieldEngagement` : chaque engagement (`ProvinceBattle` ou `MeetingEngagement`) y réserve sa `BattlefieldProvince`, tout en laissant la porte ouverte à ce qu’un futur engagement multi-provinces enregistre plusieurs provinces sur une même instance. `AttachTacticalBattle` vérifie en outre que l’engagement détient bien sa `BattlefieldProvince` dans cet index, et `HasActiveMeetingOnRoute` permet de contrôler l’absence de fuite dans `_activeMeetingEngagements`.
- **Bascule physique et promotion atomique ([Division.cs](src/WoF.Simulation/Military/Division.cs), [Engagement.cs](src/WoF.Simulation/Military/Combat/Engagement.cs)).** `Division.EnterProvinceFromTransit(Province)` transfère une division en transit sur une liaison incidente dans la province du champ (`CurrentProvince = province`, `EnteredFrom = ReferenceEquals(Transit.Origin, province) ? null : Transit.Origin`, `Transit = null`) sans perdre son engagement ni son état de retraite. `Engagement.PromoteToProvinceBattle()` bascule un `MeetingEngagement` actif en `ProvinceBattle` sur son `BattlefieldProvince` inchangé (`Type`, `Province`, et remise à `null` de `ConnectionA`, `ConnectionB`, `ConnectionProgress`, `MeetingBorderNeighbor`). `EngagementSystem.PromoteMeetingToProvinceBattle` retire l’ancienne rencontre des deux sens de `_activeMeetingEngagements`, appelle `PromoteToProvinceBattle`, bascule les participants actifs dans `BattlefieldProvince` et nettoie les `_reinforcementWaits` en transit associés pour éviter tout gel ; si une `TacticalBattle` est attachée, sa grille, ses déploiements, sa perception, ses communications et sa jauge continuent sans perte d’état (et `ApplyTacticalBattlefieldControl` s’active désormais sur `Province`).
- **Fusion dans `DetectNewTransitEngagements` et `DetectProvinceEngagements`.** Lorsqu’un croisement en transit tombe sur une `BattlefieldProvince` déjà occupée dans `_activeBattlefieldEngagements`, `TryMergeTransitPairIntoBattlefieldEngagement` ne crée pas de second engagement : si au moins une division éligible (non `WasExtractedBeforeEnd`) est hostile à un participant actif de la bataille existante, celle-ci est promue si c’était un `MeetingEngagement`, puis chaque division hostile éligible bascule dans la province et passe par `TryAdmitReinforcement` (`arrived: division.EnteredFrom is not null`, entrant donc par `GetBorderCells(Origin.Id)` ou en zone arrière). Dans `DetectProvinceEngagements`, si `_activeBattlefieldEngagements` contient déjà un `MeetingEngagement` sur `province`, la rencontre est promue en `ProvinceBattle` dès qu’au moins une division éligible dans `province` est hostile à un participant actif (puis admise via `AddReinforcementsToProvinceEngagement`), et reste intacte face à une division neutre.
- **Adaptation de test (`TacticalDivisionCommandTests.cs`).** `MeetingEngagementEncircledOriginFallsBackAndExitsWhenOriginReopens` place désormais le bloqueur dans `MeetingBorderNeighbor` (province arrière extérieure à `BattlefieldProvince`), car une division ennemie placée dans `BattlefieldProvince` rejoint et promeut désormais légitimement la bataille.

### Tests ajoutés et raison d’être

| Test | Raison d’être |
|---|---|
| `TransitContactOnProvinceSideJoinsActiveProvinceBattleWithoutCreatingSecondEngagement` | Prouver qu’un croisement en transit côté `Province` rejoint le `ProvinceBattle` tactique existant (entrée par `GetBorderCells(BorderB.Id)` pour l’arrivante, zone arrière pour la sortante) sans créer de 2e engagement, qu’un croisement côté `BorderB` libre ouvre normalement un `MeetingEngagement` indépendant, et que `WasExtractedBeforeEnd` reste respecté lors d’une absorption. |
| `SecondMeetingOnSameBattlefieldProvincePromotesAndMergesIntoSingleTacticalBattle` | Vérifier qu’une 2e rencontre tombant sur la même `BattlefieldProvince` promeut la 1re en `ProvinceBattle`, transfère les anciens participants dans `Province`, déploie les arrivants dans la même `TacticalBattle`, nettoie `_activeMeetingEngagements` (`HasActiveMeetingOnRoute`) ainsi que les `ReinforcementWait` en transit, et libère `_activeBattlefieldEngagements` à la clôture. |
| `ProvinceArrivalOrGarrisonPromotesActiveMeetingOnSameBattlefieldProvince` | Prouver qu’une division neutre dans `BattlefieldProvince` ne promeut pas un `MeetingEngagement`, tandis qu’une arrivée hostile depuis un autre bord ou une garnison hostile le promeut en `ProvinceBattle`, admet l’arrivante par son bord sans capture hors combat, et active le transfert de `Province.Controller` via la jauge. |
| `MeetingPromotionUpdatesFacingDivisionRetreatExitAndThirdPartyPairDoesNotDuplicateBattle` | Vérifier qu’une division faisant face déjà en `RetreatingToBorder` vers `BattlefieldProvince` redirige automatiquement sa retraite vers une voisine amie sûre après promotion, et qu’une paire de camps tiers indépendants ne crée pas de 2e engagement sur la même `BattlefieldProvince`. |
```

---

## Preuves de vérification des blocs avant saisie (18 décembre 2026)

Exécuté dans une copie isolée extraite de `d3c2d7f` (`scratch/wof_q3`), sous Debian WSL, SDK .NET `10.0.401` de `global.json`, restauration offline depuis le cache NuGet local :

- **Build Release initial** (`dotnet build PrototypeWoF.slnx -c Release --no-restore`) : **0 avertissement, 0 erreur**.
- **Tests ciblés** (`SingleProvinceBattleCoherenceTests` + `TacticalDivisionCommandTests`) : **12/12 réussis** (0 échec, 0 ignoré, 4 s).
- **Mutations jetables (une passe continue sur les 3 fichiers de production) :** **16/16 compilées, 16/16 détectées, 0 survivante, 0 échec de compilation**.
  - `M01_InvertEnteredFromInEnterProvinceFromTransit` (`Division.cs`) : **DETECTED**
  - `M02_SkipClearTransitInEnterProvinceFromTransit` (`Division.cs`) : **DETECTED**
  - `M03_SkipTypeUpdateInPromoteToProvinceBattle` (`Engagement.cs`) : **DETECTED**
  - `M04_SkipProvinceUpdateInPromoteToProvinceBattle` (`Engagement.cs`) : **DETECTED**
  - `M05_SkipClearMeetingPropsInPromoteToProvinceBattle` (`Engagement.cs`) : **DETECTED**
  - `M06_SkipBattlefieldLookupInDetectNewTransit` (`EngagementSystem.cs`) : **DETECTED**
  - `M07_PassArrivedFalseInAdmitTransitDivision` (`EngagementSystem.cs`) : **DETECTED**
  - `M08_SkipWasExtractedCheckInTryMergeTransit` (`EngagementSystem.cs`) : **DETECTED**
  - `M09_SkipPromoteInTryMergeTransit` (`EngagementSystem.cs`) : **DETECTED**
  - `M10_SkipRemoveMeetingFromRouteInPromote` (`EngagementSystem.cs`) : **DETECTED**
  - `M11_SkipParticipantTransitionInPromote` (`EngagementSystem.cs`) : **DETECTED**
  - `M12_SkipClearTransitWaitsInPromote` (`EngagementSystem.cs`) : **DETECTED**
  - `M13_SkipMeetingBranchInDetectProvince` (`EngagementSystem.cs`) : **DETECTED**
  - `M14_PromoteOnNeutralInDetectProvince` (`EngagementSystem.cs`) : **DETECTED**
  - `M15_FallThroughAfterMergeInDetectNewTransit` (`EngagementSystem.cs`) : **DETECTED**
  - `M16_SkipUnregisterBattlefieldProvince` (`EngagementSystem.cs`) : **DETECTED**
- **Build Release après restauration propre :** **0 avertissement, 0 erreur**.
- **Suite complète de la solution** (`dotnet test PrototypeWoF.slnx -c Release --no-build`) : **1 249/1 249 réussis**, 0 échec, 0 ignoré (17 s).
- **Non vérifié :** débordement effectif d’une bataille sur une province voisine (`CrossProvinceBattlefieldLayout`), guerre simultanée à 3–4 camps indépendants sur une même province, raccordement automatique à `SimulationEngine.Tick()` (3e.5a), rendu natif Windows / Avalonia.
