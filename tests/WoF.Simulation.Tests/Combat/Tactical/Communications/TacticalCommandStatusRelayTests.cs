using WoF.Simulation.Core;
using WoF.Simulation.Diplomacy;
using WoF.Simulation.Military;
using WoF.Simulation.Military.Combat;
using WoF.Simulation.Military.Combat.Losses;
using WoF.Simulation.Military.Combat.Tactical;
using WoF.Simulation.Military.Composition;
using WoF.Simulation.Military.Organization;
using WoF.Simulation.World;

namespace WoF.Simulation.Tests.Combat.Tactical;

public sealed class TacticalCommandStatusRelayTests
{
    private sealed record ManualScenario(
        TacticalBattle Battle,
        TacticalCommunicationNetwork Network,
        TacticalMessageRouter Router,
        TacticalCommandStatusRelay Relay,
        Division Friendly,
        Division Enemy,
        Regiment? Regiment,
        Battalion Battalion,
        CompanyDeployment Company,
        CompanyDeployment EnemyCompany,
        BattleSector Sector);

    private static ManualScenario CreateManualScenario(bool withRegiment, bool createBattalionNode = true, bool createRegimentNode = true)
    {
        var france = new Country(1, "France");
        var germany = new Country(2, "Germany");
        var province = new Province(1, "Plaine");

        var friendly = MakeDivision("France", france, province, withRegiment);
        var enemy = MakeDivision("Germany", germany, province, withRegiment);

        var diplomacy = new DiplomacySystem();
        diplomacy.DeclareWar(france, germany);

        var engagements = new EngagementSystem(diplomacy);
        engagements.DetectProvinceEngagements([friendly, enemy], currentHour: 1);
        var engagement = Assert.Single(engagements.ActiveEngagements);

        var field = new TacticalBattlefield();
        var sector = new BattleSector(1, "Secteur 1", TerrainType.Plains);
        field.AddSector(sector);

        var battle = new TacticalBattle(engagement, field);
        var battalion = friendly.Battalions[0];
        var company = battle.DeployCompany(battalion.Companies[0], sector, CompanyDeploymentRole.FrontLine);
        var enemyCompany = battle.DeployCompany(enemy.Battalions[0].Companies[0], sector, CompanyDeploymentRole.FrontLine);

        var network = new TacticalCommunicationNetwork(battle);
        network.ForCompany(company);
        if (createBattalionNode)
            network.ForBattalion(battalion);
        if (withRegiment && createRegimentNode)
            network.ForRegiment(battalion.ParentRegiment!);
        network.ForDivision(friendly);

        var router = new TacticalMessageRouter(network);
        var relay = new TacticalCommandStatusRelay(battle, network, router);

        return new ManualScenario(
            battle, network, router, relay,
            friendly, enemy, battalion.ParentRegiment, battalion,
            company, enemyCompany, sector);
    }

    private static Division MakeDivision(string name, Country country, Province province, bool withRegiment)
    {
        var division = new Division(
            name, province, fuel: 100, ammunition: 100, country: country,
            composition: new DivisionComposition(manpower: 100, infantryEquipment: 0, artillery: 0, tanks: 0));

        var battalion = new Battalion(1, "B1", BattalionType.Infantry);
        battalion.AddCompany(new Company(1, "C1", CompanyType.Infantry, new CompanyComposition(manpower: 100)));

        if (withRegiment)
        {
            var regiment = new Regiment(1, "R1");
            regiment.AddBattalion(battalion);
            division.AddRegiment(regiment);
        }
        else
        {
            division.AddBattalion(battalion);
        }

        division.EnableHierarchicalResources();
        return division;
    }

    private static TacticalCompanyStatusSnapshot CompanySnapshot(
        ManualScenario s, long hour, int available = 95, TacticalCohesionBand band = TacticalCohesionBand.Shaken) =>
        new(s.Battalion.Id, s.Company.Company.Id, s.Sector.Id, s.Company.Role,
            IsInTransit: false, available, band, hour);

    private static TacticalBattalionStatusSnapshot BattalionSnapshot(
        ManualScenario s, long hour,
        TacticalBattalionFrontState front = TacticalBattalionFrontState.RuptureConfirmed,
        TacticalBattalionWithdrawalStatus withdrawal = TacticalBattalionWithdrawalStatus.Withdrawing,
        int available = 95,
        double cohesion = 25.0) =>
        new(s.Battalion.Id, front, withdrawal, available, cohesion, hour);

    private static EngagementBattlePreparation Prepare(EngagementBattleTestScenario scenario)
    {
        Assert.True(EngagementBattleBuilder.TryBuild(
            scenario.Field, scenario.Battle, out var preparation, out _, scenario.Diplomacy));
        return preparation!;
    }

