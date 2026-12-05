using System.Reflection;
using WoF.Simulation.Core;
using WoF.Simulation.Diplomacy;
using WoF.Simulation.Military.Combat;
using WoF.Simulation.Military.Combat.Losses;
using WoF.Simulation.Military.Combat.Tactical;
using WoF.Simulation.World;
using WoF.Simulation.World.Terrain;

namespace WoF.Simulation.Tests.Combat.Tactical;

public sealed class EngagementBattleAttachmentTests
{
    private static EngagementBattlePreparation Prepare(
        EngagementBattleTestScenario scenario, DiplomacySystem? deploymentDiplomacy = null)
    {
        Assert.True(EngagementBattleBuilder.TryBuild(
            scenario.Field, scenario.Battle, out var preparation, out _,
            deploymentDiplomacy ?? scenario.Diplomacy));
        return preparation;
    }

    private static T ReadField<T>(object instance, string name)
    {
        // Observer les dépendances et réglages privés des objets enregistrés.
        var field = instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(field);
        return Assert.IsType<T>(field.GetValue(instance));
    }

    private static EngagementSystem.TacticalHourlyRegistration RegisteredHour(
        EngagementSystem system, Engagement engagement)
    {
        Assert.True(system.TryGetHourlyRegistration(engagement, out var registration));
        return registration;
    }

