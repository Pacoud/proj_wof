using System.Reflection;
using WoF.Simulation.Core;
using WoF.Simulation.Diplomacy;
using WoF.Simulation.Military;
using WoF.Simulation.Military.Combat;
using WoF.Simulation.Military.Combat.Losses;
using WoF.Simulation.Military.Combat.Tactical;
using WoF.Simulation.Military.Composition;
using WoF.Simulation.Military.Organization;
using WoF.Simulation.World;
using WoF.Simulation.World.Infrastructure;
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

        [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PreparedBattleEngagesItsBattalionReserveOnlyWhenEnabled(bool enableReserveMovement)
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine);
        var preparation = Prepare(scenario);
        var built = enableReserveMovement
            ? scenario.System.AttachPreparedTacticalBattle(
                preparation, new TacticalReactionMovementProfile(metersPerHour: 1_000_000))
            : scenario.System.AttachPreparedTacticalBattle(preparation);
        var battle = built.Battle;
        var orchestrator = RegisteredHour(scenario.System, scenario.Battle).Orchestrator;
        var battalion = scenario.First.Battalions[0];
        var deployments = battle.GetBattalionDeployments(battalion);
        var destination = deployments
            .Where(deployment => deployment.Role == CompanyDeploymentRole.FrontLine)
            .OrderBy(deployment => deployment.Company.Id)
            .First().Sector;
        var reserve = Assert.Single(deployments,
            deployment => deployment.Role == CompanyDeploymentRole.Reserve);
        var origin = reserve.Sector;
        var company = reserve.Company;
        int personnel = company.Composition!.Manpower.Current;
        Assert.NotSame(origin, destination);

        SetCriticalSector(battle, battalion, destination);


        engine.Tick();
        Assert.DoesNotContain(orchestrator.LastBattalionReactionPhase!.Requests,
            request => request.Type == TacticalBattalionReactionType.Reinforce);
        Assert.False(reserve.IsInTransit);

        engine.Tick();
        var request = Assert.Single(orchestrator.LastBattalionReactionPhase!.Requests,
            request => request.Type == TacticalBattalionReactionType.Reinforce);
        Assert.Same(battalion, request.Battalion);
        Assert.Same(destination, request.Sector);
        Assert.Same(reserve, Assert.Single(request.ReserveCandidates));
        Assert.Same(origin, reserve.Sector);
        Assert.Equal(CompanyDeploymentRole.Reserve, reserve.Role);

        if (!enableReserveMovement)
        {
            Assert.Null(orchestrator.ReactionExecution);
            Assert.Null(orchestrator.LastAutomaticReinforcementPhase);
            Assert.False(reserve.IsInTransit);
            return;
        }

        // L'approbation enregistre l'ordre sur le déploiement déjà présent.
        var phase = Assert.IsType<TacticalAutomaticReinforcementPhaseResult>(
            orchestrator.LastAutomaticReinforcementPhase);
        var decision = Assert.Single(phase.Decisions);
        Assert.Equal(TacticalAutomaticReinforcementStatus.Approved, decision.Status);
        Assert.Same(request, decision.Request);
        var order = Assert.IsType<TacticalSectorMovementOrder>(decision.Movement);
        Assert.Equal(request.Hour, order.IssuedHour);
        Assert.Equal(order.IssuedHour + 1, order.ArrivalHour);
        Assert.Same(reserve, order.Company);
        Assert.Same(origin, order.Origin);
        Assert.Same(destination, order.Destination);
        Assert.True(reserve.IsInTransit);

        // Au tick suivant, la compagnie conserve son identité et prend le rôle de première ligne.
        engine.Tick();
        var completion = Assert.Single(orchestrator.LastMovementPhase!.Completed);
        Assert.Same(order, completion.Order);
        Assert.Equal(TacticalMovementOutcome.Arrived, completion.Outcome);
        Assert.Same(reserve, battle.FindDeployment(company));
        Assert.Same(battalion, company.ParentBattalion);
        Assert.Same(destination, reserve.Sector);
        Assert.Equal(CompanyDeploymentRole.FrontLine, reserve.Role);
        Assert.False(reserve.IsInTransit);
        Assert.Equal(personnel, company.Composition!.Manpower.Current);
    }

    // Même situation initiale pour les trois configurations de mouvement.
    private static void SetCriticalSector(
        TacticalBattle battle, Battalion battalion, BattleSector sector)
    {
        battle.BattalionAssessments.SetPrioritySector(battalion, sector);
        foreach (var deployment in battle.GetBattalionDeployments(battalion))
        {
            if (ReferenceEquals(deployment.Sector, sector)
                && deployment.Role == CompanyDeploymentRole.FrontLine)
            {
                deployment.Company.Cohesion = 0;
            }
        }
    }

    [Fact]
    public void PreparedBattleMovesReserveOnlyOnReceivedOrder()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine, withRegiment: true);
        // Une liaison par heure pour observer chaque passage de case.
        var profile = new TacticalReactionMovementProfile(ProvinceHexGrid.SpacingMeters);
        var built = scenario.System.AttachPreparedTacticalBattle(
            Prepare(scenario), profile, allowAutomaticReinforcements: false);
        var battle = built.Battle;
        var orchestrator = RegisteredHour(scenario.System, scenario.Battle).Orchestrator;
        var battalion = scenario.First.Battalions[0];
        var regiment = Assert.Single(scenario.First.Regiments);
        var deployments = battle.GetBattalionDeployments(battalion);
        var reserve = Assert.Single(deployments, d => d.Role == CompanyDeploymentRole.Reserve);
        var company = reserve.Company;
        var origin = reserve.Sector;
        var departure = built.Map.GetPosition(reserve)!.Point;
        var priority = deployments.Where(d => d.Role == CompanyDeploymentRole.FrontLine)
            .OrderBy(d => d.Company.Id).First().Sector;
        SetCriticalSector(battle, battalion, priority);

        // Le scénario désigne une autre case, voisine du secteur prioritaire.
        var destination = battle.Battlefield.GetNeighbors(priority)
            .OrderBy(built.Layout.GetCellIndex)
            .First(sector => deployments.All(d => !ReferenceEquals(d.Sector, sector)));
        using var network = new TacticalCommunicationNetwork(battle);
        var middle = network.ForRegiment(regiment);
        network.AddDirectedLink(network.ForDivision(scenario.First), middle,
            TacticalCommunicationMedium.Courier, delayMinutes: 7);
        network.AddDirectedLink(middle, network.ForBattalion(battalion),
            TacticalCommunicationMedium.Courier, delayMinutes: 11);
        var relay = new TacticalRegimentalOrderRelay(new TacticalMessageRouter(network));
        var order = new TacticalRegimentalOrder(scenario.First, regiment, battalion, destination);

        engine.Tick(); // H2
        Assert.True(relay.Issue(order, engine.Clock.CurrentHour * 60));
        engine.Tick(); // H3, la demande existe avant le traitement de la réception.
        var request = Assert.Single(orchestrator.LastBattalionReactionPhase!.Requests,
            r => r.Type == TacticalBattalionReactionType.Reinforce);
        Assert.Same(priority, request.Sector);
        Assert.Same(reserve, Assert.Single(request.ReserveCandidates));
        Assert.Null(orchestrator.LastAutomaticReinforcementPhase);
        var execution = Assert.IsType<TacticalReactionExecutionState>(orchestrator.ReactionExecution);
        Assert.Empty(execution.PendingMovements);
        Assert.False(reserve.IsInTransit);

        var result = Assert.IsType<TacticalReceivedAdvanceResult>(
            relay.ProcessNextAdvance(orchestrator, battalion, reserve));
        Assert.True(result.Accepted);
        Assert.Same(order, result.Receipt.Order);
        Assert.Equal(138L, result.Receipt.BattalionReceivedMinute);
        var movement = Assert.Single(execution.PendingMovements);
        Assert.Same(reserve, movement.Company);
        Assert.Same(destination, movement.Destination);
        Assert.Null(movement.Reason);
        Assert.Equal(3L, movement.IssuedHour);
        Assert.True(reserve.IsInTransit);
        Assert.Equal(departure, built.Map.GetPosition(reserve)!.Point);
        Assert.Same(origin, movement.Route[0]);
        Assert.Same(destination, movement.Route[^1]);
        Assert.True(movement.Route.Count > 2);

        // Le moteur parcourt les liaisons de la carte, sans déplacer la compagnie à la main.
        for (int i = 1; i < movement.Route.Count; i++)
        {
            var next = movement.Route[i];
            Assert.True(battle.Battlefield.TryGetConnection(reserve.Sector, next, out _));
            engine.Tick();
            Assert.Same(next, reserve.Sector);
            Assert.Equal(built.Layout.GetCellCenter(next), built.Map.GetPosition(reserve)!.Point);
            Assert.Equal(i < movement.Route.Count - 1, reserve.IsInTransit);
        }

        var completion = Assert.Single(orchestrator.LastMovementPhase!.Completed);
        Assert.Same(movement, completion.Order);
        Assert.Equal(TacticalMovementOutcome.Arrived, completion.Outcome);
        Assert.Same(reserve, battle.FindDeployment(company));
        Assert.Same(battalion, company.ParentBattalion);
        Assert.Equal(CompanyDeploymentRole.Reserve, reserve.Role);
        Assert.Empty(execution.PendingMovements);
    }


    [Fact]
    public void AdvancePlaytestTracksTheActualCompanyUntilArrival()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine, withRegiment: true);
        var battalion = scenario.First.Battalions[0];
        using var demo = new TacticalAdvancePlaytest(engine, Prepare(scenario), battalion);
        var built = RegisteredHour(scenario.System, scenario.Battle).PreparedBattle!;
        var reserve = Assert.Single(built.Battle.GetBattalionDeployments(battalion),
            d => d.Role == CompanyDeploymentRole.Reserve);
        var initial = demo.Tracking;
        Assert.Equal(AdvanceStage.Waiting, initial.Stage);
        Assert.Equal(built.Map.GetPosition(reserve)!.Point, initial.Origin);

        demo.Advance(); // H2
        Assert.Equal(120L, demo.Tracking.SentMinute);
        Assert.Equal(AdvanceStage.Sent, demo.Tracking.Stage);
        Assert.Null(demo.Tracking.BattalionMinute);
        Assert.Empty(demo.Tracking.Route);

        demo.Advance(); // H3
        var issued = demo.Tracking;
        Assert.Equal(127L, issued.RegimentMinute);
        Assert.Equal(138L, issued.BattalionMinute);
        Assert.Equal(3L, issued.IssuedHour);
        Assert.Null(issued.FirstMoveHour);
        Assert.Equal(initial.Origin, issued.Position);
        Assert.True(issued.Route.Count > 2);
        Assert.Equal(issued.Destination, issued.Route[^1]);

        // Un instantané à chaque tick, comparé directement au déploiement.
        for (int i = 1; i < issued.Route.Count; i++)
        {
            demo.Advance();
            var view = demo.Tracking;
            Assert.Equal(4L, view.FirstMoveHour);
            Assert.Equal(i, view.Reached);
            Assert.Equal(built.Map.GetPosition(reserve)!.Point, view.Position);
            Assert.Equal(view.Position, view.Route[i]);
            Assert.Equal(reserve.Sector.Name, view.Sector);
            Assert.Equal(reserve.IsInTransit, view.Stage == AdvanceStage.Moving);
        }

        Assert.Equal(AdvanceStage.Arrived, demo.Tracking.Stage);
        Assert.Equal(demo.Hour, demo.Tracking.ArrivalHour);
        var arrival = demo.Tracking;
        demo.Advance();
        Assert.Equal(arrival, demo.Tracking);
        Assert.Equal(0, issued.Reached);
        Assert.Equal(AdvanceStage.Waiting, initial.Stage);
        Assert.Null(initial.SentMinute);
    }

    [Fact]
    public void AdvancePlaytestDoesNotDrawARouteForARefusedOrder()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine, withRegiment: true);
        var battalion = scenario.First.Battalions[0];
        using var demo = new TacticalAdvancePlaytest(engine, Prepare(scenario), battalion);
        var built = RegisteredHour(scenario.System, scenario.Battle).PreparedBattle!;
        demo.Advance();
        Assert.Single(built.Battle.GetBattalionDeployments(battalion),
            d => d.Role == CompanyDeploymentRole.Reserve).SetRouted(true);
        demo.Advance();
        Assert.Equal(138L, demo.Tracking.BattalionMinute);
        Assert.Equal(AdvanceStage.Refused, demo.Tracking.Stage);
        Assert.Null(demo.Tracking.IssuedHour);
        Assert.Empty(demo.Tracking.Route);
        Assert.Equal(demo.Tracking.Origin, demo.Tracking.Position);
    }

    [Fact]
    public void AdvancePlaytestDistinguishesAStoppedCompanyFromArrival()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine, withRegiment: true);
        var battalion = scenario.First.Battalions[0];
        using var demo = new TacticalAdvancePlaytest(engine, Prepare(scenario), battalion);
        var built = RegisteredHour(scenario.System, scenario.Battle).PreparedBattle!;
        demo.Advance(); // H2
        demo.Advance(); // H3
        demo.Advance(); // H4
        var reserve = Assert.Single(built.Battle.GetBattalionDeployments(battalion),
            d => d.Role == CompanyDeploymentRole.Reserve);
        Assert.True(reserve.IsInTransit);
        // L'indisponibilité touche l'effectif physique et sa répartition tactique.
        double depth = built.Battle.PersonnelExposure.Get(reserve).ExposedDepthMeters;
        EngagementBattleTestScenario.Empty(reserve.Company);
        built.Battle.PersonnelExposure.Set(reserve, new TacticalPersonnelExposure(0, 0, 0, depth));
        demo.Advance();
        Assert.Equal(AdvanceStage.Interrupted, demo.Tracking.Stage);
        Assert.Null(demo.Tracking.ArrivalHour);
        Assert.Equal(built.Map.GetPosition(reserve)!.Point, demo.Tracking.Position);
        Assert.NotEqual(demo.Tracking.Destination, demo.Tracking.Position);
    }
        [Fact]
    public void AdvancePlaytestTerrainFollowsTheSlopeBetweenRoutePoints()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine, withRegiment: true);
        using var demo = new TacticalAdvancePlaytest(engine, Prepare(scenario), scenario.First.Battalions[0]);
        var grid = scenario.Field.Grid;
        var terrain = demo.Terrain;
        demo.Advance(); // H2
        demo.Advance(); // H3, trajet enregistré
        var route = demo.Tracking.Route;
        Assert.True(route.Count > 1);

        // Au quart de la liaison, le relief a déjà changé sur une pente.
        bool slope = false;
        for (int i = 1; i < route.Count; i++)
        {
            var a = route[i - 1];
            var b = route[i];
            double x = a.XMeters + (b.XMeters - a.XMeters) / 4;
            double y = a.YMeters + (b.YMeters - a.YMeters) / 4;
            Assert.True(grid.TryGetGroundElevation(x, y, out double expected));
            var sample = terrain.Sample(x, y);
            Assert.True(sample.HasValue);
            Assert.Equal(expected, sample.Value.ElevationMeters, 6);
            slope |= Math.Abs(expected - a.GroundElevationMeters) > 0.01;
        }
        Assert.True(slope);
    }

    [Fact]
    public void AdvancePlaytestTerrainDistinguishesWoodsFromOpenGround()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine, withRegiment: true);
        using var demo = new TacticalAdvancePlaytest(engine, Prepare(scenario), scenario.First.Battalions[0]);
        var grid = scenario.Field.Grid;
        bool Wood(int cell) => (grid.GetFeatures(cell) & TerrainCellFeature.Woods) != 0;

        // Choisir la lisière la plus proche du départ, avec terrain ouvert à l'est.
        var start = demo.Tracking.Origin;
        var (forest, open) = Enumerable.Range(0, grid.CellCount)
            .Where(Wood)
            .Select(c => (Wooded: c, East: grid.GetNeighborIndex(c, 0)))
            .Where(pair => pair.East >= 0 && !Wood(pair.East))
            .MinBy(pair => Math.Pow(grid.GetCenterXMeters(pair.Wooded) - start.XMeters, 2)
                         + Math.Pow(grid.GetCenterYMeters(pair.Wooded) - start.YMeters, 2));

        bool? Shown(int cell) => demo.Terrain.Sample(
            grid.GetCenterXMeters(cell), grid.GetCenterYMeters(cell))?.Woods;
        Assert.True(Shown(forest));
        Assert.False(Shown(open));
    }

    [Fact]
    public void AdvancePlaytestTerrainStopsAtTheProvinceEdge()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine, withRegiment: true);
        using var demo = new TacticalAdvancePlaytest(engine, Prepare(scenario), scenario.First.Battalions[0]);
        var grid = scenario.Field.Grid;
        var start = demo.Tracking.Origin;
        Assert.True(grid.TryGetCellAt(start.XMeters, start.YMeters, out int cell));
        int last = grid.GetRow(cell) * grid.Columns + grid.Columns - 1;
        double x = grid.GetCenterXMeters(last), y = grid.GetCenterYMeters(last);
        double outside = x + 0.75 * ProvinceHexGrid.SpacingMeters;

        // À 150 m du dernier centre, le sol est encore interpolable, la case n'existe plus.
        Assert.NotNull(demo.Terrain.Sample(x, y));
        Assert.False(grid.TryGetCellAt(outside, y, out _));
        Assert.True(grid.TryGetGroundElevation(outside, y, out _));
        Assert.Null(demo.Terrain.Sample(outside, y));
    }

        [Fact]
    public void AdvancePlaytestOverviewKeepsBothDivisionsWithRepeatedCompanyIds()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine, withRegiment: true);
        var battalion = scenario.First.Battalions[0];
        using var demo = new TacticalAdvancePlaytest(engine, Prepare(scenario), battalion);
        var built = RegisteredHour(scenario.System, scenario.Battle).PreparedBattle!;
        var deployments = built.Battle.Deployments;
        var reserve = Assert.Single(built.Battle.GetBattalionDeployments(battalion),
            d => d.Role == CompanyDeploymentRole.Reserve);
        var view = demo.CaptureOverview();

        // Les deux divisions possèdent une compagnie avec le numéro de la réserve.
        Assert.Contains(deployments, d => d.Company.Id == reserve.Company.Id
            && ReferenceEquals(d.Company.ParentBattalion!.ParentDivision, scenario.Second));
        Assert.Equal(deployments.Count, view.Markers.Count);
        Assert.Single(view.Markers, m => m.IsTracked);
        for (int i = 0; i < deployments.Count; i++)
        {
            var d = deployments[i];
            var marker = view.Markers[i];
            Assert.Equal(built.Map.GetPosition(d)!.Point, marker.Position);
            Assert.Equal(ReferenceEquals(d, reserve), marker.IsTracked);
            Assert.Equal(ReferenceEquals(d.Company.ParentBattalion!.ParentDivision, scenario.First),
                marker.SameDivision);
        }
    }

    [Fact]
    public void AdvancePlaytestOverviewReadsThePointBetweenSectors()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine, withRegiment: true);
        var battalion = scenario.First.Battalions[0];
        using var demo = new TacticalAdvancePlaytest(engine, Prepare(scenario), battalion);
        var built = RegisteredHour(scenario.System, scenario.Battle).PreparedBattle!;
        var reserve = Assert.Single(built.Battle.GetBattalionDeployments(battalion),
            d => d.Role == CompanyDeploymentRole.Reserve);
        demo.Advance(); // H2
        demo.Advance(); // H3, ordre accepté
        Assert.True(reserve.IsInTransit);

        // Placer la compagnie à mi-liaison pour la seule lecture de la carte.
        var a = demo.Tracking.Route[0];
        var b = demo.Tracking.Route[1];
        var point = built.Map.GetGroundPoint(reserve.Sector,
            (a.XMeters + b.XMeters) / 2, (a.YMeters + b.YMeters) / 2);
        built.Map.MoveCompanyAlongConnection(reserve, point);
        Assert.NotEqual(demo.Tracking.Position, point);
        Assert.Equal(point, Assert.Single(demo.CaptureOverview().Markers, m => m.IsTracked).Position);
    }

    [Fact]
    public void AdvancePlaytestOverviewMovesOnlyTheTrackedCompanyAndKeepsThePreviousView()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine, withRegiment: true);
        using var demo = new TacticalAdvancePlaytest(engine, Prepare(scenario), scenario.First.Battalions[0]);
        demo.Advance(); // H2
        demo.Advance(); // H3
        var before = demo.CaptureOverview();
        var frozen = before.Markers.ToArray();

        demo.Advance(); // H4, premier déplacement réel
        var after = demo.CaptureOverview();
        Assert.Equal(frozen, before.Markers.ToArray());
        var previous = Assert.Single(before.Markers, m => m.IsTracked);
        var current = Assert.Single(after.Markers, m => m.IsTracked);
        Assert.NotEqual(previous.Position, current.Position);
        Assert.Equal(demo.Tracking.Position, current.Position);
        Assert.Equal(frozen.Where(m => !m.IsTracked), after.Markers.Where(m => !m.IsTracked));
    }

        // Observations des objets physiques de la démo, sans les exposer à Avalonia.
    private static EngagementBattleBuildResult BuiltFor(TacticalAdvancePlaytest demo) =>
        ReadField<EngagementBattleBuildResult>(demo, "_built");

    private static Battalion AzureOne(TacticalAdvancePlaytest demo) =>
        ReadField<CompanyDeployment>(demo, "_company").Company.ParentBattalion!;

    private static EncounterBattalion RowForAzure(TacticalAdvancePlaytest demo) =>
        Assert.Single(demo.Battalions, b => b.Azure && b.Name == AzureOne(demo).Name);

    private static void Until(TacticalAdvancePlaytest demo, Func<bool> reached, int limit = 40)
    {
        for (int i = 0; i < limit && !reached() && demo.IsActive; i++) demo.Advance();
        Assert.True(reached(), $"Condition non atteinte à H{demo.Hour}.");
    }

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

    [Fact]
    public void EncounterControlKeepsOneAdvanceAndNoMission()
    {
        using var demo = TacticalPlaytestFactory.CreateProvincePlaytest(false, weakened: true);
        Until(demo, () => demo.Tracking.Stage == AdvanceStage.Arrived);
        Assert.False(demo.Weakened);
        Assert.False(demo.TryRetreatAzure());
        Assert.Empty(demo.Battalions);
        var hour = ReadField<TacticalHourlyCombatOrchestrator>(demo, "_orchestrator");
        Assert.Null(hour.LastAutomaticReinforcementPhase);
        Assert.All(hour.LastBattalionAssessments, a => Assert.Null(a.PrioritySector));
        var units = hour.Battle.GetBattalionDeployments(AzureOne(demo));
        var other = units.First(d => d.Role == CompanyDeploymentRole.FrontLine);
        var destination = units.Single(d => d.Role == CompanyDeploymentRole.Reserve).Sector;
        Assert.NotSame(other.Sector, destination);
        Assert.False(hour.TryOrderAdvance(AzureOne(demo), other, destination, demo.Hour));
    }

        [Fact]
    public void EncounterOneExhaustedCompanyDoesNotBreakTheBattalion()
    {
        using var demo = TacticalPlaytestFactory.CreateProvincePlaytest(true, weakened: true);
        var initial = RowForAzure(demo);
        Assert.Equal(0d, initial.Companies.Single(c => c.Role == CompanyDeploymentRole.Reserve).Cohesion);
        Assert.Equal(75d, initial.Readiness);
        demo.Advance();
        Assert.Equal("Tient", RowForAzure(demo).State);
        Assert.True(RowForAzure(demo).Cohesion > 0);
        Assert.All(BuiltFor(demo).Battle.Deployments, d => Assert.False(d.IsRouted));
    }

    [Fact]
    public void EncounterEffectiveReservePreventsWithdrawal()
    {
        using var demo = TacticalPlaytestFactory.CreateProvincePlaytest(true);
        var unit = ReadField<CompanyDeployment>(demo, "_company");
        Until(demo, () => RowForAzure(demo).Action == "Réserve engagée");
        var hour = ReadField<TacticalHourlyCombatOrchestrator>(demo, "_orchestrator");
        var order = Assert.Single(hour.ReactionExecution!.PendingMovements,
            m => ReferenceEquals(m.Company, unit));
        Assert.Equal(TacticalBattalionReactionType.Reinforce, order.Reason);
        Assert.Same(unit.Company.ParentBattalion, AzureOne(demo));
        Assert.Equal(AdvanceStage.Arrived, demo.Tracking.Stage);
        var originalArrival = demo.Tracking.ArrivalHour;
        Until(demo, () => RowForAzure(demo).Action == "Réserve arrivée");
        Assert.Same(order.Destination, unit.Sector);
        Assert.Equal(CompanyDeploymentRole.FrontLine, unit.Role);
        for (int i = 0; i < 5; i++)
        {
            demo.Advance();
            Assert.True(RowForAzure(demo).Readiness >= 30);
            Assert.NotNull(RowForAzure(demo).Priority);
            Assert.Equal(originalArrival, demo.Tracking.ArrivalHour);
            Assert.Equal(BuiltFor(demo).Map.GetPosition(unit)!.Point, demo.Tracking.Position);
        }
    }

    [Fact]
    public void EncounterWaitsForReinforcementAndTwoFurtherHours()
    {
        using var demo = TacticalPlaytestFactory.CreateProvincePlaytest(true, weakened: true);
        var built = BuiltFor(demo);
        var battalion = AzureOne(demo);
        var units = built.Battle.GetBattalionDeployments(battalion);
        Until(demo, () => RowForAzure(demo).Action == "Réserve engagée");
        Assert.Contains(demo.Events, e => e.EndsWith("Réserve demandée"));
        Assert.Single(units, d => d.IsInTransit);
        Until(demo, () => RowForAzure(demo).Action == "Réserve arrivée");
        long arrival = demo.Hour;
        demo.Advance();
        Assert.True(RowForAzure(demo).Readiness < 30);
        Assert.NotNull(RowForAzure(demo).Priority);
        Assert.DoesNotContain(units, d => d.IsInTransit);
        demo.Advance();
        Assert.Equal(arrival + 2, demo.Hour);
        Assert.Equal("En repli", RowForAzure(demo).State);
        Assert.Null(RowForAzure(demo).Priority);
        Assert.All(units, d => Assert.True(d.IsInTransit));
        Assert.All(RowForAzure(demo).Companies, c => Assert.NotNull(c.Destination));

        Until(demo, () => RowForAzure(demo).State == "À l’arrière");
        var zones = built.InitialZones!;
        var rear = zones.EnteringDivisions.Contains(battalion.ParentDivision!)
            ? zones.EnteringRearSectorIds : zones.FacingRearSectorIds;
        Assert.Equal(units.Count, units.Select(d => d.Sector).Distinct().Count());
        foreach (var d in units)
        {
            Assert.Same(battalion, d.Company.ParentBattalion);
            Assert.Same(d, built.Battle.FindDeployment(d.Company));
            Assert.False(d.IsInTransit);
            Assert.Equal(CompanyDeploymentRole.Reserve, d.Role);
            int cell = built.Layout.GetCellIndex(d.Sector);
            Assert.Contains(built.Layout.Partition.GetSectorOfCell(cell).Id, rear);
            Assert.Equal(built.Layout.GetCellCenter(d.Sector), built.Map.GetPosition(d)!.Point);
        }
        demo.Advance();
        Assert.True(demo.IsActive);
        Assert.Null(built.Battle.BattalionReactions.LastPhase!.Battalions
            .Single(r => ReferenceEquals(r.Battalion, battalion)).Sector);
        Assert.Single(demo.Events, e => e.EndsWith("Décrochage terminé"));
    }
        [Fact]
    public void EncounterRecoveryInterruptsTheTwoCriticalHours()
    {
        using var demo = TacticalPlaytestFactory.CreateProvincePlaytest(true, weakened: true);
        Until(demo, () => RowForAzure(demo).Action == "Réserve arrivée");
        demo.Advance();
        Assert.True(RowForAzure(demo).Readiness < 30);
        var units = BuiltFor(demo).Battle.GetBattalionDeployments(AzureOne(demo));
        foreach (var unit in units) unit.Company.Cohesion = 60;
        demo.Advance();
        Assert.True(RowForAzure(demo).Readiness >= 30);
        // Une seule nouvelle heure critique ne suffit pas.
        foreach (var unit in units) unit.Company.Cohesion = 0;
        demo.Advance();
        Assert.NotNull(RowForAzure(demo).Priority);
        demo.Advance();
        Assert.Equal("En repli", RowForAzure(demo).State);
    }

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
        [Fact]
    public void EncounterInvalidLastDestinationStartsNobody()
    {
        using var demo = TacticalPlaytestFactory.CreateProvincePlaytest(true);
        using var other = TacticalPlaytestFactory.CreateProvincePlaytest(true);
        demo.Advance();
        var built = BuiltFor(demo);
        var battalion = AzureOne(demo);
        var units = built.Battle.GetBattalionDeployments(battalion);
        var hour = ReadField<TacticalHourlyCombatOrchestrator>(demo, "_orchestrator");
        var execution = hour.ReactionExecution!;
        var zones = built.InitialZones!;
        var rear = zones.EnteringDivisions.Contains(battalion.ParentDivision!)
            ? zones.EnteringRearSectorIds : zones.FacingRearSectorIds;
        var layout = built.Layout;
        var places = layout.CellIndices.Where(i => rear.Contains(layout.Partition.GetSectorOfCell(i).Id))
            .Select(layout.GetSector).Where(s => built.Battle.Deployments.All(d => !ReferenceEquals(d.Sector, s)))
            .Take(units.Count).ToArray();
        var last = places[^1];
        void Refused(BattleSector invalid)
        {
            places[^1] = invalid;
            Assert.False(execution.TryWithdrawBattalion(built, battalion, places, demo.Hour));
            Assert.Empty(execution.PendingMovements);
            Assert.All(units, d => Assert.False(d.IsInTransit));
            Assert.NotNull(built.Battle.BattalionAssessments.Evaluate(battalion,
                hour.BattalionAssessmentProfile!).PrioritySector);
        }
        Refused(places[0]);
        Refused(BuiltFor(other).Layout.GetSector(layout.GetCellIndex(last)));
        Refused(units.First(d => d.Role == CompanyDeploymentRole.FrontLine).Sector);
        var opponent = built.Battle.Deployments.First(d =>
            !ReferenceEquals(d.Company.ParentBattalion!.ParentDivision, battalion.ParentDivision));
        var origin = opponent.Sector;
        Relocate(built, opponent, last);
        Refused(last);
        Relocate(built, opponent, origin);
        Assert.True(execution.TryWithdrawBattalion(built, battalion, places, demo.Hour));
        Assert.Equal(units.Count, execution.PendingMovements.Count);
    }
        [Fact]
    public void EncounterQuietHourLeavesBothDivisionsEngaged()
    {
        using var demo = TacticalPlaytestFactory.CreateProvincePlaytest(true, weakened: true);
        Until(demo, () => demo.LastEncounter is { Azure.Salvos: 0, Amber.Salvos: 0 });
        Assert.True(demo.IsActive);
        Assert.Equal("En cours · heure sans salve", demo.EncounterStatus);
        var engagement = BuiltFor(demo).Battle.Engagement;
        Assert.All(engagement.Participants, d => Assert.Same(engagement, d.CurrentEngagement));
    }

    [Fact]
    public void EncounterExplicitDepartureClosesOnceAndReachesSafety()
    {
        using var demo = TacticalPlaytestFactory.CreateProvincePlaytest(true);
        var engine = ReadField<SimulationEngine>(demo, "_engine");
        var engagement = BuiltFor(demo).Battle.Engagement;
        var azure = AzureOne(demo).ParentDivision!;
        var province = engagement.Province!;
        var destination = Assert.Single(province.Neighbours);
        var organization = azure.Organization;
        Assert.True(demo.TryRetreatAzure());
        Assert.False(demo.IsActive);
        Assert.Equal("Terminée · retraite d’Azur", demo.EncounterStatus);
        Assert.Equal(1L, demo.Hour);
        Assert.Equal(demo.Hour, demo.LastEncounter!.Hour);
         Assert.False(azure.IsBroken);
        double expectedAzureOrganization = azure.Battalions
            .SelectMany(b => b.Companies)
            .Average(c => c.Cohesion);
        Assert.Equal(expectedAzureOrganization, azure.Organization, 6);
        Assert.True(azure.Organization < organization);
        Assert.Null(azure.CurrentProvince);
        Assert.True(azure.IsRetreating);
        Assert.Same(destination, azure.Transit!.Destination);
        Assert.Same(engagement.WinnerCountry, province.Controller);
        Assert.NotSame(azure.Country, engagement.WinnerCountry);
        Assert.All(engagement.Participants, d => Assert.Null(d.CurrentEngagement));
        Assert.False(engine.Engagements.TryGetHourlyRegistration(engagement, out _));
        Assert.Same(engagement, Assert.Single(engine.Engagements.EndedThisTick));
        Assert.Single(engine.Engagements.History.Reports);
        Assert.False(demo.TryRetreatAzure());
        demo.Advance();
        Assert.Equal(1L, demo.Hour);
        for (int i = 0; i < 12 && azure.IsInTransit; i++)
        {
            engine.Tick();
            Assert.Empty(engine.Engagements.ActiveEngagements);
        }
        Assert.Same(destination, azure.CurrentProvince);
        Assert.False(azure.IsRetreating);
        Assert.Single(engine.Engagements.History.Reports);
    }

    [Fact]
    public void EncounterUnsafeExitLeavesTheBattleUntouched()
    {
        using var demo = TacticalPlaytestFactory.CreateProvincePlaytest(true);
        var engine = ReadField<SimulationEngine>(demo, "_engine");
        var engagement = BuiltFor(demo).Battle.Engagement;
        var origin = engagement.Province!;
        var destination = Assert.Single(origin.Neighbours);
        var friendly = destination.Controller;
        destination.ChangeController(origin.Controller);
        Assert.False(demo.TryRetreatAzure());
        Assert.Equal(0L, demo.Hour);
        Assert.Empty(demo.Events);
        Assert.Empty(engine.Engagements.History.Reports);
        Assert.All(engagement.Participants, d =>
        {
            Assert.Same(engagement, d.CurrentEngagement);
            Assert.Same(origin, d.CurrentProvince);
            Assert.False(d.IsRetreating);
        });
        destination.ChangeController(friendly);
        demo.Advance();
        Assert.True(demo.IsActive);
    }
       [Fact]
    public void EncounterLossesAccumulateAcrossQuietHours()
    {
        var total = new EncounterLosses(0, 0).Add(new TacticalSideReport(1, 1, 2, 3, 95));
        Assert.Equal(new EncounterLosses(2, 3), total.Add(new TacticalSideReport(0, 0, 0, 0, 95)));
        Assert.Equal(new EncounterLosses(3, 7), total.Add(new TacticalSideReport(0, 0, 1, 4, 90)));
    }

    [Fact]
    public void EncounterHistoryIsDatedAndReadOnlyAcrossReplays()
    {
        using var a = TacticalPlaytestFactory.CreateProvincePlaytest(true, weakened: true);
        using var b = TacticalPlaytestFactory.CreateProvincePlaytest(true, weakened: true);
        var initial = a.Battalions;
        for (int i = 1; i <= 32; i++)
        {
            a.Advance();
            _ = a.Capture();
            _ = a.CaptureOverview();
            var events = a.Events.ToArray();
            b.Advance();
            Assert.Equal(events, a.Events.ToArray());
            Assert.Equal(events, b.Events.ToArray());
            Assert.Equal(events.Length, events.Distinct().Count());
            Assert.InRange(events.Length, 1, 24);
            Assert.Equal(RowForAzure(a).Companies.ToArray(), RowForAzure(b).Companies.ToArray());
            Assert.Equal(a.AzureLosses, b.AzureLosses);
            Assert.Equal(a.AmberLosses, b.AmberLosses);
        }
        Assert.All(initial, row => Assert.Equal("En attente", row.State));
        Assert.All(a.Events, e => Assert.Matches(@"^H\d+ · ", e));
        Assert.Single(a.Events, e => e.EndsWith("Réserve engagée"));
        Assert.Single(a.Events, e => e.EndsWith("Décrochage terminé"));
        Assert.Equal("À l’arrière", RowForAzure(a).State);
    }

    [Fact]
    public void AdvancePlaytestEncounterKeepsTheOriginalAdvanceAsAControl()
    {
        using var control = TacticalPlaytestFactory.CreateProvincePlaytest();
        using var demo = TacticalPlaytestFactory.CreateProvincePlaytest(encounter: true);
        Assert.False(control.IsEncounter);
        Assert.True(demo.IsEncounter);
        Assert.Equal(0, demo.Hour);
        Assert.Null(demo.LastEncounter);
        var before = demo.CaptureOverview().Markers;
        var original = control.CaptureOverview().Markers;
        Assert.Equal(32, before.Count);
        Assert.Equal(16, before.Count(m => m.SameDivision));
        Assert.DoesNotContain(before, m => m.Involved);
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

    [Fact]
    public void AdvancePlaytestEncounterReadsAppliedLossesOnceAndClearsTheNextHour()
    {
        var scenario = new EngagementBattleTestScenario(menPerCompany: 10);
        var built = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));
        var company = scenario.Second.Battalions[0].Companies[0];
        var target = built.Battle.FindDeployment(company)!;
        // Une seule mutation physique, limitée à cette fixture. Le bilan ne fait que lire.
        var losses = new PersonnelCasualtyReport(2, 3, 0);
        company.Composition!.Manpower.ApplyCasualties(losses);
        var application = new TacticalCompanyCasualtyApplication(target, losses, 10, 5)
            { ShelteredLosses = 1, ReserveLosses = 1 };
        var applied = new TacticalCasualtyPhaseResult(2, [application]);
        var actor = built.Battle.FindDeployment(scenario.First.Battalions[0].Companies[0])!;
        // Deux événements distincts d'une même compagnie dans le journal de test.
        var first = new TacticalFireEvent(2, actor, 1, default, 1, 1);
        var activity = new TacticalFirePhaseResult(2, [], [first, first with { TargetTrackId = 2 }]);
        var result = new TacticalHourlyCombatResult(2, 2, 2, 2, 2, 3);
        TacticalEncounterHour Read() => TacticalEncounterHour.Capture(
            2, scenario.First, scenario.Second, result, activity, applied)!;
        var hour = Read();
        Assert.True(hour.Involves(target));
        Assert.True(hour.Involves(actor));
        Assert.Equal(new TacticalSideReport(1, 2, 0, 0, 40), hour.Report.Azure);
        Assert.Equal(new TacticalSideReport(0, 0, 2, 3, 35), hour.Report.Amber);
        Assert.Equal(hour.Report, Read().Report);
        Assert.Equal(5, company.Composition.Manpower.Current);

        // À l'heure suivante, une demande refusée ne produit aucune salve.
        var denied = new TacticalFireOrderOutcome(TacticalFireOrderStatus.AuthorizationDenied, default);
        var quiet = TacticalEncounterHour.Capture(3, scenario.First, scenario.Second,
            new TacticalHourlyCombatResult(3, 1, 0, 0, 0, 0),
            new TacticalFirePhaseResult(3, [denied], []), new TacticalCasualtyPhaseResult(3, []))!;
        Assert.False(quiet.Involves(actor));
        Assert.False(quiet.Involves(target));
        Assert.Equal(new TacticalSideReport(0, 0, 0, 0, 35), quiet.Report.Amber);
        Assert.Equal(new TacticalSideReport(0, 0, 0, 0, 40), quiet.Report.Azure);
        Assert.True(hour.Involves(target));
    }

    [Fact]
    public void AdvancePlaytestEncounterRejectsMixedHours()
    {
        var scenario = new EngagementBattleTestScenario();
        var result = new TacticalHourlyCombatResult(3, 0, 0, 0, 0, 0);
        var activity = new TacticalFirePhaseResult(3, [], []);
        var applied = new TacticalCasualtyPhaseResult(3, []);
        TacticalEncounterHour? Read(long end, long events, long losses) =>
            TacticalEncounterHour.Capture(3, scenario.First, scenario.Second,
                result with { Hour = end }, activity with { Hour = events }, applied with { Hour = losses });

        Assert.NotNull(Read(3, 3, 3));
        Assert.Null(Read(2, 3, 3));
        Assert.Null(Read(3, 2, 3));
        Assert.Null(Read(3, 3, 2));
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReinforcementIsPlacedBeforeItsFirstTacticalHour(bool meeting)
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(meeting: meeting, engine: engine);
        var built = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));
        var orchestrator = RegisteredHour(scenario.System, scenario.Battle).Orchestrator;
        var reinforcement = StartReinforcement(
            engine, scenario.Border, scenario.Province, scenario.Red,
            hours: meeting ? 2 : 1, companies: 2);
        reinforcement.ReplacePlannedRoute(new[] { scenario.Border });
        var originalDeployments = built.Battle.Deployments.ToArray();
        long hour = engine.Clock.CurrentHour + 1;

        engine.Tick();

        Assert.Equal(hour, engine.Clock.CurrentHour);
        Assert.Same(scenario.Battle, reinforcement.CurrentEngagement);
        Assert.Equal(hour, scenario.Battle.GetJoinHour(reinforcement));
        Assert.Same(scenario.Border, scenario.Battle.GetEntryProvince(reinforcement));
        Assert.False(scenario.System.IsWaitingForReinforcement(reinforcement));
        var deployments = built.Battle.GetBattalionDeployments(reinforcement.Battalions[0]);
        Assert.Equal(2, deployments.Count);
        Assert.All(originalDeployments, deployment => Assert.True(built.Battle.ContainsDeployment(deployment)));
        Assert.All(deployments, deployment =>
        {
            Assert.Contains(reinforcement.Battalions[0].Companies, company =>
                ReferenceEquals(company, deployment.Company));
            Assert.Equal(CompanyDeploymentRole.Reserve, deployment.Role);
            Assert.Equal(built.Layout.GetCellCenter(deployment.Sector), built.Map.GetPosition(deployment)!.Point);
            Assert.True(built.Signatures.TryGet(deployment, out var signature));
            Assert.Equal(new TacticalUnitSignature(TacticalActivity.Stationary, TacticalConcealment.None), signature);
            Assert.Equal(8, built.Battle.PersonnelExposure.Get(deployment).Total);
        });

        if (!meeting)
        {
            Assert.Same(scenario.Province, reinforcement.CurrentProvince);
            Assert.Null(reinforcement.Transit);
            Assert.Same(scenario.Border, reinforcement.NextQueuedDestination);
        }

        engine.Tick();

        Assert.Equal(hour + 1, built.Battle.DirectFire.LastCasualtyPhase?.Hour);
        Assert.Contains(orchestrator.LastBattalionAssessments, assessment =>
            ReferenceEquals(assessment.Battalion, reinforcement.Battalions[0]));
        Assert.Equal(originalDeployments.Length + deployments.Count, built.Battle.Deployments.Count);
        if (!meeting)
        {
            Assert.Null(reinforcement.Transit);
            Assert.Same(scenario.Border, reinforcement.NextQueuedDestination);
        }
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ProvinceReinforcementUsesTheBorderItActuallyCrossed(bool fromWest)
    {
        var scenario = BuildProvinceBorderScenario();
        var origin = fromWest ? scenario.West : scenario.East;
        var other = fromWest ? scenario.East : scenario.West;
        var built = scenario.Built;
        var engagement = built.Battle.Engagement;
        var border = built.Layout.Grid.GetBorderCells(origin.Id);
        var otherBorder = built.Layout.Grid.GetBorderCells(other.Id);
        Assert.NotEmpty(border);
        Assert.NotEmpty(otherBorder);

        var reinforcement = StartReinforcement(
            scenario.Engine, origin, engagement.BattlefieldProvince, scenario.Red, companies: 2);
        scenario.Engine.Tick();

        Assert.Same(engagement, reinforcement.CurrentEngagement);
        Assert.Same(origin, engagement.GetEntryProvince(reinforcement));
        Assert.False(scenario.Engine.Engagements.IsWaitingForReinforcement(reinforcement));
        var deployments = built.Battle.GetBattalionDeployments(reinforcement.Battalions[0]);
        Assert.Equal(2, deployments.Count);
        Assert.All(deployments, deployment =>
        {
            int cell = built.Layout.GetCellIndex(deployment.Sector);
            Assert.Contains(cell, border);
            Assert.DoesNotContain(cell, otherBorder);
            Assert.Equal(CompanyDeploymentRole.Reserve, deployment.Role);
            Assert.Equal(built.Layout.GetCellCenter(deployment.Sector), built.Map.GetPosition(deployment)!.Point);
        });
        Assert.Equal(border.OrderBy(cell => cell).ToArray(),
            deployments.Select(d => built.Layout.GetCellIndex(d.Sector)).ToArray());
    }

    [Fact]
    public void ProvinceReinforcementWithNoMappedBorderWaitsWithoutPartialAdmission()
    {
        var scenario = BuildProvinceBorderScenario();
        var built = scenario.Built;
        var engagement = built.Battle.Engagement;
        var province = engagement.BattlefieldProvince;
        var unmapped = new Province(4, "Voisine sans bord", TerrainType.Plains, scenario.Red);
        province.ConnectTo(unmapped);
        Assert.Empty(built.Layout.Grid.GetBorderCells(unmapped.Id));
        int participantsBefore = engagement.Participants.Count;
        int deploymentsBefore = built.Battle.Deployments.Count;
        var reinforcement = StartReinforcement(
            scenario.Engine, unmapped, province, scenario.Red, companies: 2);

        scenario.Engine.Tick();

        Assert.Same(province, reinforcement.CurrentProvince);
        Assert.Same(unmapped, reinforcement.EnteredFrom);
        Assert.Null(reinforcement.Transit);
        Assert.True(scenario.Engine.Engagements.IsWaitingForReinforcement(reinforcement));
        Assert.Null(reinforcement.CurrentEngagement);
        Assert.Equal(participantsBefore, engagement.Participants.Count);
        Assert.Equal(deploymentsBefore, built.Battle.Deployments.Count);
        Assert.All(reinforcement.Battalions[0].Companies, company =>
            Assert.Null(built.Battle.FindDeployment(company)));
    }

    [Fact]
    public void ProvinceReinforcementWaitsForItsWholeLotThenRetriesTheSameBorder()
    {
        var scenario = BuildProvinceBorderScenario();
        var built = scenario.Built;
        var engagement = built.Battle.Engagement;
        var province = engagement.BattlefieldProvince;
        int[] border = built.Layout.Grid.GetBorderCells(scenario.West.Id).ToArray();
        Assert.Equal(2, border.Length);
        Assert.DoesNotContain(built.Map.CompanyPositions, position => border.Any(cell =>
            position.Point == built.Layout.GetCellCenter(built.Layout.GetSector(cell))));

        var blocker = built.Battle.Deployments.First(d =>
            !border.Contains(built.Layout.GetCellIndex(d.Sector)));
        var originalSector = blocker.Sector;
        Relocate(built, blocker, built.Layout.GetSector(border[0]));
        var reinforcement = StartReinforcement(
            scenario.Engine, scenario.West, province, scenario.Red, companies: 2);

        scenario.Engine.Tick();
        long arrivalHour = scenario.Engine.Clock.CurrentHour;

        Assert.Same(province, reinforcement.CurrentProvince);
        Assert.Same(scenario.West, reinforcement.EnteredFrom);
        Assert.True(scenario.Engine.Engagements.IsWaitingForReinforcement(reinforcement));
        Assert.Null(reinforcement.CurrentEngagement);
        Assert.Empty(built.Battle.GetBattalionDeployments(reinforcement.Battalions[0]));

        Relocate(built, blocker, originalSector);
        scenario.Engine.Tick();

        Assert.False(scenario.Engine.Engagements.IsWaitingForReinforcement(reinforcement));
        Assert.Same(engagement, reinforcement.CurrentEngagement);
        Assert.Same(scenario.West, engagement.GetEntryProvince(reinforcement));
        Assert.Equal(arrivalHour + 1, engagement.GetJoinHour(reinforcement));
        var deployments = built.Battle.GetBattalionDeployments(reinforcement.Battalions[0]);
        Assert.Equal(border.OrderBy(cell => cell).ToArray(),
            deployments.Select(d => built.Layout.GetCellIndex(d.Sector)).OrderBy(cell => cell).ToArray());
    }

    private static (
        SimulationEngine Engine, EngagementBattleBuildResult Built, Country Red, Province East, Province West)
        BuildProvinceBorderScenario()
    {
        var engine = new SimulationEngine();
        var red = new Country(1, "Rouge");
        var blue = new Country(2, "Bleu");
        var province = new Province(1, "Champ", TerrainType.Plains, blue);
        var east = new Province(2, "Est", TerrainType.Plains, red);
        var west = new Province(3, "Ouest", TerrainType.Plains, red);
        province.ConnectTo(east);
        province.ConnectTo(west);

        engine.Diplomacy.DeclareWar(red, blue);
        engine.AddDivision(EngagementBattleTestScenario.Formation(province, red, companiesPerBattalion: 1));
        engine.AddDivision(EngagementBattleTestScenario.Formation(province, blue, companiesPerBattalion: 1));
        engine.Clock.AdvanceOneHour();
        engine.Engagements.DetectProvinceEngagements(engine.Divisions, engine.Clock.CurrentHour);
        var engagement = Assert.Single(engine.Engagements.ActiveEngagements);

        var descriptor = new ProvinceTerrainDescriptor(province.Id, 1, TerrainType.Plains,
            new[] { new ProvinceNeighborBorder(east.Id, 90, 1), new ProvinceNeighborBorder(west.Id, 270, 1) });
        var grid = new ProvinceHexGrid(descriptor, columns: 32, rows: 24);
        // Deux centres par bord suffisent pour vérifier le refus du lot quand un centre est occupé.
        int middleRow = grid.Rows / 2;
        grid.SetBorderCells(0, new[] { middleRow * grid.Columns - 1, (middleRow + 1) * grid.Columns - 1 });
        grid.SetBorderCells(1, new[] { (middleRow - 1) * grid.Columns, middleRow * grid.Columns });
        var field = new ProvinceBattlefieldGrid(province, grid, GrandSectorPartition.Build(grid));
        Assert.True(EngagementBattleBuilder.TryBuild(
            field, engagement, out var preparation, out var refusal, engine.Diplomacy), refusal.ToString());
        var built = engine.Engagements.AttachPreparedTacticalBattle(preparation);
        return (engine, built, red, east, west);
    }
    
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
        scenario.Province.ConnectTo(exit);
        exit.ConnectTo(next);
        engine.AddInfrastructureLink(new InfrastructureLink(scenario.Province, exit, InfrastructureType.Road, 1));
        engine.AddInfrastructureLink(new InfrastructureLink(exit, next, InfrastructureType.Road, 1));

        engine.Tick();
        Assert.True(scenario.System.IsWaitingForReinforcement(reinforcement));
        Assert.Same(oldRoute, reinforcement.PlannedRoute);
        Assert.Null(reinforcement.Transit);

        bool Order(params Province[] route) => explicitPath
            ? engine.TryOrderExplicitPath(reinforcement, route)
            : engine.TryOrderMoveTo(reinforcement, route[^1]);

        Assert.False(Order(unreachable));
        Assert.False(Order(scenario.Province));
        reinforcement.ConsumeFuel(reinforcement.Fuel);
        Assert.False(Order(exit, next));
        Assert.True(scenario.System.IsWaitingForReinforcement(reinforcement));
        Assert.Same(oldRoute, reinforcement.PlannedRoute);
        Assert.Null(reinforcement.Transit);

        reinforcement.ReceiveFuel(reinforcement.FuelCapacity);
        Assert.True(Order(exit, next));
        Assert.False(scenario.System.IsWaitingForReinforcement(reinforcement));
        Assert.Null(reinforcement.CurrentEngagement);
        Assert.Same(scenario.Province, reinforcement.Transit!.Origin);
        Assert.Same(exit, reinforcement.Transit.Destination);
        Assert.Same(next, reinforcement.NextQueuedDestination);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TacticalAttachmentWithoutPlacementContextKeepsReinforcementWaiting(bool register)
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine);
        var built = EngagementBattleBuilder.BuildPrepared(Prepare(scenario));
        var orchestrator = new TacticalHourlyCombatOrchestrator(
            built.Battle, built.Map, new TacticalPerceptionState(built.Battle),
            built.Signatures, scenario.Diplomacy, TacticalHourlyCombatSettings.CreateDefault(0));
        scenario.System.AttachTacticalBattle(built.Battle);
        if (register)
            scenario.System.RegisterTacticalOrchestrator(orchestrator);
        var reinforcement = StartReinforcement(engine, scenario.Border, scenario.Province, scenario.Red);

        for (int i = 0; i < 2; i++)
        {
            long hour = engine.Clock.CurrentHour + 1;
            if (!register)
                orchestrator.Run(hour);

            engine.Tick();

            Assert.True(scenario.System.IsWaitingForReinforcement(reinforcement));
            Assert.Null(reinforcement.CurrentEngagement);
            Assert.Null(built.Battle.FindDeployment(reinforcement.Battalions[0].Companies[0]));
            Assert.Equal(hour, built.Battle.DirectFire.LastCasualtyPhase?.Hour);
            Assert.Same(scenario.Blue, scenario.Province.Controller);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PerceptionAcceptsDeploymentAddedByAdmission(bool inFrontLine)
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine);
        var built = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));
        var perception = RegisteredHour(scenario.System, scenario.Battle).Orchestrator.Perception;
        var reinforcement = StartReinforcement(engine, scenario.Border, scenario.Province, scenario.Red);

        engine.Tick();
        long hour = engine.Clock.CurrentHour;
        Assert.Equal(hour, perception.LastUpdateHour);

        var target = Assert.Single(built.Battle.GetBattalionDeployments(reinforcement.Battalions[0]));
        Assert.Equal(CompanyDeploymentRole.Reserve, target.Role);
        if (inFrontLine)
            target.ApplyMovementArrival(target.Sector, CompanyDeploymentRole.FrontLine, isInTransit: false);

        var observer = built.Battle.GetBattalionDeployments(scenario.Second.Battalions[0])
            .First(deployment => deployment.Role == CompanyDeploymentRole.FrontLine);
        var point = built.Map.GetPosition(target)!.Point;
        double facing = built.Map.GetPosition(observer)!.FacingDegrees * Math.PI / 180d;
        double x = point.XMeters - 10d * Math.Sin(facing);
        double y = point.YMeters - 10d * Math.Cos(facing);
        Assert.True(built.Layout.Grid.TryGetGroundElevation(x, y, out double z));
        observer.ApplyMovementArrival(target.Sector, observer.Role, isInTransit: false);
        built.Map.RelocateCompany(observer, target.Sector, new TacticalPoint(x, y, z));
        Assert.Null(perception.GetCurrentLocalizedTrackId(observer, target, hour));

        engine.Tick();

        Assert.Equal(hour + 1, perception.LastUpdateHour);
        var trackId = perception.GetCurrentLocalizedTrackId(observer, target, hour + 1);
        if (!inFrontLine)
        {
            Assert.Null(trackId);
            Assert.Empty(perception.GetReports(target));
            return;
        }

        Assert.NotNull(trackId);
        var report = Assert.Single(perception.GetReports(observer), item => item.TrackId == trackId);
        Assert.True(report.IsCurrentlyObserved);
        Assert.Equal(hour + 1, report.LastObservedHour);
    }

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

    private static Division StartReinforcement(
        SimulationEngine engine, Province origin, Province destination, Country country,
        int hours = 1, int companies = 1, double fuel = 0)
    {
        var division = EngagementBattleTestScenario.Formation(
            origin, country, menPerCompany: 8, companiesPerBattalion: companies);
        engine.AddDivision(division);
        Assert.True(division.TryStartMovement(destination, new MovementPlan(hours, fuel)));
        return division;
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