    private static void Relocate(
        EngagementBattleBuildResult built, CompanyDeployment deployment, BattleSector destination)
    {
        deployment.ApplyMovementArrival(destination, deployment.Role, isInTransit: false);
        built.Map.RelocateCompany(deployment, destination, built.Layout.GetCellCenter(destination));
    }

    [Fact]
    public void CompanyAndBattalionReportsFollowHierarchyWithExactMinutes()
    {
        var s = CreateManualScenario(withRegiment: true);
        var cNode = s.Network.ForCompany(s.Company);
        var bNode = s.Network.ForBattalion(s.Battalion);
        var rNode = s.Network.ForRegiment(s.Regiment!);
        var dNode = s.Network.ForDivision(s.Friendly);

        s.Network.AddDirectedLink(cNode, bNode, TacticalCommunicationMedium.Courier, delayMinutes: 12);
        s.Network.AddDirectedLink(bNode, rNode, TacticalCommunicationMedium.Courier, delayMinutes: 18);
        s.Network.AddDirectedLink(rNode, dNode, TacticalCommunicationMedium.FieldTelephone, delayMinutes: 25);
        // Un lien direct plus rapide existe, mais la chaîne hiérarchique passe par le régiment.
        s.Network.AddDirectedLink(bNode, dNode, TacticalCommunicationMedium.Radio, delayMinutes: 5);

        var companySnap = CompanySnapshot(s, hour: 1);
        Assert.True(s.Relay.PublishCompanyStatus(s.Company, companySnap, currentMinute: 60));
        Assert.Equal(1, s.Relay.PendingMessageCount);

        s.Relay.Step(71);
        Assert.Empty(s.Relay.GetBattalionCompanyReports(s.Battalion));
        Assert.Empty(s.Relay.GetRegimentCompanyReports(s.Regiment!));
        Assert.Empty(s.Relay.GetDivisionCompanyReports(s.Friendly));

        s.Relay.Step(72);
        var atBattalion = Assert.Single(s.Relay.GetBattalionCompanyReports(s.Battalion));
        Assert.Equal(72L, atBattalion.ReceivedMinute);
        Assert.Equal(companySnap, atBattalion.Snapshot);
        Assert.Empty(s.Relay.GetRegimentCompanyReports(s.Regiment!));
        Assert.Empty(s.Relay.GetDivisionCompanyReports(s.Friendly));

        s.Relay.Step(89);
        Assert.Empty(s.Relay.GetRegimentCompanyReports(s.Regiment!));
        Assert.Empty(s.Relay.GetDivisionCompanyReports(s.Friendly));

        s.Relay.Step(90);
        var atRegiment = Assert.Single(s.Relay.GetRegimentCompanyReports(s.Regiment!));
        Assert.Equal(90L, atRegiment.ReceivedMinute);
        Assert.Equal(companySnap, atRegiment.Snapshot);
        Assert.Empty(s.Relay.GetDivisionCompanyReports(s.Friendly));

        s.Relay.Step(114);
        Assert.Empty(s.Relay.GetDivisionCompanyReports(s.Friendly));

        // Un saut de minutes conserve la minute simulée exacte de réception (115, pas 130).
        s.Relay.Step(130);
        Assert.True(s.Relay.TryGetDivisionCompanyReport(s.Friendly, s.Company, out var atDivision));
        Assert.Equal(115L, atDivision!.ReceivedMinute);
        Assert.Equal(companySnap, atDivision.Snapshot);
        Assert.Equal(3L, s.Relay.DeliveredHopCount);
        Assert.Equal(0L, s.Relay.DirectFallbackHopCount);

        // Rapport de bataillon : Bataillon -> Régiment -> Division.
        var battalionSnap = BattalionSnapshot(s, hour: 2, withdrawal: TacticalBattalionWithdrawalStatus.Completed);
        Assert.True(battalionSnap.HasWithdrawn);
        Assert.True(s.Relay.PublishBattalionStatus(s.Battalion, battalionSnap, currentMinute: 130));

        s.Relay.Step(147);
        Assert.Empty(s.Relay.GetRegimentBattalionReports(s.Regiment!));
        Assert.Empty(s.Relay.GetDivisionBattalionReports(s.Friendly));

        s.Relay.Step(148);
        var regReport = Assert.Single(s.Relay.GetRegimentBattalionReports(s.Regiment!));
        Assert.Equal(148L, regReport.ReceivedMinute);
        Assert.Equal(battalionSnap, regReport.Snapshot);
        Assert.Empty(s.Relay.GetDivisionBattalionReports(s.Friendly));

        s.Relay.Step(200);
        Assert.True(s.Relay.TryGetDivisionBattalionReport(s.Friendly, s.Battalion, out var divReport));
        Assert.Equal(173L, divReport!.ReceivedMinute);
        Assert.Equal(battalionSnap, divReport.Snapshot);
        Assert.Equal(0L, s.Relay.DirectFallbackHopCount);
        Assert.Equal(0, s.Relay.PendingMessageCount);
    }

