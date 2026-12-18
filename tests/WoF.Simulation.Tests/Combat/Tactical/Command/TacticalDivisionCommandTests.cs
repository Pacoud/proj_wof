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
    public void MultiDivisionBattleExtractsSingleAllyWhileBattleContinuesAndClosesOnLastExit()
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

        // Partie B : 2 vs 1 (renfort ami Red) -> First s'extrait individuellement dès son arrivée au bord
        // tandis qu'Ally et Second poursuivent la bataille sans piste fantôme ni perte d'historique.
        var engine2 = new SimulationEngine();
        var s2 = new EngagementBattleTestScenario(menPerCompany: 100, engine: engine2, withRegiment: true);
        var redRear = new Province(3, "Arriere-Rouge", TerrainType.Plains, s2.Red);
        var redDeep = new Province(4, "Profond-Rouge", TerrainType.Plains, s2.Red);
        s2.Border.ConnectTo(redRear);
        redRear.ConnectTo(redDeep);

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
        var firstUnits = built2.Battle.GetBattalionDeployments(firstB2).ToArray();
        var blueUnit = built2.Battle.GetBattalionDeployments(s2.Second.Battalions[0])[0];
        var firstPoint = built2.Map.GetPosition(firstUnits[0])!.Point;
        var bluePoint = built2.Map.GetPosition(blueUnit)!.Point;

        // Créer une piste de perception bilatérale (Blue <-> First) avant l'extraction.
        orch2.Perception.Apply(
            engine2.Clock.CurrentHour,
            new[]
            {
                new TacticalObservationEvent(blueUnit, firstUnits[0], firstPoint, firstUnits[0].Sector.Id),
                new TacticalObservationEvent(firstUnits[0], blueUnit, bluePoint, blueUnit.Sector.Id)
            });
        Assert.NotEmpty(orch2.Perception.GetReports(blueUnit));

        // Injecter un paquet en vol à délai long (240 min) issu de First juste avant son extraction
        // afin de vérifier que CommandStatus.Step l'écarte proprement après retrait du réseau.
        var compNode = orch2.CommandStatus!.Network.ForCompany(firstUnits[0]);
        var batNode = orch2.CommandStatus.Network.ForBattalion(firstB2);
        var existingLinks = orch2.CommandStatus.Network.Outgoing(compNode).ToArray();
        foreach (var lnk in existingLinks)
            orch2.CommandStatus.Network.SetOperational(lnk, false);
        orch2.CommandStatus.Network.AddDirectedLink(compNode, batNode, TacticalCommunicationMedium.FieldTelephone, 240);

        MoveReserveToFront(built2, firstB2);
        ExhaustBattalionUntilCompleted(engine2, built2.Battle, orch2, firstB2);

        // Laisser First recevoir Completed, marcher au bord et s'extraire individuellement pendant le combat.
        // Démarrer un renfort de même taille (4 compagnies) juste avant le tick d'extraction afin qu'il arrive
        // sur le même tick (Deployments.Count inchangé) : RemovalRevision doit déclencher la réindexation.
        var replacement = EngagementBattleTestScenario.Formation(s2.Border, s2.Red, menPerCompany: 50, companiesPerBattalion: 4, withRegiment: true);
        engine2.AddDivision(replacement);
        bool replacementStarted = false;
        for (int i = 0; i < 6 && s2.First.CurrentEngagement is not null; i++)
        {
            if (!replacementStarted
                && orch2.GetDivisionRetreatStatus(s2.First) == TacticalDivisionRetreatStatus.RetreatingToBorder)
            {
                Assert.True(replacement.TryStartMovement(s2.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));
                replacementStarted = true;
            }
            engine2.Tick();
        }
        Assert.True(replacementStarted);
        Assert.Same(s2.Battle, replacement.CurrentEngagement);

        Assert.Equal(TacticalDivisionRetreatStatus.Exited, orch2.GetDivisionRetreatStatus(s2.First));
        Assert.True(s2.Battle.IsActive);
        Assert.Null(s2.First.CurrentEngagement);
        Assert.True(s2.Battle.WasExtractedBeforeEnd(s2.First));
        Assert.True(s2.First.IsRetreating);
        Assert.False(s2.First.IsBroken);
        Assert.Same(s2.Border, s2.First.Transit!.Destination);

        // Vérifier aussi que l'extraction nettoie les mouvements en cours (_pending) si une compagnie transitait encore.
        var movingEngine = new SimulationEngine();
        var movingTestScenario = new EngagementBattleTestScenario(menPerCompany: 50, engine: movingEngine, withRegiment: true);
        var movingBuilt = movingTestScenario.System.AttachPreparedTacticalBattle(
            Prepare(movingTestScenario), new TacticalReactionMovementProfile(metersPerHour: 100));
        var movingOrch = OrchestratorOf(movingTestScenario.System, movingTestScenario.Battle);
        var movingAlly = EngagementBattleTestScenario.Formation(movingTestScenario.Border, movingTestScenario.Red, menPerCompany: 50, companiesPerBattalion: 1);
        movingEngine.AddDivision(movingAlly);
        Assert.True(movingAlly.TryStartMovement(movingTestScenario.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));
        movingEngine.Tick();
        var movingReserve = movingBuilt.Battle.GetBattalionDeployments(movingTestScenario.First.Battalions[0])
            .First(d => d.Role == CompanyDeploymentRole.Reserve);
        var neighbourSector = movingBuilt.Battle.Battlefield.GetNeighbors(movingReserve.Sector)[0];
        Assert.True(movingOrch.ReactionExecution!.TryOrderAdvance(
            movingTestScenario.First.Battalions[0], movingReserve, neighbourSector, movingEngine.Clock.CurrentHour));
        Assert.True(movingOrch.ReactionExecution.IsMoving(movingReserve));
        Assert.True(movingTestScenario.System.TryRequestDeparture(
            movingTestScenario.Battle, movingTestScenario.First, movingTestScenario.Border,
            new MovementPlan(DurationHours: 2, FuelPerHour: 0), movingEngine.Divisions));
        movingEngine.Tick();
        Assert.True(movingTestScenario.Battle.IsActive);
        Assert.False(movingOrch.ReactionExecution.IsMoving(movingReserve));
        Assert.Empty(movingOrch.ReactionExecution.PendingMovements);

        // Les déploiements, géométrie, perception, signatures et réseau de First sont proprement retirés.
        Assert.Empty(built2.Battle.GetDivisionDeployments(s2.First));
        Assert.All(firstUnits, u => Assert.False(built2.Battle.ContainsDeployment(u)));
        Assert.All(firstUnits, u => Assert.Null(built2.Map.GetPosition(u)));
        Assert.Empty(orch2.Perception.GetReports(blueUnit));
        Assert.Equal(built2.Battle.Deployments.Count, built2.Signatures.Count);
        Assert.Throws<InvalidOperationException>(() => orch2.CommandStatus.Network.ForBattalion(firstB2));
        Assert.True(built2.Battle.RemovalRevision > 0);

        // Ally et Second poursuivent le combat plusieurs heures pendant que First rentre à Border
        // (suffisamment d'heures pour échoir le paquet de 240 min en vol issu de First).
        for (int i = 0; i < 6 || s2.First.IsRetreating; i++)
        {
            if (i >= 16)
                break;
            engine2.Tick();
            Assert.True(s2.Battle.IsActive);
            Assert.Null(s2.First.CurrentEngagement);
        }

        Assert.True(orch2.CommandStatus.DroppedHopCount > 0);
        Assert.Same(s2.Border, s2.First.CurrentProvince);
        Assert.False(s2.First.IsRetreating);

        // Donner un nouvel ordre de marche en 2 étapes à First (Border -> redRear -> redDeep) avant la clôture finale.
        Assert.True(engine2.TryOrderMoveTo(s2.First, redDeep));
        Assert.True(s2.First.IsInTransit);
        Assert.Same(redRear, s2.First.Transit!.Destination);
        Assert.Same(redDeep, s2.First.NextQueuedDestination);
        Assert.True(s2.First.StopMovement());

        // Maintenant Ally et le renfort Replacement décrochent et clôturent la bataille :
        // First garde intact son nouvel ordre et tous les participants (4) figurent dans le rapport.
        var replBattalion = replacement.Battalions[0];
        var replUnits = built2.Battle.GetBattalionDeployments(replBattalion);
        Assert.Equal(4, replUnits.Count);
        var replFrontGrand = built2.InitialZones!.EnteringFrontSectorIds[0];
        var replFrontCells = built2.Layout.Partition.GetSector(replFrontGrand).Cells
            .Where(cell => built2.Layout.TryGetSector(cell, out var sec) && !built2.Battle.Deployments.Any(d => ReferenceEquals(d.Sector, sec)))
            .Take(4)
            .ToArray();
        for (int idx = 0; idx < replUnits.Count; idx++)
        {
            var sec = built2.Layout.GetSector(replFrontCells[idx]);
            Relocate(built2, replUnits[idx], sec);
            replUnits[idx].ApplyMovementArrival(sec, CompanyDeploymentRole.FrontLine);
        }
        built2.Battle.BattalionAssessments.SetPriorityGrandSectors(replBattalion, built2.Layout, [replFrontGrand]);

        ExhaustBattalionUntilCompleted(engine2, built2.Battle, orch2, replBattalion);
        for (int i = 0; i < 6 && replacement.CurrentEngagement is not null; i++)
            engine2.Tick();
        Assert.Equal(TacticalDivisionRetreatStatus.Exited, orch2.GetDivisionRetreatStatus(replacement));
        Assert.True(s2.Battle.IsActive);

        ExhaustBattalionUntilCompleted(engine2, built2.Battle, orch2, allyBattalion);
        for (int i = 0; i < 6 && s2.Battle.IsActive; i++)
            engine2.Tick();

        Assert.False(s2.Battle.IsActive);
        Assert.Equal(TacticalDivisionRetreatStatus.Exited, orch2.GetDivisionRetreatStatus(ally));
        Assert.True(ally.IsRetreating);
        Assert.Same(s2.Border, ally.Transit!.Destination);
        Assert.Same(s2.Blue, s2.Battle.WinnerCountry);

        // La clôture finale ne réinitialise ni la route ni le statut de First (déjà extraite).
        Assert.False(s2.First.IsRetreating);
        Assert.Same(redDeep, s2.First.NextQueuedDestination);
        var finalReport = Assert.Single(s2.System.History.Reports);
        Assert.Equal(4, finalReport.Participants.Count);
    }

    private sealed record SlowMeetingScenario(
        SimulationEngine Engine,
        Country Red,
        Country Blue,
        Province Province,
        Province Border,
        Division First,
        Division Second,
        Engagement Battle,
        EngagementBattleBuildResult Built,
        TacticalHourlyCombatOrchestrator Orchestrator);

    private static SlowMeetingScenario CreateSlowMeetingScenario(
        double metersPerHour = 1_000_000,
        int marchDurationHours = 6)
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

        var first = EngagementBattleTestScenario.Formation(border, red, true, menPerCompany: 100, companiesPerBattalion: 4, withRegiment: true);
        var second = EngagementBattleTestScenario.Formation(province, blue, true, menPerCompany: 100, companiesPerBattalion: 4, withRegiment: true);

        engine.Diplomacy.DeclareWar(red, blue);
        engine.AddDivision(first);
        engine.AddDivision(second);
        engine.Clock.AdvanceOneHour();

        var march = new MovementPlan(DurationHours: marchDurationHours, FuelPerHour: 0);
        Assert.True(first.TryStartMovement(province, march));
        Assert.True(second.TryStartMovement(border, march));
        for (int h = 0; h < marchDurationHours / 2; h++)
        {
            first.AdvanceOneHour();
            second.AdvanceOneHour();
        }

        engine.Engagements.DetectTransitEngagements(new[] { first, second }, currentHour: 1);
        var battle = Assert.Single(engine.Engagements.ActiveEngagements);
        var field = cache.GetOrGenerate(battle);
        Assert.True(EngagementBattleBuilder.TryBuild(field, battle, out var preparation, out _, engine.Diplomacy));
        var built = engine.Engagements.AttachPreparedTacticalBattle(
            preparation!, new TacticalReactionMovementProfile(metersPerHour: metersPerHour));
        var orchestrator = OrchestratorOf(engine.Engagements, battle);

        return new SlowMeetingScenario(engine, red, blue, province, border, first, second, battle, built, orchestrator);
    }

    [Fact]
    public void MeetingEngagementAutonomousRetreatReturnsToOriginForEnteringAndFacingSides()
    {
        // Cas A : Camp entrant (celui dont Transit.Origin == MeetingBorderNeighbor) replie progressivement
        // sur plusieurs heures vers les cases réelles GetBorderCells(origin.Id), puis inverse son transit sans IsBroken.
        var s1 = CreateSlowMeetingScenario(metersPerHour: 100, marchDurationHours: 6);
        var enteringDivision = Assert.Single(s1.Built.InitialZones!.EnteringDivisions);
        var enteringOpponent = ReferenceEquals(enteringDivision, s1.First) ? s1.Second : s1.First;
        var enteringOrigin = enteringDivision.Transit!.Origin;
        Assert.Same(s1.Battle.MeetingBorderNeighbor, enteringOrigin);

        var enteringBattalion = enteringDivision.Battalions[0];
        MoveReserveToFront(s1.Built, enteringBattalion);
        ExhaustBattalionUntilCompleted(s1.Engine, s1.Built.Battle, s1.Orchestrator, enteringBattalion);

        int marchingHours = 0;
        for (int i = 0; i < 60 && s1.Battle.IsActive; i++)
        {
            s1.Engine.Tick();
            if (s1.Orchestrator.GetDivisionRetreatStatus(enteringDivision) == TacticalDivisionRetreatStatus.RetreatingToBorder)
            {
                marchingHours++;
                Assert.Same(s1.Battle, enteringDivision.CurrentEngagement);
            }
        }

        Assert.True(marchingHours >= 2, $"Expected multi-hour meeting retreat march, observed {marchingHours}h.");
        Assert.False(s1.Battle.IsActive);
        Assert.Equal(TacticalDivisionRetreatStatus.Exited, s1.Orchestrator.GetDivisionRetreatStatus(enteringDivision));
        Assert.False(enteringDivision.IsBroken);
        Assert.True(enteringDivision.IsRetreating);
        Assert.NotNull(enteringDivision.Transit);
        Assert.Same(enteringOrigin, enteringDivision.Transit!.Destination);
        Assert.Same(enteringOpponent.Country, s1.Battle.WinnerCountry);
        Assert.Null(enteringOpponent.CurrentEngagement);
        Assert.True(enteringOpponent.IsMoving);

        int returnTicks = 0;
        for (int i = 0; i < 10 && enteringDivision.IsRetreating; i++)
        {
            s1.Engine.Tick();
            returnTicks++;
        }

        Assert.True(returnTicks >= 1);
        Assert.Same(enteringOrigin, enteringDivision.CurrentProvince);
        Assert.False(enteringDivision.IsRetreating);
        Assert.False(enteringDivision.IsBroken);

        // Cas B : Camp faisant face (celui dont Transit.Origin == BattlefieldProvince)
        // replie dans ses grands secteurs arrière puis inverse son transit vers BattlefieldProvince.
        var s2 = CreateSlowMeetingScenario(metersPerHour: 1_000_000, marchDurationHours: 6);
        var facingDivision = Assert.Single(s2.Built.InitialZones!.FacingDivisions);
        var facingOpponent = ReferenceEquals(facingDivision, s2.First) ? s2.Second : s2.First;
        var facingOrigin = facingDivision.Transit!.Origin;
        Assert.Same(s2.Battle.BattlefieldProvince, facingOrigin);

        var facingBattalion = facingDivision.Battalions[0];
        MoveReserveToFront(s2.Built, facingBattalion);
        ExhaustBattalionUntilCompleted(s2.Engine, s2.Built.Battle, s2.Orchestrator, facingBattalion);

        for (int i = 0; i < 12 && s2.Battle.IsActive; i++)
            s2.Engine.Tick();

        Assert.False(s2.Battle.IsActive);
        Assert.Equal(TacticalDivisionRetreatStatus.Exited, s2.Orchestrator.GetDivisionRetreatStatus(facingDivision));
        Assert.False(facingDivision.IsBroken);
        Assert.True(facingDivision.IsRetreating);
        Assert.NotNull(facingDivision.Transit);
        Assert.Same(facingOrigin, facingDivision.Transit!.Destination);
        Assert.Same(facingOpponent.Country, s2.Battle.WinnerCountry);

        for (int i = 0; i < 10 && facingDivision.IsRetreating; i++)
            s2.Engine.Tick();

        Assert.Same(facingOrigin, facingDivision.CurrentProvince);
        Assert.False(facingDivision.IsRetreating);
    }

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

    [Fact]
    public void MeetingEngagementMultiDivisionExtractsSingleAllyWithoutImmediateReengagement()
    {
        var s = CreateSlowMeetingScenario(metersPerHour: 1_000_000, marchDurationHours: 6);

        // Renfort ami Red sur la même liaison Border -> Province (rejoint le MeetingEngagement à H2).
        var ally = EngagementBattleTestScenario.Formation(s.Border, s.Red, menPerCompany: 50, companiesPerBattalion: 1, withRegiment: true);
        s.Engine.AddDivision(ally);
        Assert.True(ally.TryStartMovement(s.Province, new MovementPlan(DurationHours: 2, FuelPerHour: 0)));

        s.Engine.Tick();
        Assert.Equal(3, s.Battle.Participants.Count);
        Assert.Same(s.Battle, ally.CurrentEngagement);

        // First décroche et s'extrait individuellement de la rencontre pendant qu'Ally et Second combattent.
        var firstBattalion = s.First.Battalions[0];
        MoveReserveToFront(s.Built, firstBattalion);
        ExhaustBattalionUntilCompleted(s.Engine, s.Built.Battle, s.Orchestrator, firstBattalion);

        for (int i = 0; i < 6 && s.First.CurrentEngagement is not null; i++)
            s.Engine.Tick();

        Assert.True(s.Battle.IsActive);
        Assert.Equal(TacticalDivisionRetreatStatus.Exited,
            s.Orchestrator.GetDivisionRetreatStatus(s.First));
        Assert.Null(s.First.CurrentEngagement);
        Assert.True(s.Battle.WasExtractedBeforeEnd(s.First));
        Assert.True(s.First.IsRetreating);
        Assert.Same(s.Border, s.First.Transit!.Destination);
        Assert.Empty(s.Built.Battle.GetDivisionDeployments(s.First));

        // Pendant tout son retour sur la liaison (plusieurs ticks), First ne doit être ni réadmise dans
        // cette rencontre ni réengagée par une division ennemie croisée en sens inverse avant 0,5.
        var passerby = EngagementBattleTestScenario.Formation(s.Border, s.Blue, menPerCompany: 10, companiesPerBattalion: 1);
        s.Engine.AddDivision(passerby);
        Assert.True(passerby.TryStartMovement(s.Province, new MovementPlan(DurationHours: 5, FuelPerHour: 0)));

        int returnTicks = 0;
        for (int i = 0; i < 10 && s.First.IsRetreating; i++)
        {
            s.Engine.Tick();
            returnTicks++;
            Assert.True(s.Battle.IsActive);
            Assert.Null(s.First.CurrentEngagement);
            Assert.Empty(s.Built.Battle.GetDivisionDeployments(s.First));
        }

        Assert.True(returnTicks >= 1);
        Assert.Same(s.Border, s.First.CurrentProvince);
        Assert.False(s.First.IsRetreating);

        // Même si First repart sur la liaison et franchit le point de contact (progress = 0.5) alors que
        // la rencontre est encore active, WasExtractedBeforeEnd évite toute ré-entrée incohérente.
        Assert.True(s.First.TryStartMovement(s.Province, new MovementPlan(DurationHours: 2, FuelPerHour: 0)));
        s.Engine.Tick();
        Assert.True(s.Battle.IsActive);
        Assert.Null(s.First.CurrentEngagement);

        // Mettre First en pause sur sa nouvelle marche, puis clore la rencontre (Ally décroche) :
        // ProcessEndedEngagements ne doit pas reprendre (unpause) une division déjà extraite.
        Assert.True(s.First.StopMovement());
        Assert.False(s.First.IsMoving);

        var allyBattalion = ally.Battalions[0];
        var allyUnit = Assert.Single(s.Built.Battle.GetBattalionDeployments(allyBattalion));
        var allyFrontGrand = s.Built.InitialZones!.EnteringFrontSectorIds[0];
        var allyFrontCell = s.Built.Layout.Partition.GetSector(allyFrontGrand).Cells
            .First(cell => s.Built.Layout.TryGetSector(cell, out var sec) && !s.Built.Battle.Deployments.Any(d => ReferenceEquals(d.Sector, sec)));
        Relocate(s.Built, allyUnit, s.Built.Layout.GetSector(allyFrontCell));
        allyUnit.ApplyMovementArrival(s.Built.Layout.GetSector(allyFrontCell), CompanyDeploymentRole.FrontLine);
        s.Built.Battle.BattalionAssessments.SetPriorityGrandSectors(allyBattalion, s.Built.Layout, [allyFrontGrand]);

        ExhaustBattalionUntilCompleted(s.Engine, s.Built.Battle, s.Orchestrator, allyBattalion);
        for (int i = 0; i < 8 && s.Battle.IsActive; i++)
            s.Engine.Tick();

        Assert.False(s.Battle.IsActive);
        Assert.False(s.First.IsMoving);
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