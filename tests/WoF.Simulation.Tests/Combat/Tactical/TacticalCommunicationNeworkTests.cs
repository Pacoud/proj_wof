
using WoF.Simulation.Diplomacy;
using WoF.Simulation.Military;
using WoF.Simulation.Military.Combat;
using WoF.Simulation.Military.Combat.Tactical;
using WoF.Simulation.Military.Composition;
using WoF.Simulation.Military.Organization;
using WoF.Simulation.World;

namespace WoF.Simulation.Tests.Combat.Tactical;

public sealed class TacticalCommunicationNetworkTests
{
    private sealed record Scenario(
        TacticalBattle Battle,
        TacticalPerceptionState Perception,
        TacticalCommunicationNetwork Network,
        TacticalMessageRouter Router,
        TacticalNetworkIntelligenceRelay Relay,
        CompanyDeployment Source,
        CompanyDeployment NeighborCompany,
        CompanyDeployment Enemy,
        Battalion BattalionA,
        Battalion BattalionB,
        Division French,
        Division German,
        TacticalCommunicationNode CompanyNode,
        TacticalCommunicationNode BattalionNode,
        TacticalCommunicationNode DivisionNode,
        TacticalCommunicationNode NeighborNode,
        TacticalCommunicationLink Radio,
        TacticalCommunicationLink Courier);

    private static Division MakeDivision(
        string name,
        Country country,
        Province province,
        int battalions,
        bool regimental = false)
    {
        var division = new Division(
            name,
            province,
            fuel: 100,
            ammunition: 100,
            country: country,
            composition: new DivisionComposition(
                manpower: battalions * 100,
                infantryEquipment: 0,
                artillery: 0,
                tanks: 0));

        var regiment = regimental ? new Regiment(1, "Régiment 1") : null;

        for (int i = 1; i <= battalions; i++)
        {
            var battalion = new Battalion(
                i,
                $"Bataillon {i}",
                BattalionType.Infantry);

            battalion.AddCompany(new Company(
                1,
                "Compagnie",
                CompanyType.Infantry,
                new CompanyComposition(manpower: 100)));

            if (regiment is null)
                division.AddBattalion(battalion);
            else
                regiment.AddBattalion(battalion);
        }

        if (regiment is not null)
            division.AddRegiment(regiment);

        division.EnableHierarchicalResources();
        return division;
    }

    private static Scenario CreateScenario(bool regimental = false)
    {
        var france = new Country(1, "France");
        var germany = new Country(2, "Germany");
        var province = new Province(1, "Battle");

        var french = MakeDivision(
            "France", france, province, 2, regimental);

        var german = MakeDivision(
            "Germany", germany, province, 1, regimental);

        var diplomacy = new DiplomacySystem();
        diplomacy.DeclareWar(france, germany);

        var engagements = new EngagementSystem(diplomacy);

        engagements.DetectProvinceEngagements(
            new[] { french, german },
            currentHour: 1);

        var engagement = Assert.Single(
            engagements.ActiveEngagements);

        var field = new TacticalBattlefield();
        var sector = new BattleSector(
            1, "Village", TerrainType.Urban);

        field.AddSector(sector);

        var battle = new TacticalBattle(
            engagement, field);

        var battalionA = french.Battalions[0];
        var battalionB = french.Battalions[1];

        var source = battle.DeployCompany(
            battalionA.Companies[0],
            sector,
            CompanyDeploymentRole.FrontLine);

        var neighbor = battle.DeployCompany(
            battalionB.Companies[0],
            sector,
            CompanyDeploymentRole.FrontLine);

        var enemy = battle.DeployCompany(
            german.Battalions[0].Companies[0],
            sector,
            CompanyDeploymentRole.FrontLine);

        var perception = new TacticalPerceptionState(
            battle);

        var network = new TacticalCommunicationNetwork(
            battle);

        var companyNode = network.ForCompany(source);
        var battalionNode = network.ForBattalion(battalionA);
        var divisionNode = network.ForDivision(french);
        var neighborNode = network.ForBattalion(battalionB);

        var radio = network.AddDirectedLink(
            companyNode,
            battalionNode,
            TacticalCommunicationMedium.Radio,
            delayMinutes: 5);

        var courier = network.AddDirectedLink(
            companyNode,
            battalionNode,
            TacticalCommunicationMedium.Courier,
            delayMinutes: 40);

        network.AddDirectedLink(
            battalionNode,
            divisionNode,
            TacticalCommunicationMedium.Radio,
            delayMinutes: 10);

        network.AddDirectedLink(
            battalionNode,
            neighborNode,
            TacticalCommunicationMedium.Radio,
            delayMinutes: 3);

        var router = new TacticalMessageRouter(network);

        var relay = new TacticalNetworkIntelligenceRelay(
            battle,
            perception,
            network,
            router);

        return new Scenario(
            battle,
            perception,
            network,
            router,
            relay,
            source,
            neighbor,
            enemy,
            battalionA,
            battalionB,
            french,
            german,
            companyNode,
            battalionNode,
            divisionNode,
            neighborNode,
            radio,
            courier);
    }