    [Fact]
    public void MissingIntermediateEchelonsFallBackDirectlyAsException()
    {
        // Cas 1 : aucun régiment affecté -> saut direct Bataillon -> Division.
        var noRegiment = CreateManualScenario(withRegiment: false);
        var c1 = noRegiment.Network.ForCompany(noRegiment.Company);
        var b1 = noRegiment.Network.ForBattalion(noRegiment.Battalion);
        var d1 = noRegiment.Network.ForDivision(noRegiment.Friendly);
        noRegiment.Network.AddDirectedLink(c1, b1, TacticalCommunicationMedium.Courier, delayMinutes: 10);
        noRegiment.Network.AddDirectedLink(b1, d1, TacticalCommunicationMedium.Courier, delayMinutes: 30);

        Assert.True(noRegiment.Relay.PublishCompanyStatus(
            noRegiment.Company, CompanySnapshot(noRegiment, hour: 1), currentMinute: 60));
        noRegiment.Relay.Step(120);

        Assert.Equal(70L, Assert.Single(noRegiment.Relay.GetBattalionCompanyReports(noRegiment.Battalion)).ReceivedMinute);
        Assert.True(noRegiment.Relay.TryGetDivisionCompanyReport(noRegiment.Friendly, noRegiment.Company, out var cDiv1));
        Assert.Equal(100L, cDiv1!.ReceivedMinute);
        Assert.Equal(1L, noRegiment.Relay.DirectFallbackHopCount);

        Assert.True(noRegiment.Relay.PublishBattalionStatus(
            noRegiment.Battalion, BattalionSnapshot(noRegiment, hour: 2), currentMinute: 120));
        noRegiment.Relay.Step(180);
        Assert.True(noRegiment.Relay.TryGetDivisionBattalionReport(noRegiment.Friendly, noRegiment.Battalion, out var bDiv1));
        Assert.Equal(150L, bDiv1!.ReceivedMinute);
        Assert.Equal(2L, noRegiment.Relay.DirectFallbackHopCount);

        // Cas 2 : nœud bataillon absent du réseau -> saut d'exception Compagnie -> Régiment -> Division.
        var noBattalionNode = CreateManualScenario(withRegiment: true, createBattalionNode: false, createRegimentNode: true);
        var c2 = noBattalionNode.Network.ForCompany(noBattalionNode.Company);
        var r2 = noBattalionNode.Network.ForRegiment(noBattalionNode.Regiment!);
        var d2 = noBattalionNode.Network.ForDivision(noBattalionNode.Friendly);
        noBattalionNode.Network.AddDirectedLink(c2, r2, TacticalCommunicationMedium.Courier, delayMinutes: 15);
        noBattalionNode.Network.AddDirectedLink(r2, d2, TacticalCommunicationMedium.Courier, delayMinutes: 20);

        Assert.True(noBattalionNode.Relay.PublishCompanyStatus(
            noBattalionNode.Company, CompanySnapshot(noBattalionNode, hour: 1), currentMinute: 60));
        noBattalionNode.Relay.Step(120);

        Assert.Equal(75L, Assert.Single(noBattalionNode.Relay.GetRegimentCompanyReports(noBattalionNode.Regiment!)).ReceivedMinute);
        Assert.True(noBattalionNode.Relay.TryGetDivisionCompanyReport(noBattalionNode.Friendly, noBattalionNode.Company, out var cDiv2));
        Assert.Equal(95L, cDiv2!.ReceivedMinute);
        Assert.Equal(1L, noBattalionNode.Relay.DirectFallbackHopCount);

        // Cas 3 : nœuds bataillon et régiment absents du réseau -> saut d'exception Compagnie -> Division.
        var directOnly = CreateManualScenario(withRegiment: true, createBattalionNode: false, createRegimentNode: false);
        var c3 = directOnly.Network.ForCompany(directOnly.Company);
        var d3 = directOnly.Network.ForDivision(directOnly.Friendly);
        directOnly.Network.AddDirectedLink(c3, d3, TacticalCommunicationMedium.Courier, delayMinutes: 40);

        Assert.True(directOnly.Relay.PublishCompanyStatus(
            directOnly.Company, CompanySnapshot(directOnly, hour: 1), currentMinute: 60));
        directOnly.Relay.Step(120);

        Assert.True(directOnly.Relay.TryGetDivisionCompanyReport(directOnly.Friendly, directOnly.Company, out var cDiv3));
        Assert.Equal(100L, cDiv3!.ReceivedMinute);
        Assert.Equal(1L, directOnly.Relay.DirectFallbackHopCount);
    }

