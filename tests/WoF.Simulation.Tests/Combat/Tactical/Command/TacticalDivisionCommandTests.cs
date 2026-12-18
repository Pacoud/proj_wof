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