    private static TacticalEnemyContactReport Observe(
        Scenario s,
        long hour)
    {
        s.Perception.Apply(hour, new[]
        {
            new TacticalObservationEvent(
                s.Source,
                s.Enemy,
                new TacticalPoint(120, 20, 100),
                ObservedSectorId: 1,
                KnowledgeLevel: TacticalKnowledgeLevel.Located,
                PositionUncertaintyMeters: 40)
        });

        return Assert.Single(
            s.Perception.GetReports(s.Source));
    }

    [Fact]
    public void Router_PrefersFastestLinkAndCachesResult()
    {
        var s = CreateScenario();

        var fastest = Assert.IsType<TacticalCommunicationRoute>(
            s.Router.FindRoute(
                s.CompanyNode,
                s.BattalionNode));

        Assert.Equal(5L, fastest.TotalMinutes);
        Assert.Same(s.Radio, Assert.Single(fastest.Hops));

        long searches = s.Router.SearchCount;

        var repeated = s.Router.FindRoute(
            s.CompanyNode,
            s.BattalionNode);

        Assert.Same(fastest, repeated);
        Assert.Equal(searches, s.Router.SearchCount);
        Assert.True(s.Router.CacheHitCount >= 1);

        // Coupure de la radio : recalcul du chemin.
        s.Network.SetOperational(s.Radio, false);

        var alternative = Assert.IsType<TacticalCommunicationRoute>(
            s.Router.FindRoute(
                s.CompanyNode,
                s.BattalionNode));

        Assert.Equal(40L, alternative.TotalMinutes);
        Assert.Same(s.Courier, Assert.Single(alternative.Hops));
        Assert.Equal(searches + 1, s.Router.SearchCount);
    }

    private static TacticalCommunicationLink ConnectRegiment(
        Scenario scenario, Regiment regiment, int ingressDelayMinutes = 7)
    {
        var node = scenario.Network.ForRegiment(regiment);
        var ingress = scenario.Network.AddDirectedLink(
            scenario.BattalionNode, node, TacticalCommunicationMedium.Courier, ingressDelayMinutes);
        scenario.Network.AddDirectedLink(
            node, scenario.DivisionNode, TacticalCommunicationMedium.FieldTelephone, delayMinutes: 10);
        return ingress;
    }