    [Fact]
    public void BrokenLinkToExistingEchelonBlocksWithoutBypassAndAllowsRetryAfterRepair()
    {
        var s = CreateManualScenario(withRegiment: true);
        var bNode = s.Network.ForBattalion(s.Battalion);
        var rNode = s.Network.ForRegiment(s.Regiment!);
        var dNode = s.Network.ForDivision(s.Friendly);

        var bToR = s.Network.AddDirectedLink(bNode, rNode, TacticalCommunicationMedium.Courier, delayMinutes: 15);
        var rToD = s.Network.AddDirectedLink(rNode, dNode, TacticalCommunicationMedium.Courier, delayMinutes: 20);
        // Lien direct opérationnel : ne doit jamais court-circuiter un régiment existant.
        s.Network.AddDirectedLink(bNode, dNode, TacticalCommunicationMedium.Radio, delayMinutes: 5);

        s.Network.SetOperational(bToR, false);
        var firstSnap = BattalionSnapshot(s, hour: 1);
        Assert.False(s.Relay.PublishBattalionStatus(s.Battalion, firstSnap, currentMinute: 60));
        Assert.Equal(1L, s.Relay.RoutingFailureCount);
        Assert.Equal(0L, s.Relay.DirectFallbackHopCount);
        Assert.Equal(0, s.Relay.PendingMessageCount);

        // Après réparation, le rapport de la même heure 1 peut être publié.
        s.Network.SetOperational(bToR, true);
        Assert.True(s.Relay.PublishBattalionStatus(s.Battalion, firstSnap, currentMinute: 60));
        s.Relay.Step(100);
        Assert.True(s.Relay.TryGetDivisionBattalionReport(s.Friendly, s.Battalion, out var divFirst));
        Assert.Equal(95L, divFirst!.ReceivedMinute);

        // Coupure en vol du lien Régiment -> Division pour le second rapport.
        var secondSnap = BattalionSnapshot(s, hour: 2, withdrawal: TacticalBattalionWithdrawalStatus.Completed);
        Assert.True(s.Relay.PublishBattalionStatus(s.Battalion, secondSnap, currentMinute: 120));
        s.Relay.Step(135);
        Assert.Equal(2L, Assert.Single(s.Relay.GetRegimentBattalionReports(s.Regiment!)).Snapshot.ReportedHour);
        Assert.Equal(1, s.Relay.PendingMessageCount);

        s.Network.SetOperational(rToD, false);
        s.Relay.Step(200);
        Assert.Equal(1L, s.Relay.DroppedHopCount);
        Assert.True(s.Relay.TryGetDivisionBattalionReport(s.Friendly, s.Battalion, out var stillFirst));
        Assert.Equal(1L, stillFirst!.Snapshot.ReportedHour);
    }

