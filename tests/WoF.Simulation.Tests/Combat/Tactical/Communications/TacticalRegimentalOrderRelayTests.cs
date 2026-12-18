using WoF.Simulation.Diplomacy;
using WoF.Simulation.Military;
using WoF.Simulation.Military.Combat;
using WoF.Simulation.Military.Combat.Tactical;
using WoF.Simulation.Military.Composition;
using WoF.Simulation.Military.Organization;
using WoF.Simulation.World;

namespace WoF.Simulation.Tests.Combat.Tactical;

public sealed class TacticalRegimentalOrderRelayTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OrderReachesEachRecipientAtItsScheduledMinute(bool catchUp)
    {
        var s = CreateScenario();
        var shortcut = Assert.IsType<TacticalCommunicationRoute>(
            s.Router.FindRoute(s.DivisionToRegiment.From, s.RegimentToBattalion.To));
        Assert.Equal(1L, shortcut.TotalMinutes);
        Assert.True(s.Relay.Issue(s.Order, currentMinute: 60));

        if (!catchUp)
        {
            s.Relay.Step(66);
            Assert.Null(s.Relay.GetRegimentReceivedMinute(s.Order.Regiment, s.Order));
            Assert.Null(s.Relay.TakeReceived(s.Order.Battalion));

            s.Relay.Step(67);
            Assert.Equal(67L, s.Relay.GetRegimentReceivedMinute(s.Order.Regiment, s.Order));
            Assert.Null(s.Relay.TakeReceived(s.Order.Battalion));

            s.Relay.Step(77);
            Assert.Null(s.Relay.TakeReceived(s.Order.Battalion));
        }

        s.Relay.Step(catchUp ? 90 : 78);
        Assert.Equal(67L, s.Relay.GetRegimentReceivedMinute(s.Order.Regiment, s.Order));
        Assert.Null(s.Relay.GetRegimentReceivedMinute(s.OtherOrder.Regiment, s.Order));
        Assert.Null(s.Relay.TakeReceived(s.OtherOrder.Battalion));

        var receipt = Assert.IsType<TacticalRegimentalOrderReceipt>(
            s.Relay.TakeReceived(s.Order.Battalion));
        Assert.Same(s.Order, receipt.Order);
        Assert.Same(s.Order.Sector, receipt.Order.Sector);
        Assert.Equal(67L, receipt.RegimentReceivedMinute);
        Assert.Equal(78L, receipt.BattalionReceivedMinute);
    }

    [Fact]
    public void TransitThroughTheBattalionDoesNotDeliverTheOrder()
    {
        var s = CreateScenario();
        s.Network.SetOperational(s.DivisionToRegiment, false);
        s.Network.AddDirectedLink(s.RegimentToBattalion.To, s.DivisionToRegiment.To,
            TacticalCommunicationMedium.Courier, delayMinutes: 6);

        Assert.True(s.Relay.Issue(s.Order, currentMinute: 60));
        s.Relay.Step(61);
        Assert.Null(s.Relay.GetRegimentReceivedMinute(s.Order.Regiment, s.Order));
        Assert.Null(s.Relay.TakeReceived(s.Order.Battalion));

        s.Relay.Step(67);
        Assert.Equal(67L, s.Relay.GetRegimentReceivedMinute(s.Order.Regiment, s.Order));
        Assert.Null(s.Relay.TakeReceived(s.Order.Battalion));

        s.Relay.Step(78);
        Assert.Equal(78L, s.Relay.TakeReceived(s.Order.Battalion)?.BattalionReceivedMinute);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InterruptedLinkDropsTheOrderDespiteTheDirectShortcut(bool firstHop)
    {
        var s = CreateScenario();
        Assert.True(s.Relay.Issue(s.Order, currentMinute: 60));
        s.Relay.Step(firstHop ? 66 : 77);
        var brokenLink = firstHop ? s.DivisionToRegiment : s.RegimentToBattalion;
        s.Network.SetOperational(brokenLink, false);

        s.Relay.Step(90);
        long? expectedRegimentMinute = firstHop ? null : 67L;
        Assert.Equal(expectedRegimentMinute,
            s.Relay.GetRegimentReceivedMinute(s.Order.Regiment, s.Order));
        Assert.Null(s.Relay.TakeReceived(s.Order.Battalion));

        s.Network.SetOperational(brokenLink, true);
        s.Relay.Step(120);
        Assert.Null(s.Relay.TakeReceived(s.Order.Battalion));
    }

    [Fact]
    public void MissingFirstRoutePreventsIssue()
    {
        var s = CreateScenario();
        s.Network.SetOperational(s.DivisionToRegiment, false);
        Assert.False(s.Relay.Issue(s.Order, currentMinute: 60));

        s.Network.SetOperational(s.DivisionToRegiment, true);
        s.Relay.Step(90);
        Assert.Null(s.Relay.GetRegimentReceivedMinute(s.Order.Regiment, s.Order));
        Assert.Null(s.Relay.TakeReceived(s.Order.Battalion));
    }

    [Fact]
    public void MissingSecondRoutePreservesOnlyTheRegimentReceipt()
    {
        var s = CreateScenario();
        Assert.True(s.Relay.Issue(s.Order, currentMinute: 60));
        s.Network.SetOperational(s.RegimentToBattalion, false);

        s.Relay.Step(67);
        Assert.Equal(67L, s.Relay.GetRegimentReceivedMinute(s.Order.Regiment, s.Order));
        Assert.Null(s.Relay.TakeReceived(s.Order.Battalion));

        s.Network.SetOperational(s.RegimentToBattalion, true);
        s.Relay.Step(90);
        Assert.Null(s.Relay.TakeReceived(s.Order.Battalion));
    }

    [Fact]
    public void ReceiptCanBeTakenOnceAndTheSameOrderCannotBeIssuedAgain()
    {
        var s = CreateScenario();
        Assert.True(s.Relay.Issue(s.Order, currentMinute: 60));
        Assert.False(s.Relay.Issue(s.Order, currentMinute: 60));
        s.Relay.Step(90);

        Assert.Same(s.Order, s.Relay.TakeReceived(s.Order.Battalion)?.Order);
        s.Relay.Step(90);
        Assert.Null(s.Relay.TakeReceived(s.Order.Battalion));

        Assert.False(s.Relay.Issue(s.Order, currentMinute: 90));
        s.Relay.Step(120);
        Assert.Null(s.Relay.TakeReceived(s.Order.Battalion));
    }

    [Fact]
    public void DistinctOrdersDueAtTheSameMinuteKeepTheirIssueOrder()
    {
        var s = CreateScenario();
        var second = s.Order with { };
        var third = s.Order with { };
        Assert.NotSame(s.Order, second);

        Assert.True(s.Relay.Issue(s.Order, currentMinute: 60));
        Assert.True(s.Relay.Issue(second, currentMinute: 60));
        Assert.True(s.Relay.Issue(third, currentMinute: 60));
        s.Relay.Step(90);

        Assert.Same(s.Order, s.Relay.TakeReceived(s.Order.Battalion)?.Order);
        Assert.Same(second, s.Relay.TakeReceived(s.Order.Battalion)?.Order);
        Assert.Same(third, s.Relay.TakeReceived(s.Order.Battalion)?.Order);
        Assert.Null(s.Relay.TakeReceived(s.Order.Battalion));
    }

    [Fact]
    public void OrdersWithDifferentRegimentReceiptsKeepTheirOrderAtACommonBattalionDeadline()
    {
        var s = CreateScenario();
        var second = s.Order with { };
        Assert.True(s.Relay.Issue(s.Order, currentMinute: 60));
        Assert.True(s.Relay.Issue(second, currentMinute: 62));
        s.Relay.Step(67);

        s.Network.AddDirectedLink(s.RegimentToBattalion.From, s.RegimentToBattalion.To,
            TacticalCommunicationMedium.FieldTelephone, delayMinutes: 9);
        s.Relay.Step(69);
        Assert.Equal(67L, s.Relay.GetRegimentReceivedMinute(s.Order.Regiment, s.Order));
        Assert.Equal(69L, s.Relay.GetRegimentReceivedMinute(s.Order.Regiment, second));
        Assert.Null(s.Relay.TakeReceived(s.Order.Battalion));

        s.Relay.Step(78);
        var firstReceipt = Assert.IsType<TacticalRegimentalOrderReceipt>(
            s.Relay.TakeReceived(s.Order.Battalion));
        var secondReceipt = Assert.IsType<TacticalRegimentalOrderReceipt>(
            s.Relay.TakeReceived(s.Order.Battalion));
        Assert.Same(s.Order, firstReceipt.Order);
        Assert.Same(second, secondReceipt.Order);
        Assert.Equal(78L, firstReceipt.BattalionReceivedMinute);
        Assert.Equal(78L, secondReceipt.BattalionReceivedMinute);
    }

    [Fact]
    public void OrderRequiresTheActualDivisionRegimentAndBattalionChain()
    {
        var s = CreateScenario();
        Assert.Equal(s.Order.Regiment.Id, s.OtherOrder.Regiment.Id);
        Assert.Equal(s.Order.Battalion.Id, s.OtherOrder.Battalion.Id);

        Assert.Throws<InvalidOperationException>(() => s.Relay.Issue(
            s.Order with { Division = s.OtherOrder.Division }, currentMinute: 60));
        Assert.Throws<InvalidOperationException>(() => s.Relay.Issue(
            s.Order with { Regiment = s.OtherOrder.Regiment }, currentMinute: 60));
        Assert.Throws<InvalidOperationException>(() => s.Relay.Issue(
            s.Order with { Battalion = s.OtherOrder.Battalion }, currentMinute: 60));

        s.Relay.Step(90);
        Assert.Null(s.Relay.GetRegimentReceivedMinute(s.Order.Regiment, s.Order));
        Assert.Null(s.Relay.TakeReceived(s.Order.Battalion));
        Assert.Null(s.Relay.TakeReceived(s.OtherOrder.Battalion));
    }

    [Fact]
    public void OrderRequiresTheActualSectorOfThisBattlefield()
    {
        var s = CreateScenario();
        var unrelatedSector = new BattleSector(s.Order.Sector.Id, "Autre secteur", TerrainType.Plains);

        Assert.Throws<InvalidOperationException>(() => s.Relay.Issue(
            s.Order with { Sector = unrelatedSector }, currentMinute: 60));
        s.Relay.Step(90);
        Assert.Null(s.Relay.TakeReceived(s.Order.Battalion));
    }

    [Fact]
    public void CommunicationUsesMinutesAtOrAfterTheBattleAndLastStep()
    {
        var s = CreateScenario();
        Assert.Throws<ArgumentOutOfRangeException>(() => s.Relay.Issue(s.Order, currentMinute: 59));
        Assert.Throws<ArgumentOutOfRangeException>(() => s.Relay.Step(59));
        s.Relay.Step(67);
        Assert.Throws<InvalidOperationException>(() => s.Relay.Issue(s.Order, currentMinute: 66));
        Assert.Throws<InvalidOperationException>(() => s.Relay.Step(66));
        Assert.True(s.Relay.Issue(s.Order, currentMinute: 67));
    }

    private sealed record Scenario(
        TacticalCommunicationNetwork Network,
        TacticalMessageRouter Router,
        TacticalRegimentalOrderRelay Relay,
        TacticalRegimentalOrder Order,
        TacticalRegimentalOrder OtherOrder,
        TacticalCommunicationLink DivisionToRegiment,
        TacticalCommunicationLink RegimentToBattalion);

    private static Scenario CreateScenario()
    {
        var azur = new Country(1, "Azur");
        var ambre = new Country(2, "Ambre");
        var province = new Province(1, "Province témoin");
        var division = CreateDivision("Division Azur", azur, province);
        var otherDivision = CreateDivision("Seconde division Azur", azur, province);
        var opposition = CreateDivision("Division Ambre", ambre, province);
        var diplomacy = new DiplomacySystem();
        diplomacy.DeclareWar(azur, ambre);
        var engagements = new EngagementSystem(diplomacy);
        engagements.DetectProvinceEngagements(new[] { division, otherDivision, opposition }, currentHour: 1);

        var battlefield = new TacticalBattlefield();
        var sector = new BattleSector(1, "Secteur assigné", TerrainType.Plains);
        battlefield.AddSector(sector);
        var battle = new TacticalBattle(Assert.Single(engagements.ActiveEngagements), battlefield);
        foreach (var participant in new[] { division, otherDivision, opposition })
        {
            battle.DeployCompany(participant.Battalions[0].Companies[0],
                sector, CompanyDeploymentRole.FrontLine);
        }

        var order = new TacticalRegimentalOrder(division, division.Regiments[0], division.Battalions[0], sector);
        var otherOrder = new TacticalRegimentalOrder(otherDivision, otherDivision.Regiments[0],
            otherDivision.Battalions[0], sector);
        var network = new TacticalCommunicationNetwork(battle);
        var divisionNode = network.ForDivision(division);
        var regimentNode = network.ForRegiment(order.Regiment);
        var battalionNode = network.ForBattalion(order.Battalion);
        var divisionToRegiment = network.AddDirectedLink(
            divisionNode, regimentNode, TacticalCommunicationMedium.Courier, delayMinutes: 7);
        var regimentToBattalion = network.AddDirectedLink(
            regimentNode, battalionNode, TacticalCommunicationMedium.Courier, delayMinutes: 11);
        network.AddDirectedLink(
            divisionNode, battalionNode, TacticalCommunicationMedium.Courier, delayMinutes: 1);
        var router = new TacticalMessageRouter(network);
        return new Scenario(network, router, new TacticalRegimentalOrderRelay(router),
            order, otherOrder, divisionToRegiment, regimentToBattalion);
    }

    private static Division CreateDivision(string name, Country country, Province province)
    {
        var division = new Division(
            name, province, fuel: 100, ammunition: 100, country: country,
            composition: new DivisionComposition(manpower: 100, infantryEquipment: 0, artillery: 0, tanks: 0));
        var regiment = new Regiment(1, "Régiment 1");
        var battalion = new Battalion(1, "Bataillon 1", BattalionType.Infantry);
        battalion.AddCompany(new Company(1, "Compagnie 1", CompanyType.Infantry,
            new CompanyComposition(manpower: 100)));
        regiment.AddBattalion(battalion);
        division.AddRegiment(regiment);
        division.EnableHierarchicalResources();
        return division;
    }
}