    [Fact]
    public void RegimentalReportReachesEachRecipientAtItsOwnMinute()
    {
        var s = CreateScenario(regimental: true);
        var regiment = s.BattalionA.ParentRegiment!;
        var ingress = ConnectRegiment(s, regiment);

        // Le trajet direct existe et arriverait à la division à la minute 75.
        var directRoute = Assert.IsType<TacticalCommunicationRoute>(
            s.Router.FindRoute(s.BattalionNode, s.DivisionNode));
        Assert.Same(s.DivisionNode, Assert.Single(directRoute.Hops).To);
        Assert.Equal(10L, directRoute.TotalMinutes);
        Assert.Equal(TacticalCommunicationNodeKind.Regiment, ingress.To.Kind);

        var observed = Observe(s, hour: 1);
        Assert.True(s.Relay.Publish(s.Source, observed, currentMinute: 60));
        s.Relay.Step(64);
        Assert.Empty(s.Relay.GetBattalionReports(s.BattalionA));
        Assert.Empty(s.Relay.GetRegimentReports(regiment));
        Assert.Empty(s.Relay.GetDivisionReports(s.French));

        s.Relay.Step(65);
        var battalionReport = Assert.Single(s.Relay.GetBattalionReports(s.BattalionA));
        Assert.Equal(65L, battalionReport.ReceivedMinute);
        Assert.Equal(s.BattalionA.Id, battalionReport.SourceBattalionId);
        Assert.Equal(s.Source.Company.Id, battalionReport.SourceCompanyId);
        Assert.Equal(observed with
        {
            IsCurrentlyObserved = false,
            CurrentObservationLevel = null,
            CurrentObservedSectorId = null
        }, battalionReport.Contact);

        s.Relay.Step(71);
        Assert.Empty(s.Relay.GetRegimentReports(regiment));
        Assert.Empty(s.Relay.GetDivisionReports(s.French));
        s.Relay.Step(72);
        Assert.Equal(battalionReport with { ReceivedMinute = 72 },
            Assert.Single(s.Relay.GetRegimentReports(regiment)));
        Assert.Empty(s.Relay.GetRegimentReports(s.Enemy.Company.ParentBattalion!.ParentRegiment!));

        s.Relay.Step(81);
        Assert.Empty(s.Relay.GetDivisionReports(s.French));
        s.Relay.Step(82);
        Assert.Equal(battalionReport with { ReceivedMinute = 82 },
            Assert.Single(s.Relay.GetDivisionReports(s.French)));
        Assert.Equal(3L, s.Relay.DeliveredHopCount);
        Assert.Equal(0, s.Relay.PendingMessageCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RegimentalLinkFailureDoesNotUseTheDirectDivisionLink(bool interruptedInFlight)
    {
        var s = CreateScenario(regimental: true);
        var regiment = s.BattalionA.ParentRegiment!;
        var ingress = ConnectRegiment(s, regiment);
        var observed = Observe(s, hour: 1);
        Assert.True(s.Relay.Publish(s.Source, observed, currentMinute: 60));

        if (interruptedInFlight)
            s.Relay.Step(65);

        s.Network.SetOperational(ingress, false);
        s.Relay.Step(100);

        Assert.Equal(65L, Assert.Single(s.Relay.GetBattalionReports(s.BattalionA)).ReceivedMinute);
        Assert.Empty(s.Relay.GetRegimentReports(regiment));
        Assert.Empty(s.Relay.GetDivisionReports(s.French));
        Assert.Equal(interruptedInFlight ? 1L : 0L, s.Relay.DroppedHopCount);
        Assert.Equal(interruptedInFlight ? 0L : 1L, s.Relay.RoutingFailureCount);
        Assert.Equal(0, s.Relay.PendingMessageCount);
    }

    [Fact]
    public void TransitThroughDivisionDoesNotDeliverTheRegimentalPacket()
    {
        var s = CreateScenario(regimental: true);
        var regiment = s.BattalionA.ParentRegiment!;
        var node = s.Network.ForRegiment(regiment);

        // Pour joindre le régiment, le premier paquet peut emprunter le nœud divisionnaire.
        s.Network.AddDirectedLink(s.DivisionNode, node,
            TacticalCommunicationMedium.Courier, delayMinutes: 50);
        s.Network.AddDirectedLink(node, s.DivisionNode,
            TacticalCommunicationMedium.FieldTelephone, delayMinutes: 10);
        Assert.True(s.Relay.Publish(s.Source, Observe(s, hour: 1), currentMinute: 60));

        s.Relay.Step(75);
        Assert.Equal(2L, s.Relay.DeliveredHopCount);
        Assert.Empty(s.Relay.GetDivisionReports(s.French));
        Assert.Empty(s.Relay.GetRegimentReports(regiment));

        s.Relay.Step(125);
        var regimentalReport = Assert.Single(s.Relay.GetRegimentReports(regiment));
        Assert.Equal(125L, regimentalReport.ReceivedMinute);
        Assert.Equal(1L, regimentalReport.Contact.LastObservedHour);
        Assert.Empty(s.Relay.GetDivisionReports(s.French));

        s.Relay.Step(135);
        Assert.Equal(regimentalReport with { ReceivedMinute = 135 },
            Assert.Single(s.Relay.GetDivisionReports(s.French)));
        Assert.Equal(4L, s.Relay.DeliveredHopCount);
    }

    [Fact]
    public void OlderPacketCannotReplaceOrLeaveTheRegimentAfterNewerReception()
    {
        var s = CreateScenario(regimental: true);
        var regiment = s.BattalionA.ParentRegiment!;
        var slow = ConnectRegiment(s, regiment, ingressDelayMinutes: 80);
        var first = Observe(s, hour: 1);
        Assert.True(s.Relay.Publish(s.Source, first, currentMinute: 60));
        s.Relay.Step(65);

        // Ce lien plus rapide sert au deuxième paquet. Le premier reste en transit.
        s.Network.AddDirectedLink(s.BattalionNode, slow.To,
            TacticalCommunicationMedium.FieldTelephone, delayMinutes: 2);
        var second = Observe(s, hour: 2);
        Assert.Equal(first.TrackId, second.TrackId);
        Assert.True(s.Relay.Publish(s.Source, second, currentMinute: 120));

        s.Relay.Step(137);
        var newer = Assert.Single(s.Relay.GetRegimentReports(regiment));
        Assert.Equal(127L, newer.ReceivedMinute);
        Assert.Equal(2L, newer.Contact.LastObservedHour);
        Assert.Equal(newer with { ReceivedMinute = 137 },
            Assert.Single(s.Relay.GetDivisionReports(s.French)));
        Assert.Equal(1, s.Relay.PendingMessageCount);

        s.Relay.Step(145);
        Assert.Equal(newer, Assert.Single(s.Relay.GetRegimentReports(regiment)));
        Assert.Equal(newer with { ReceivedMinute = 137 },
            Assert.Single(s.Relay.GetDivisionReports(s.French)));
        Assert.Equal(5L, s.Relay.DeliveredHopCount);
        Assert.Equal(0, s.Relay.PendingMessageCount);
    }

    [Fact]
    public void RegimentNodeRequiresTheExactRegimentRepresentedInThisBattle()
    {
        var s = CreateScenario(regimental: true);
        var friendly = s.BattalionA.ParentRegiment!;
        var opposing = s.Enemy.Company.ParentBattalion!.ParentRegiment!;
        Assert.Equal(friendly.Id, opposing.Id);

        var friendlyNode = s.Network.ForRegiment(friendly);
        Assert.Same(friendlyNode, s.Network.ForRegiment(friendly));
        Assert.NotSame(friendlyNode, s.Network.ForRegiment(opposing));
        Assert.Throws<InvalidOperationException>(() => s.Network.AddDirectedLink(
            friendlyNode, s.Network.ForDivision(s.German),
            TacticalCommunicationMedium.Courier, delayMinutes: 7));

        // Les deux divisions participent. Seul le régiment ami a ici un déploiement.
        var partialBattle = new TacticalBattle(s.Battle.Engagement, s.Battle.Battlefield);
        partialBattle.DeployCompany(s.Source.Company, s.Source.Sector, CompanyDeploymentRole.FrontLine);
        var partialNetwork = new TacticalCommunicationNetwork(partialBattle);
        Assert.Equal(TacticalCommunicationNodeKind.Regiment, partialNetwork.ForRegiment(friendly).Kind);
        Assert.Throws<InvalidOperationException>(() => partialNetwork.ForRegiment(opposing));

        var foreignScenario = CreateScenario(regimental: true);
        var foreign = foreignScenario.BattalionA.ParentRegiment!;
        Assert.Equal(friendly.Id, foreign.Id);
        Assert.Throws<InvalidOperationException>(() => s.Network.ForRegiment(foreign));
        Assert.Throws<InvalidOperationException>(() => s.Relay.GetRegimentReports(foreign));
    }

    [Fact]
    public void Message_ArrivesAtBattalionBeforeDivision()
    {
        var s = CreateScenario();

        var observed = Observe(s, hour: 1);

        Assert.True(
            s.Relay.Publish(s.Source, observed, currentMinute: 60));

        s.Relay.Step(64);

        Assert.Empty(
            s.Relay.GetBattalionReports(s.BattalionA));

        s.Relay.Step(65);

        var battalion = Assert.Single(
            s.Relay.GetBattalionReports(s.BattalionA));

        Assert.Equal(65L, battalion.ReceivedMinute);
        Assert.Equal(1L, battalion.Contact.LastObservedHour);
        Assert.False(battalion.Contact.IsCurrentlyObserved);

        s.Relay.Step(74);

        Assert.Empty(
            s.Relay.GetDivisionReports(s.French));

        s.Relay.Step(75);

        var division = Assert.Single(
            s.Relay.GetDivisionReports(s.French));

        Assert.Equal(75L, division.ReceivedMinute);
        Assert.Equal(1L, division.Contact.LastObservedHour);
        Assert.Equal(0, s.Relay.PendingMessageCount);
        Assert.Equal(2L, s.Relay.DeliveredHopCount);
    }

    [Fact]
    public void SkippedMinutes_PreserveSimulatedArrivalTimes()
    {
        var s = CreateScenario();

        var report = Observe(s, 1);
        s.Relay.Publish(s.Source, report, 60);

        // Le relais simule quand meme les deux etapes.
        s.Relay.Step(200);

        Assert.Equal(
            65L,
            Assert.Single(
                s.Relay.GetBattalionReports(s.BattalionA))
                .ReceivedMinute);

        Assert.Equal(
            75L,
            Assert.Single(
                s.Relay.GetDivisionReports(s.French))
                .ReceivedMinute);
    }

    [Fact]
    public void DestroyedInFlightLink_PreventsDelivery()
    {
        var s = CreateScenario();

        var report = Observe(s, 1);
        s.Relay.Publish(s.Source, report, 60);

        // Coupure avant l'arrivee du premier segment.
        s.Network.SetOperational(s.Radio, false);

        s.Relay.Step(65);

        Assert.Empty(
            s.Relay.GetBattalionReports(s.BattalionA));

        Assert.Empty(
            s.Relay.GetDivisionReports(s.French));

        Assert.Equal(1L, s.Relay.DroppedHopCount);

        // Nouvelle observation : le messager est utilise.
        var newReport = Observe(s, 2);

        Assert.True(s.Relay.Publish(
            s.Source, newReport, currentMinute: 120));

        s.Relay.Step(159);

        Assert.Empty(
            s.Relay.GetBattalionReports(s.BattalionA));

        s.Relay.Step(160);

        Assert.Equal(
            160L,
            Assert.Single(
                s.Relay.GetBattalionReports(s.BattalionA))
                .ReceivedMinute);

        s.Relay.Step(170);

        Assert.Equal(
            170L,
            Assert.Single(
                s.Relay.GetDivisionReports(s.French))
                .ReceivedMinute);
    }

    [Fact]
    public void MissingRoute_CanBeRetriedAfterRepair()
    {
        var s = CreateScenario();

        var report = Observe(s, 1);

        s.Network.SetOperational(s.Radio, false);
        s.Network.SetOperational(s.Courier, false);

        Assert.False(s.Relay.Publish(
            s.Source, report, 60));

        Assert.Equal(1L, s.Relay.RoutingFailureCount);
        Assert.Equal(0, s.Relay.PendingMessageCount);

        s.Network.SetOperational(s.Radio, true);

        Assert.True(s.Relay.Publish(
            s.Source, report, 60));

        Assert.False(s.Relay.Publish(
            s.Source, report, 60));

        s.Relay.Step(65);

        Assert.Single(
            s.Relay.GetBattalionReports(s.BattalionA));
    }

    [Fact]
    public void NeighborReceivesOnlyExplicitlySharedReport()
    {
        var s = CreateScenario();

        var report = Observe(s, 1);
        s.Relay.Publish(s.Source, report, 60);

        s.Relay.Step(65);

        Assert.Empty(
            s.Relay.GetBattalionReports(s.BattalionB));

        Assert.True(s.Relay.ShareWithBattalion(
            s.BattalionA,
            s.BattalionB,
            s.Source,
            report.TrackId,
            currentMinute: 65));

        s.Relay.Step(67);

        Assert.Empty(
            s.Relay.GetBattalionReports(s.BattalionB));

        s.Relay.Step(68);

        var shared = Assert.Single(
            s.Relay.GetBattalionReports(s.BattalionB));

        Assert.Equal(68L, shared.ReceivedMinute);
        Assert.Equal(
            report.LastObservedHour,
            shared.Contact.LastObservedHour);

        // Le message conserve l'origine amie initiale.
        Assert.Equal(
            s.BattalionA.Id,
            shared.SourceBattalionId);
    }

    [Fact]
    public void NoAutomaticSharingOrEnemyKnowledge()
    {
        var s = CreateScenario();

        var report = Observe(s, 1);
        s.Relay.Publish(s.Source, report, 60);
        s.Relay.Step(200);

        Assert.Empty(
            s.Relay.GetBattalionReports(s.BattalionB));

        Assert.Empty(
            s.Relay.GetDivisionReports(s.German));

        // Le renseignement diffuse n'est pas une
        // reference vers la compagnie ennemie reelle.
        Assert.DoesNotContain(
            typeof(TacticalNetworkReport).GetProperties(),
            p => p.PropertyType == typeof(CompanyDeployment));
    }

    [Fact]
    public void ForeignNodesAndEnemyLinks_AreRejected()
    {
        var s = CreateScenario();
        var other = CreateScenario();

        Assert.Throws<InvalidOperationException>(() =>
            s.Router.FindRoute(
                s.CompanyNode,
                other.BattalionNode));

        var enemyDivision =
            s.Network.ForDivision(s.German);

        Assert.Throws<InvalidOperationException>(() =>
            s.Network.AddDirectedLink(
                s.BattalionNode,
                enemyDivision,
                TacticalCommunicationMedium.Radio,
                5));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            s.Network.AddDirectedLink(
                s.CompanyNode,
                s.BattalionNode,
                TacticalCommunicationMedium.Radio,
                0));
    }

    [Fact]
    public void RoutingDoesNotModifyMilitaryResources()
    {
        var s = CreateScenario();

        var frenchBefore =
            s.French.GetCurrentResourceTotals();

        var germanBefore =
            s.German.GetCurrentResourceTotals();

        var observed = Observe(s, 1);

        s.Relay.Publish(s.Source, observed, 60);
        s.Relay.Step(200);

        Assert.Equal(
            frenchBefore,
            s.French.GetCurrentResourceTotals());

        Assert.Equal(
            germanBefore,
            s.German.GetCurrentResourceTotals());

        Assert.Equal(
            observed,
            Assert.Single(
                s.Perception.GetReports(s.Source)));

        Assert.Equal(3, s.Battle.Deployments.Count);
    }

    [Fact]
    public void RepublishingRequiresNewerObservation()
    {
        var s = CreateScenario();

        var first = Observe(s, 1);

        Assert.True(s.Relay.Publish(s.Source, first, 60));
        Assert.False(s.Relay.Publish(s.Source, first, 60));

        // Des pas repetes a la meme minute ne
        // redistribuent pas le meme message.
        s.Relay.Step(75);
        s.Relay.Step(75);

        var oldDivision = Assert.Single(
            s.Relay.GetDivisionReports(s.French));

        Assert.Equal(75L, oldDivision.ReceivedMinute);
        Assert.Equal(2L, s.Relay.DeliveredHopCount);

        // Une observation plus recente doit refaire
        // tout le trajet hierarchique.
        var second = Observe(s, 2);

        Assert.True(s.Relay.Publish(s.Source, second, 120));

        s.Relay.Step(125);

        var battalion = Assert.Single(
            s.Relay.GetBattalionReports(s.BattalionA));

        Assert.Equal(2L, battalion.Contact.LastObservedHour);
        Assert.Equal(125L, battalion.ReceivedMinute);

        // La division garde l'ancien rapport tant que
        // le second segment n'est pas arrive.
        Assert.Equal(
            1L,
            Assert.Single(
                s.Relay.GetDivisionReports(s.French))
                .Contact.LastObservedHour);

        s.Relay.Step(135);

        var newDivision = Assert.Single(
            s.Relay.GetDivisionReports(s.French));

        Assert.Equal(2L, newDivision.Contact.LastObservedHour);
        Assert.Equal(135L, newDivision.ReceivedMinute);

        // Le premier rapport recu reste une copie stable.
        Assert.Equal(1L, oldDivision.Contact.LastObservedHour);
    }

    [Fact]
    public void TwoCompaniesReportingSameEnemy_KeepSeparateTracks()
    {
        var s = CreateScenario();

        var neighborCompanyNode =
            s.Network.ForCompany(s.NeighborCompany);

        s.Network.AddDirectedLink(
            neighborCompanyNode,
            s.NeighborNode,
            TacticalCommunicationMedium.Radio,
            delayMinutes: 5);

        s.Network.AddDirectedLink(
            s.NeighborNode,
            s.DivisionNode,
            TacticalCommunicationMedium.Radio,
            delayMinutes: 10);

        TacticalObservationEvent Seen(CompanyDeployment observer) =>
            new(
                observer,
                s.Enemy,
                new TacticalPoint(120, 20, 100),
                ObservedSectorId: 1,
                KnowledgeLevel: TacticalKnowledgeLevel.Located,
                PositionUncertaintyMeters: 40);

        s.Perception.Apply(1, new[]
        {
            Seen(s.Source),
            Seen(s.NeighborCompany)
        });

        Assert.True(s.Relay.Publish(
            s.Source,
            Assert.Single(s.Perception.GetReports(s.Source)),
            60));

        Assert.True(s.Relay.Publish(
            s.NeighborCompany,
            Assert.Single(s.Perception.GetReports(s.NeighborCompany)),
            60));

        s.Relay.Step(75);

        var division = s.Relay.GetDivisionReports(s.French);

        Assert.Equal(2, division.Count);

        // Pas de fusion automatique de pistes provenant
        // d'observateurs distincts.
        Assert.NotEqual(
            division[0].Contact.TrackId,
            division[1].Contact.TrackId);

        Assert.Equal(1, division[0].SourceBattalionId);
        Assert.Equal(2, division[1].SourceBattalionId);

        // Les deux rapports concernent pourtant
        // la meme compagnie ennemie reelle.
        Assert.Equal(
            division[0].Contact.LastKnownPosition,
            division[1].Contact.LastKnownPosition);
    }
}