    [Fact]
    public void OlderPacketIsIgnoredAndZeroPersonnelCompanyRemainsGhost()
    {
        var s = CreateManualScenario(withRegiment: true);
        var cNode = s.Network.ForCompany(s.Company);
        var bNode = s.Network.ForBattalion(s.Battalion);
        var rNode = s.Network.ForRegiment(s.Regiment!);
        var dNode = s.Network.ForDivision(s.Friendly);

        s.Network.AddDirectedLink(cNode, bNode, TacticalCommunicationMedium.Courier, delayMinutes: 5);
        s.Network.AddDirectedLink(bNode, rNode, TacticalCommunicationMedium.Courier, delayMinutes: 80);
        s.Network.AddDirectedLink(rNode, dNode, TacticalCommunicationMedium.FieldTelephone, delayMinutes: 10);

        // Paquets H1 sur le lien lent Bataillon -> Régiment (80 min).
        var companyH1 = CompanySnapshot(s, hour: 1, available: 90);
        var battalionH1 = BattalionSnapshot(s, hour: 1, available: 90);
        Assert.True(s.Relay.PublishCompanyStatus(s.Company, companyH1, currentMinute: 60));
        Assert.True(s.Relay.PublishBattalionStatus(s.Battalion, battalionH1, currentMinute: 60));
        s.Relay.Step(65); // Company H1 atteint le bataillon et part sur le lien lent (arrivée 145).

        // Lien rapide ajouté pour H2 : H2 arrive avant H1 au régiment et à la division.
        s.Network.AddDirectedLink(bNode, rNode, TacticalCommunicationMedium.FieldTelephone, delayMinutes: 2);
        var companyH2 = CompanySnapshot(s, hour: 2, available: 80);
        var battalionH2 = BattalionSnapshot(s, hour: 2, available: 80);
        Assert.True(s.Relay.PublishCompanyStatus(s.Company, companyH2, currentMinute: 120));
        Assert.True(s.Relay.PublishBattalionStatus(s.Battalion, battalionH2, currentMinute: 120));

        s.Relay.Step(137);
        Assert.Equal(2L, Assert.Single(s.Relay.GetRegimentCompanyReports(s.Regiment!)).Snapshot.ReportedHour);
        Assert.Equal(2L, Assert.Single(s.Relay.GetDivisionCompanyReports(s.Friendly)).Snapshot.ReportedHour);
        Assert.Equal(2L, Assert.Single(s.Relay.GetRegimentBattalionReports(s.Regiment!)).Snapshot.ReportedHour);
        Assert.Equal(2L, Assert.Single(s.Relay.GetDivisionBattalionReports(s.Friendly)).Snapshot.ReportedHour);
        Assert.Equal(2, s.Relay.PendingMessageCount); // Les deux paquets H1 lents sont encore en vol.

        long deliveredBeforeOld = s.Relay.DeliveredHopCount;
        s.Relay.Step(160);
        // Les deux paquets H1 arrivent au régiment (+2 sauts), sont ignorés et ne repartent pas à la division.
        Assert.Equal(deliveredBeforeOld + 2, s.Relay.DeliveredHopCount);
        Assert.Equal(2L, Assert.Single(s.Relay.GetRegimentCompanyReports(s.Regiment!)).Snapshot.ReportedHour);
        Assert.Equal(2L, Assert.Single(s.Relay.GetDivisionCompanyReports(s.Friendly)).Snapshot.ReportedHour);
        Assert.Equal(2L, Assert.Single(s.Relay.GetRegimentBattalionReports(s.Regiment!)).Snapshot.ReportedHour);
        Assert.Equal(2L, Assert.Single(s.Relay.GetDivisionBattalionReports(s.Friendly)).Snapshot.ReportedHour);

        // Présence fantôme : la compagnie perd tous ses hommes et ne peut plus émettre.
        EngagementBattleTestScenario.Empty(s.Company.Company);
        Assert.False(s.Relay.PublishCompanyStatus(s.Company, CompanySnapshot(s, hour: 3, available: 0), currentMinute: 180));
        Assert.False(s.Relay.PublishBattalionStatus(s.Battalion, BattalionSnapshot(s, hour: 3, available: 0), currentMinute: 180));

        s.Relay.Step(240);
        Assert.True(s.Relay.TryGetDivisionCompanyReport(s.Friendly, s.Company, out var ghostCompany));
        Assert.Equal(80, ghostCompany!.Snapshot.AvailablePersonnel);
        Assert.Equal(2L, ghostCompany.Snapshot.ReportedHour);
        Assert.True(s.Relay.TryGetDivisionBattalionReport(s.Friendly, s.Battalion, out var ghostBattalion));
        Assert.Equal(80, ghostBattalion!.Snapshot.AvailablePersonnel);
        Assert.Equal(2L, ghostBattalion.Snapshot.ReportedHour);
    }

    [Fact]
    public void CalmUnitsEmitNothingAndDivisionViewsStayIsolated()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(menPerCompany: 100, engine: engine, withRegiment: true);
        var built = scenario.System.AttachPreparedTacticalBattle(
            Prepare(scenario), new TacticalReactionMovementProfile(metersPerHour: 1_000_000));
        Assert.True(scenario.System.TryGetHourlyRegistration(scenario.Battle, out var registration));
        var orchestrator = registration!.Orchestrator;
        var relay = Assert.IsType<TacticalCommandStatusRelay>(orchestrator.CommandStatus);

        // H2 calme : aucun rapport publié, même pour les bataillons passant Unassigned -> Holding.
        engine.Tick();
        var phase = Assert.IsType<TacticalCommandStatusPhaseResult>(orchestrator.LastCommandStatusPhase);
        Assert.Equal(2L, phase.Hour);
        Assert.Equal(0, phase.CompanyReportsPublished);
        Assert.Equal(0, phase.BattalionReportsPublished);
        Assert.Equal(0, phase.DeliveredHops);
        Assert.Equal(0, relay.PendingMessageCount);
        Assert.Equal(0L, relay.Router.SearchCount);

        // Variation interne de cohésion dans la même bande (Healthy : 70 -> 73) sans perte ni mouvement.
        var quietCompany = built.Battle.GetBattalionDeployments(scenario.First.Battalions[0])[0];
        quietCompany.Company.Cohesion = 70.0;
        engine.Tick();
        var phase2 = Assert.IsType<TacticalCommandStatusPhaseResult>(orchestrator.LastCommandStatusPhase);
        Assert.Equal(3L, phase2.Hour);
        Assert.Equal(73.0, quietCompany.Company.Cohesion);
        Assert.Equal(0, phase2.CompanyReportsPublished);
        Assert.Equal(0, phase2.BattalionReportsPublished);
        Assert.Equal(0L, relay.Router.SearchCount);