    private static TacticalSectorOccupationControl RegisteredControl(
        EngagementSystem system, EngagementBattleBuildResult built)
    {
        var sectorControl = RegisteredHour(system, built.Battle.Engagement).SectorControl;
        Assert.True(sectorControl.HasValue);
        var (layout, control) = sectorControl.GetValueOrDefault();
        Assert.Same(built.Layout, layout);
        return control;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AttachedBattleCompletesCasualtyPhaseOnNextTick(bool meeting)
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(meeting: meeting, engine: engine);
        Assert.Equal(EngagementCombatMode.LegacyOperational, scenario.System.GetCombatMode(scenario.Battle));
        Assert.Equal(1L, engine.Clock.CurrentHour);

        var built = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));
        var control = RegisteredControl(scenario.System, built);

        Assert.Same(scenario.Battle, built.Battle.Engagement);
        Assert.Equal(EngagementCombatMode.Tactical, scenario.System.GetCombatMode(scenario.Battle));
        Assert.Equal(1L, engine.Clock.CurrentHour);
        Assert.Null(built.Battle.DirectFire.LastPhase);
        Assert.Null(built.Battle.DirectFire.LastCasualtyPhase);
        Assert.Equal(0, control.BattlefieldGauge.TotalWeight);

        // Passe par l'enregistrement du système et le chemin normal du tick.
        engine.Tick();

        Assert.Equal(2L, engine.Clock.CurrentHour);
        Assert.Equal(2L, built.Battle.DirectFire.LastPhase?.Hour);
        Assert.Equal(2L, built.Battle.DirectFire.LastCasualtyPhase?.Hour);
        Assert.Equal(built.Layout.CellIndices.Count, control.BattlefieldGauge.TotalWeight);
    }

    [Fact]
    public void StalePreparationDoesNotSwitchCombatMode()
    {
        var scenario = new EngagementBattleTestScenario(menPerCompany: 8);
        var preparation = Prepare(scenario);
        var company = scenario.First.Battalions[0].Companies[0];
        company.Composition!.Manpower.ApplyCasualties(new PersonnelCasualtyReport(1, 0, 0));

        Assert.Throws<InvalidOperationException>(
            () => scenario.System.AttachPreparedTacticalBattle(preparation));
        Assert.Equal(EngagementCombatMode.LegacyOperational, scenario.System.GetCombatMode(scenario.Battle));

        // Un nouvel essai peut réussir après un refus qui n'a rien enregistré.
        var fresh = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));
        Assert.Same(scenario.Battle, fresh.Battle.Engagement);
    }

    [Fact]
    public void PreparationFromAnotherSystemIsRejectedEvenWithSameEngagementId()
    {
        var owner = new EngagementBattleTestScenario();
        var foreign = new EngagementBattleTestScenario();
        Assert.Equal(owner.Battle.Id, foreign.Battle.Id);

        Assert.Throws<InvalidOperationException>(
            () => owner.System.AttachPreparedTacticalBattle(Prepare(foreign)));
        Assert.Equal(EngagementCombatMode.LegacyOperational, owner.System.GetCombatMode(owner.Battle));
        Assert.Equal(EngagementCombatMode.LegacyOperational, foreign.System.GetCombatMode(foreign.Battle));
    }

    [Fact]
    public void EngagementAlreadyProcessedByLegacyDoesNotSwitch()
    {
        var scenario = new EngagementBattleTestScenario(menPerCompany: 8);
        scenario.System.ProcessEngagements(2);
        Assert.True(scenario.Battle.IsActive);
        var preparation = Prepare(scenario);

        Assert.Throws<InvalidOperationException>(
            () => scenario.System.AttachPreparedTacticalBattle(preparation));
        Assert.Equal(EngagementCombatMode.LegacyOperational, scenario.System.GetCombatMode(scenario.Battle));
    }

    [Fact]
    public void SecondAttachmentKeepsFirstBattleAndRunsFirstOrchestrator()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine);
        var built = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));
        var firstOrchestrator = RegisteredHour(scenario.System, scenario.Battle).Orchestrator;
        var firstControl = RegisteredControl(scenario.System, built);
        Assert.Same(built.Battle, firstOrchestrator.Battle);
        Assert.Null(firstOrchestrator.LastResult);

        Assert.Throws<InvalidOperationException>(
            () => scenario.System.AttachPreparedTacticalBattle(Prepare(scenario)));

        // Une autre instance peut utiliser la même bataille. Le premier résultat doit être mis à jour.
        engine.Tick();
        Assert.Equal(2L, firstOrchestrator.LastResult?.Hour);
        Assert.Same(firstOrchestrator, RegisteredHour(scenario.System, scenario.Battle).Orchestrator);
        Assert.Same(firstControl, RegisteredControl(scenario.System, built));
        Assert.Equal(2L, built.Battle.DirectFire.LastCasualtyPhase?.Hour);
    }

    [Fact]
    public void OrchestratorUsesSystemDiplomacyAndBattleSeed()
    {
        // Une instance distincte peut avoir servi au calcul des placements.
        var scenario = new EngagementBattleTestScenario();
        var deploymentDiplomacy = new DiplomacySystem();
        deploymentDiplomacy.DeclareWar(scenario.Red, scenario.Blue);
        var built = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario, deploymentDiplomacy));
        var orchestrator = RegisteredHour(scenario.System, scenario.Battle).Orchestrator;
        var control = RegisteredControl(scenario.System, built);

        Assert.Same(scenario.Diplomacy, ReadField<DiplomacySystem>(orchestrator, "_diplomacy"));
        Assert.Same(scenario.Diplomacy, ReadField<DiplomacySystem>(control, "_diplomacy"));
        var settings = ReadField<TacticalHourlyCombatSettings>(orchestrator, "_settings");
        Assert.Equal(TacticalHourlyCombatSettings.CombatSeed(
            scenario.Field.Grid.Descriptor.ProvinceSeed, scenario.Battle.StartHour), settings.BaseSeed);
        Assert.Equal(500d, settings.Fire.MaxRangeMeters);
        Assert.NotNull(settings.BattalionReactions);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InvalidLayoutRejectsTickBeforeEitherBattleRuns(bool invalidateFirst)
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine);
        var first = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));

        // La voisine possède déjà le bord réciproque dans le catalogue du scénario.
        var red = EngagementBattleTestScenario.Formation(scenario.Border, scenario.Red);
        var blue = EngagementBattleTestScenario.Formation(scenario.Border, scenario.Blue);
        engine.AddDivision(red);
        engine.AddDivision(blue);
        long currentHour = engine.Clock.CurrentHour;
        scenario.System.DetectProvinceEngagements(new[] { red, blue }, currentHour);
        var secondEngagement = Assert.Single(scenario.System.ActiveEngagements,
            engagement => ReferenceEquals(engagement.BattlefieldProvince, scenario.Border));
        Assert.True(EngagementBattleBuilder.TryBuild(
            scenario.Cache.GetOrGenerate(secondEngagement), secondEngagement,
            out var preparation, out _, scenario.Diplomacy));
        var second = scenario.System.AttachPreparedTacticalBattle(preparation);

        // Invalider tour à tour l'un des deux champs sans toucher à son layout.
        AddUnmappedSector((invalidateFirst ? first : second).Layout);
        var error = Assert.Throws<InvalidOperationException>(() => engine.Tick());

        Assert.Equal("Layout must describe this entire battlefield.", error.Message);
        Assert.Equal(currentHour, engine.Clock.CurrentHour);
        foreach (var built in new[] { first, second })
        {
            Assert.Null(built.Battle.DirectFire.LastPhase);
            Assert.Null(built.Battle.DirectFire.LastCasualtyPhase);
            Assert.Equal(0, RegisteredControl(scenario.System, built).BattlefieldGauge.TotalWeight);
        }
    }

    [Fact]
    public void MovedCompanyCapturesNewSectorAndRetainsOldOne()
    {
        var engine = new SimulationEngine();
        // Une compagnie par pays, sans armes ni munitions dans la formation de test.
        var scenario = new EngagementBattleTestScenario(companiesPerBattalion: 1, engine: engine);
        var built = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));
        var control = RegisteredControl(scenario.System, built);
        var layout = built.Layout;
        var grid = layout.Grid;
        var red = Assert.Single(built.Battle.Deployments,
            deployment => ReferenceEquals(deployment.Company, scenario.First.Battalions[0].Companies[0]));
        var blue = Assert.Single(built.Battle.Deployments, deployment => !ReferenceEquals(deployment, red));
        var blueCell = grid.GetCoord(layout.GetCellIndex(blue.Sector));

        // Deux cases de bord éloignées de Bleu et l'une de l'autre. Leur ouverture
        // donne sur l'extérieur du champ et empêche une prise par encerclement.
        var borderCells = layout.CellIndices.Where(cell =>
            grid.GetCoord(cell).DistanceTo(blueCell) >= 3 &&
            Enumerable.Range(0, HexCoord.DirectionCount)
                .Any(direction => !layout.TryGetSector(grid.GetNeighborIndex(cell, direction), out _)));
        int cellA = borderCells.First();
        int cellB = borderCells.First(cell => grid.GetCoord(cell).DistanceTo(grid.GetCoord(cellA)) >= 3);
        var sectorA = layout.GetSector(cellA);
        var sectorB = layout.GetSector(cellB);
        Relocate(built, red, sectorA);
        var firstPresence = new TacticalSectorPresenceIndex(built.Battle, built.Map);
        Assert.Same(red, Assert.Single(firstPresence.GetCovering(sectorA)));
        Assert.Empty(firstPresence.GetCovering(sectorB));

        engine.Tick();

        Assert.Same(scenario.Red, control.GetController(sectorA));
        Assert.Same(scenario.Blue, control.GetController(sectorB));

        Relocate(built, red, sectorB);
        var newPresence = new TacticalSectorPresenceIndex(built.Battle, built.Map);
        Assert.Empty(newPresence.GetCovering(sectorA));
        Assert.Same(red, Assert.Single(newPresence.GetCovering(sectorB)));

        engine.Tick();

        Assert.Same(control, RegisteredControl(scenario.System, built));
        Assert.Same(scenario.Red, control.GetController(sectorA));
        Assert.Same(scenario.Red, control.GetController(sectorB));
        Assert.Same(scenario.Blue, scenario.Province.Controller);
    }

    [Fact]
    public void FailedCombatLeavesControlUnapplied()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine);
        var built = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));
        var control = RegisteredControl(scenario.System, built);
        long hour = engine.Clock.CurrentHour + 1;

        // Un doublon de suppression fait échouer le cycle après la phase des pertes.
        built.Battle.Suppression.ApplyHour(
            hour, Array.Empty<TacticalSuppressionThreat>(), new TacticalSuppressionProfile(10, 2, 10, 0.8));

        Assert.Throws<InvalidOperationException>(() => engine.Tick());
        Assert.Equal(hour, built.Battle.DirectFire.LastCasualtyPhase?.Hour);
        Assert.Equal(hour - 1, engine.Clock.CurrentHour);
        Assert.Equal(0, control.BattlefieldGauge.TotalWeight);
    }

    [Fact]
    public void ControlValidationIsReadOnlyAndRejectsInvalidHours()
    {
        var scenario = new EngagementBattleTestScenario();
        var built = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));
        var control = RegisteredControl(scenario.System, built);
        long hour = scenario.Battle.StartHour + 1;

        Assert.Throws<ArgumentOutOfRangeException>(
            () => control.ValidateCanApply(scenario.Battle.StartHour - 1, built.Layout));
        control.ValidateCanApply(hour, built.Layout);
        control.ValidateCanApply(hour, built.Layout);
        Assert.Equal(0, control.BattlefieldGauge.TotalWeight);

        control.ApplyHourlyControl(hour, built.Layout);
        Assert.Equal(built.Layout.CellIndices.Count, control.BattlefieldGauge.TotalWeight);
        Assert.Throws<InvalidOperationException>(() => control.ValidateCanApply(hour, built.Layout));
        Assert.Throws<InvalidOperationException>(() => control.ValidateCanApply(hour - 1, built.Layout));
    }

    [Fact]
    public void EndedEngagementTakesPriorityOverInvalidLayoutAndHour()
    {
        var scenario = new EngagementBattleTestScenario();
        var built = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));
        var control = RegisteredControl(scenario.System, built);
        Assert.True(scenario.Battle.End(winnerCountry: null, currentHour: scenario.Battle.StartHour));
        AddUnmappedSector(built.Layout);
        long hour = scenario.Battle.StartHour - 1;

        var validation = Assert.Throws<InvalidOperationException>(() => control.ValidateCanApply(hour, built.Layout));
        var application = Assert.Throws<InvalidOperationException>(() => control.ApplyHourlyControl(hour, built.Layout));

        Assert.Equal("Cannot update an ended battle.", validation.Message);
        Assert.Equal(validation.Message, application.Message);
        Assert.Equal(0, control.BattlefieldGauge.TotalWeight);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BattleWithoutControlStillCompletesTick(bool register)
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine);
        var built = EngagementBattleBuilder.BuildPrepared(Prepare(scenario));
        var orchestrator = new TacticalHourlyCombatOrchestrator(
            built.Battle, built.Map, new TacticalPerceptionState(built.Battle),
            built.Signatures, scenario.Diplomacy, TacticalHourlyCombatSettings.CreateDefault(0));
        scenario.System.AttachTacticalBattle(built.Battle);
        long hour = engine.Clock.CurrentHour + 1;
        if (register)
        {
            scenario.System.RegisterTacticalOrchestrator(orchestrator);
            var registration = RegisteredHour(scenario.System, scenario.Battle);
            Assert.Same(orchestrator, registration.Orchestrator);
            Assert.Null(registration.SectorControl);
        }
        else
        {
            Assert.False(scenario.System.TryGetHourlyRegistration(scenario.Battle, out _));
            orchestrator.Run(hour);
        }

        engine.Tick();

        Assert.Equal(hour, engine.Clock.CurrentHour);
        Assert.Equal(hour, orchestrator.LastResult?.Hour);
        Assert.Equal(hour, built.Battle.DirectFire.LastCasualtyPhase?.Hour);
    }

        [Fact]
    public void DeployedDivisionAtZeroPersonnelStillCompletesNextTick()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(menPerCompany: 8, engine: engine);
        var built = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));
        var battalion = scenario.First.Battalions[0];
        var orchestrator = RegisteredHour(scenario.System, scenario.Battle).Orchestrator;
        engine.Tick();
        long hour = engine.Clock.CurrentHour + 1;

        var deployments = built.Battle.GetBattalionDeployments(battalion).ToArray();
        Assert.Equal(battalion.Companies.Count, deployments.Length);
        foreach (var deployment in deployments)
        {
            // Les pertes sont appliquées ici par le test. Mettre aussi à jour l'exposition.
            double depth = built.Battle.PersonnelExposure.Get(deployment).ExposedDepthMeters;
            EngagementBattleTestScenario.Empty(deployment.Company);
            built.Battle.PersonnelExposure.Set(deployment, new TacticalPersonnelExposure(0, 0, 0, depth));
        }

        Assert.False(scenario.First.IsBroken);
        engine.Tick();

        Assert.Equal(hour, engine.Clock.CurrentHour);
        Assert.Equal(hour, built.Battle.DirectFire.LastCasualtyPhase?.Hour);
        Assert.All(deployments, deployment => Assert.True(built.Battle.ContainsDeployment(deployment)));
        var assessment = Assert.Single(orchestrator.LastBattalionAssessments,
            result => ReferenceEquals(result.Battalion, battalion));
        Assert.Equal(0, assessment.AvailablePersonnel);
        Assert.Equal(0d, assessment.CombatReadiness);
    }

    [Fact]
    public void UndeployedEmptyCompanyCountsAtReserveWeightOnFirstTick()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(
            menPerCompany: 8, companiesPerBattalion: 2, engine: engine);
        var battalion = scenario.First.Battalions[0];
        var empty = battalion.Companies[1];
        EngagementBattleTestScenario.Empty(empty);
        empty.Cohesion = 40;

        var built = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));
        var frontLine = Assert.Single(built.Battle.GetBattalionDeployments(battalion));
        Assert.Same(battalion.Companies[0], frontLine.Company);
        Assert.Equal(CompanyDeploymentRole.FrontLine, frontLine.Role);
        var orchestrator = RegisteredHour(scenario.System, scenario.Battle).Orchestrator;
        long hour = engine.Clock.CurrentHour + 1;

        engine.Tick();

        Assert.Equal(hour, engine.Clock.CurrentHour);
        Assert.Equal(hour, built.Battle.DirectFire.LastCasualtyPhase?.Hour);
        Assert.Same(frontLine, Assert.Single(built.Battle.GetBattalionDeployments(battalion)));
        var assessment = Assert.Single(orchestrator.LastBattalionAssessments,
            result => ReferenceEquals(result.Battalion, battalion));

        // Mêmes effectifs autorisés. La première ligne pèse 3 et la réserve 1.
        // Capacité : (3 × 100 + 1 × 0) / 4. Cohésion : (3 × 100 + 1 × 40) / 4.
        Assert.Equal(75d, assessment.CombatReadiness);
        Assert.Equal(85d, assessment.Cohesion);
        Assert.Equal(2, assessment.CompanyCount);
        Assert.Equal(16, assessment.AuthorizedPersonnel);
        Assert.Equal(8, assessment.AvailablePersonnel);
    }

    [Fact]
    public void ClosingBattleSkipsControlAndRemovesRegistration()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine);
        var built = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));
        engine.Tick();
        long lastCombatHour = engine.Clock.CurrentHour;

        scenario.First.LoseOrganization(scenario.First.Organization);
        Assert.True(scenario.First.IsBroken);
        // Une tentative de validation du contrôle échouerait avec ce layout.
        AddUnmappedSector(built.Layout);
        engine.Tick();

        Assert.Equal(lastCombatHour + 1, engine.Clock.CurrentHour);
        Assert.Equal(lastCombatHour, built.Battle.DirectFire.LastCasualtyPhase?.Hour);
        Assert.False(scenario.Battle.IsActive);
        Assert.Same(scenario.Battle, Assert.Single(scenario.System.EndedThisTick));
        Assert.False(scenario.System.TryGetHourlyRegistration(scenario.Battle, out _));
    }

    private static void AddUnmappedSector(ProvinceBattlefieldLayout layout)
    {
        int id = layout.Battlefield.Sectors.Max(sector => sector.Id) + 1;
        layout.Battlefield.AddSector(new BattleSector(id, "Sans case", TerrainType.Plains));
    }

    private static void Relocate(
        EngagementBattleBuildResult built, CompanyDeployment deployment, BattleSector destination)
    {
        deployment.ApplyMovementArrival(destination, deployment.Role, isInTransit: false);
        built.Map.RelocateCompany(deployment, destination, built.Layout.GetCellCenter(destination));
    }
}