        // Isolation entre camps : même après publication côté Second, First ne voit rien de Second.
        var secondBattalion = scenario.Second.Battalions[0];
        var secondCompany = built.Battle.GetBattalionDeployments(secondBattalion)[0];
        secondCompany.Company.Cohesion = 58.0; // Franchira Shaken -> Healthy (58 -> 61) à H4.
        engine.Tick(); // H4 : émis à min 240.
        engine.Tick(); // H5 : min 300 (Bataillon +20, Division +75 = 315 pas encore reçu).
        engine.Tick(); // H6 : min 360 -> reçu par Second.

        Assert.True(relay.TryGetDivisionCompanyReport(scenario.Second, secondCompany, out var secondReport));
        Assert.Equal(4L, secondReport!.Snapshot.ReportedHour);
        Assert.False(relay.TryGetDivisionCompanyReport(scenario.First, secondCompany, out _));
        Assert.False(relay.TryGetDivisionBattalionReport(scenario.First, secondBattalion, out _));
        Assert.Empty(relay.GetDivisionCompanyReports(scenario.First));

        // Division étrangère à la bataille rejetée par référence.
        var other = CreateManualScenario(withRegiment: true);
        Assert.Throws<InvalidOperationException>(() => relay.GetDivisionBattalionReports(other.Friendly));
        Assert.Throws<InvalidOperationException>(() => relay.TryGetDivisionBattalionReport(other.Friendly, other.Battalion, out _));

        // Aucune référence vers des objets militaires vivants dans les rapports exposés.
        Type[] liveTypes = [typeof(Company), typeof(CompanyDeployment), typeof(Battalion), typeof(Regiment), typeof(Division), typeof(BattleSector)];
        Type[] exposedTypes = [typeof(TacticalCompanyStatusSnapshot), typeof(TacticalCompanyStatusReport), typeof(TacticalBattalionStatusSnapshot), typeof(TacticalBattalionStatusReport)];
        foreach (var exposed in exposedTypes)
        {
            Assert.DoesNotContain(exposed.GetProperties(), p => liveTypes.Contains(p.PropertyType));
        }
    }

    [Fact]
    public void PreparedBattleRelaysWithdrawalAndReinforcementWithDelaysWhilePreservingInitiative()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(menPerCompany: 100, engine: engine, withRegiment: true);
        var built = scenario.System.AttachPreparedTacticalBattle(
            Prepare(scenario), new TacticalReactionMovementProfile(metersPerHour: 1_000_000));
        Assert.True(scenario.System.TryGetHourlyRegistration(scenario.Battle, out var registration));
        var orchestrator = registration!.Orchestrator;
        var relay = Assert.IsType<TacticalCommandStatusRelay>(orchestrator.CommandStatus);

        // Préparer First (avec régiment) et Second (sans régiment) sans réserve pour décrochage rapide.
        var firstBattalion = scenario.First.Battalions[0];
        var firstRegiment = firstBattalion.ParentRegiment!;
        var firstUnits = built.Battle.GetBattalionDeployments(firstBattalion);
        var firstReserve = Assert.Single(firstUnits, d => d.Role == CompanyDeploymentRole.Reserve);
        var firstFront = firstUnits.First(d => d.Role == CompanyDeploymentRole.FrontLine);
        Relocate(built, firstReserve, firstFront.Sector);
        firstReserve.ApplyMovementArrival(firstFront.Sector, CompanyDeploymentRole.FrontLine);

        var secondBattalion = scenario.Second.Battalions[0];
        Assert.Null(secondBattalion.ParentRegiment);
        var secondUnits = built.Battle.GetBattalionDeployments(secondBattalion);
        var secondReserve = Assert.Single(secondUnits, d => d.Role == CompanyDeploymentRole.Reserve);
        var secondFront = secondUnits.First(d => d.Role == CompanyDeploymentRole.FrontLine);
        Relocate(built, secondReserve, secondFront.Sector);
        secondReserve.ApplyMovementArrival(secondFront.Sector, CompanyDeploymentRole.FrontLine);

        // Renfort ami avec régiment qui rejoindra la bataille à H2.
        var reinforcement = EngagementBattleTestScenario.Formation(
            scenario.Border, scenario.Red, menPerCompany: 20, companiesPerBattalion: 1, withRegiment: true);
        engine.AddDivision(reinforcement);
        Assert.True(reinforcement.TryStartMovement(scenario.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));

        engine.Tick(); // H2 : admission du renfort + déploiement de sa compagnie.
        var reinforcementBattalion = reinforcement.Battalions[0];
        var reinforcementRegiment = reinforcementBattalion.ParentRegiment!;
        var reinforcementUnit = Assert.Single(built.Battle.GetBattalionDeployments(reinforcementBattalion));
        // L'index incrémental du réseau reconnaît immédiatement le bataillon/régiment nouvellement déployé.
        Assert.Equal(TacticalCommunicationNodeKind.Battalion, relay.Network.ForBattalion(reinforcementBattalion).Kind);
        Assert.Equal(TacticalCommunicationNodeKind.Regiment, relay.Network.ForRegiment(reinforcementRegiment).Kind);

        // À H3, la compagnie de renfort franchit Shaken -> Healthy (58 -> 61) et First/Second subissent leur 1re heure critique.
        // Cohésion 10 -> 13 -> 16 -> 19 reste dans la bande Critical (< 30) : les rapports de firstFront à H4 et H5
        // proviennent donc uniquement du départ en transit puis de l'arrivée en réserve.
        reinforcementUnit.Company.Cohesion = 58.0;
        foreach (var u in firstUnits) u.Company.Cohesion = 10.0;
        foreach (var u in secondUnits) u.Company.Cohesion = 10.0;
        engine.Tick(); // H3 (min 180)

        // Aucune livraison instantanée à H3.
        Assert.Empty(relay.GetBattalionCompanyReports(reinforcementBattalion));
        Assert.False(relay.TryGetDivisionCompanyReport(reinforcement, reinforcementUnit, out _));
        Assert.False(relay.TryGetDivisionBattalionReport(scenario.First, firstBattalion, out _));
        Assert.False(relay.TryGetDivisionBattalionReport(scenario.Second, secondBattalion, out _));

        // À H4 (min 240) : 2e heure critique (13 -> 16 < 30) -> décrochage autonome des deux bataillons (initiative locale).
        engine.Tick(); // H4 (min 240)

        Assert.Equal(TacticalBattalionWithdrawalStatus.Withdrawing, orchestrator.GetBattalionWithdrawalStatus(firstBattalion));
        Assert.Equal(TacticalBattalionWithdrawalStatus.Withdrawing, orchestrator.GetBattalionWithdrawalStatus(secondBattalion));

        // Rapport de compagnie du renfort (émis à H3 = 180) : Bataillon (+20 = 200) et Régiment (+45 = 225) l'ont à H4,
        // mais la Division (+75 = 255) ne l'a PAS encore à H4 !
        Assert.Equal(200L, Assert.Single(relay.GetBattalionCompanyReports(reinforcementBattalion)).ReceivedMinute);
        Assert.Equal(225L, Assert.Single(relay.GetRegimentCompanyReports(reinforcementRegiment)).ReceivedMinute);
        Assert.False(relay.TryGetDivisionCompanyReport(reinforcement, reinforcementUnit, out _));

        // À H4, le QG divisionnaire ne sait pas encore que le bataillon vient de passer Withdrawing à H4 :
        // il reçoit seulement l'état Threatened de H3 (180 + 55 = 235).
        Assert.True(relay.TryGetDivisionBattalionReport(scenario.First, firstBattalion, out var firstAtH4));
        Assert.Equal(3L, firstAtH4!.Snapshot.ReportedHour);
        Assert.Equal(235L, firstAtH4.ReceivedMinute);
        Assert.Equal(TacticalBattalionWithdrawalStatus.Idle, firstAtH4.Snapshot.WithdrawalStatus);

        // H5 (min 300) : les deux bataillons arrivent en zone arrière (Completed à H5).
        engine.Tick(); // H5 (min 300)
        Assert.Equal(TacticalBattalionWithdrawalStatus.Completed, orchestrator.GetBattalionWithdrawalStatus(firstBattalion));
        Assert.Equal(TacticalBattalionWithdrawalStatus.Completed, orchestrator.GetBattalionWithdrawalStatus(secondBattalion));

        // La compagnie de front (déjà Critical depuis H3) a signalé son départ en transit à H4 (reçu par le bataillon à 260).
        var frontTransitAtBattalion = Assert.Single(
            relay.GetBattalionCompanyReports(firstBattalion),
            r => r.Snapshot.CompanyId == firstFront.Company.Id);
        Assert.Equal(4L, frontTransitAtBattalion.Snapshot.ReportedHour);
        Assert.Equal(260L, frontTransitAtBattalion.ReceivedMinute);
        Assert.True(frontTransitAtBattalion.Snapshot.IsInTransit);

        // La division du renfort reçoit enfin le rapport de compagnie de H3 à la minute 255.
        Assert.True(relay.TryGetDivisionCompanyReport(reinforcement, reinforcementUnit, out var reinforcementDivReport));
        Assert.Equal(3L, reinforcementDivReport!.Snapshot.ReportedHour);
        Assert.Equal(255L, reinforcementDivReport.ReceivedMinute);
        Assert.Equal(TacticalCohesionBand.Healthy, reinforcementDivReport.Snapshot.CohesionBand);

        // À H5, les QG divisionnaires reçoivent Withdrawing (de H4, minute 240 + 55 = 295) et PAS encore Completed (de H5).
        Assert.Equal(265L, Assert.Single(relay.GetRegimentBattalionReports(firstRegiment)).ReceivedMinute);
        Assert.True(relay.TryGetDivisionBattalionReport(scenario.First, firstBattalion, out var firstAtH5));
        Assert.Equal(4L, firstAtH5!.Snapshot.ReportedHour);
        Assert.Equal(295L, firstAtH5.ReceivedMinute);
        Assert.Equal(TacticalBattalionWithdrawalStatus.Withdrawing, firstAtH5.Snapshot.WithdrawalStatus);
        Assert.False(firstAtH5.Snapshot.HasWithdrawn);

        // H6 (min 360) : les deux divisions reçoivent Completed (émis à H5 = 300, reçu à 355).
        engine.Tick(); // H6 (min 360)
        // L'arrivée de firstFront en réserve à H5 (sans changement de bande) a été reçue par son bataillon à 320.
        var frontArrivedAtBattalion = Assert.Single(
            relay.GetBattalionCompanyReports(firstBattalion),
            r => r.Snapshot.CompanyId == firstFront.Company.Id);
        Assert.Equal(5L, frontArrivedAtBattalion.Snapshot.ReportedHour);
        Assert.Equal(320L, frontArrivedAtBattalion.ReceivedMinute);
        Assert.Equal(CompanyDeploymentRole.Reserve, frontArrivedAtBattalion.Snapshot.Role);
        Assert.False(frontArrivedAtBattalion.Snapshot.IsInTransit);

        Assert.True(relay.TryGetDivisionBattalionReport(scenario.First, firstBattalion, out var firstAtH6));
        Assert.Equal(5L, firstAtH6!.Snapshot.ReportedHour);
        Assert.Equal(355L, firstAtH6.ReceivedMinute);
        Assert.True(firstAtH6.Snapshot.HasWithdrawn);

        Assert.True(relay.TryGetDivisionBattalionReport(scenario.Second, secondBattalion, out var secondAtH6));
        Assert.Equal(5L, secondAtH6!.Snapshot.ReportedHour);
        Assert.Equal(355L, secondAtH6.ReceivedMinute);
        Assert.True(secondAtH6.Snapshot.HasWithdrawn);
        Assert.True(relay.DirectFallbackHopCount > 0);
    }

    [Fact]
    public void CasualtyWithoutCohesionBandChangeTriggersCompanyStatusReport()
    {
        var s = CreateManualScenario(withRegiment: true);
        var relay = TacticalCommandStatusRelay.CreateDefault(s.Battle);

        // 1 blessé sur 100 hommes : la cohésion reste dans Healthy (100 -> 98,5), mais la perte déclenche le rapport.
        var loss = new PersonnelCasualtyReport(KilledInAction: 0, WoundedInAction: 1, MissingOrCaptured: 0);
        s.Company.Company.Composition!.Manpower.ApplyCasualties(loss);
        var casualties = new TacticalCasualtyPhaseResult(
            Hour: 1,
            Companies: [new TacticalCompanyCasualtyApplication(s.Company, loss, AvailableBefore: 100, AvailableAfter: 99)]);
        var cohesion = new TacticalCohesionPhaseResult(
            Hour: 1,
            Companies: [new TacticalCohesionCompanyReport(s.Company, 100.0, 1.5, 0.0, 0.0, 98.5)]);
        s.Company.Company.Cohesion = 98.5;

        var phase = relay.ProcessHour(
            hour: 1,
            casualties: casualties,
            cohesionPhase: cohesion,
            movementPhase: null,
            pendingMovements: null,
            battalionAssessments: Array.Empty<TacticalBattalionAssessment>(),
            reactionPhase: null,
            withdrawalPhase: null,
            getWithdrawalStatus: _ => TacticalBattalionWithdrawalStatus.Idle,
            assessmentProfile: null);

        Assert.Equal(1, phase.CompanyReportsPublished);
        Assert.Equal(0, phase.DeliveredHops);
        Assert.False(relay.TryGetDivisionCompanyReport(s.Friendly, s.Company, out _));

        relay.Step(135); // 60 + 20 + 25 + 30 = 135
        Assert.True(relay.TryGetDivisionCompanyReport(s.Friendly, s.Company, out var report));
        Assert.Equal(99, report!.Snapshot.AvailablePersonnel);
        Assert.Equal(TacticalCohesionBand.Healthy, report.Snapshot.CohesionBand);
        Assert.Equal(135L, report.ReceivedMinute);
    }
}