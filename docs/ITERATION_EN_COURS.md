# WoF — De la division au bataillon, via le régiment

Commit de départ `7ee74d93c9d40a29eac59edfaac7143f46bb6ae1` (`7ee74d9`, premier ordre d’avance). Voir la [Reprise](ETAT_PROJET.md).

## Règles du lot

- Dans le réseau tactique configuré par le scénario, la division adresse un ordre d’avance au bataillon par son régiment de rattachement. L’ordre désigne un secteur du champ de bataille. Le relais contrôle la division, le régiment, le bataillon et le secteur par référence.
- Le régiment est le premier destinataire. À sa minute de réception, le relais expédie l’ordre au bataillon. Les deux dates sont conservées même si le scénario traite plusieurs arrivées en un seul appel. Les remises sont réservées aux deux destinataires, indépendamment des nœuds traversés.
- Une route absente ou une liaison indisponible à l’échéance interrompt l’envoi. La présence d’un lien division–bataillon ne dispense pas de la remise au régiment.
- Le bataillon destinataire peut retirer l’ordre reçu une seule fois.

## Fichiers

| Fichier | Modification |
| --- | --- |
| `src/WoF.Simulation/Military/Combat/Tactical/TacticalRegimentalOrderRelay.cs` | Ordre d’avance, réception et relais descendant en minutes. |
| `tests/WoF.Simulation.Tests/Combat/Tactical/TacticalRegimentalOrderRelayTests.cs` | Scénarios de remise, de transit, d’interruption et de refus. |
| `docs/ETAT_PROJET.md` | Résultats de la saisie et suite du commandement. |
| `docs/ITERATION_EN_COURS.md` | Source, tests et vérification. |
| `Journaux_Dev.md` | Entrée de l’itération. |

## 1. Relais des ordres

Nouveau fichier `src/WoF.Simulation/Military/Combat/Tactical/TacticalRegimentalOrderRelay.cs`. Le scénario construit le relais à partir du routeur de sa bataille, appelle `Issue` à la minute de l’émission, puis `Step` pour faire arriver les transmissions. `GetRegimentReceivedMinute` donne la minute de réception au régiment. `TakeReceived` remet au bataillon son plus ancien ordre reçu et le retire.

```csharp
using WoF.Simulation.Military.Organization;

namespace WoF.Simulation.Military.Combat.Tactical;

internal sealed record TacticalRegimentalOrder(
    Division Division,
    Regiment Regiment,
    Battalion Battalion,
    BattleSector Sector);

internal sealed record TacticalRegimentalOrderReceipt(
    TacticalRegimentalOrder Order,
    long RegimentReceivedMinute,
    long BattalionReceivedMinute);

/// <summary>
/// Livre un ordre de la division au régiment, puis au bataillon.
/// </summary>
internal sealed class TacticalRegimentalOrderRelay
{
    private sealed record Packet(
        TacticalRegimentalOrder Order,
        TacticalCommunicationNode Destination,
        TacticalCommunicationNode BattalionNode);

    private sealed record InFlight(
        Packet Packet,
        TacticalCommunicationLink Link,
        long DueMinute);

    private readonly TacticalMessageRouter _router;
    private readonly TacticalCommunicationNetwork _network;
    private readonly PriorityQueue<InFlight, (long DueMinute, long Sequence)> _pending = new();
    private readonly Dictionary<TacticalRegimentalOrder, long?> _regimentReceivedAt =
        new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Battalion, Queue<TacticalRegimentalOrderReceipt>> _received =
        new(ReferenceEqualityComparer.Instance);
    private long _sequence;
    private long? _lastStepMinute;

    internal TacticalRegimentalOrderRelay(TacticalMessageRouter router)
    {
        ArgumentNullException.ThrowIfNull(router);
        _router = router;
        _network = router.Network;
    }

    internal bool Issue(TacticalRegimentalOrder order, long currentMinute)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(order.Division);
        ArgumentNullException.ThrowIfNull(order.Regiment);
        ArgumentNullException.ThrowIfNull(order.Battalion);
        ArgumentNullException.ThrowIfNull(order.Sector);
        ValidateTime(currentMinute);

        if (!ReferenceEquals(order.Regiment.ParentDivision, order.Division)
            || !ReferenceEquals(order.Battalion.ParentRegiment, order.Regiment))
        {
            throw new InvalidOperationException("The order does not follow the chain of command.");
        }

        if (!_network.Battle.Battlefield.ContainsSector(order.Sector))
            throw new InvalidOperationException("The order sector is outside this battle.");

        if (_regimentReceivedAt.ContainsKey(order))
            return false;

        var source = _network.ForDivision(order.Division);
        var regiment = _network.ForRegiment(order.Regiment);
        var battalion = _network.ForBattalion(order.Battalion);
        var packet = new Packet(order, regiment, battalion);
        if (!Dispatch(packet, source, currentMinute))
            return false;

        _regimentReceivedAt.Add(order, null);
        return true;
    }

    internal void Step(long currentMinute)
    {
        ValidateTime(currentMinute);

        while (_pending.TryPeek(out var next, out _) && next.DueMinute <= currentMinute)
        {
            _pending.Dequeue();
            if (!_network.IsAvailable(next.Link))
                continue;

            var arrival = next.Link.To;
            if (ReferenceEquals(arrival, next.Packet.Destination))
                Deliver(next.Packet, next.DueMinute);
            else
                Dispatch(next.Packet, arrival, next.DueMinute);
        }

        _lastStepMinute = currentMinute;
    }

    internal long? GetRegimentReceivedMinute(Regiment regiment, TacticalRegimentalOrder order)
    {
        ArgumentNullException.ThrowIfNull(regiment);
        ArgumentNullException.ThrowIfNull(order);
        return ReferenceEquals(regiment, order.Regiment)
            ? _regimentReceivedAt.GetValueOrDefault(order)
            : null;
    }

    internal TacticalRegimentalOrderReceipt? TakeReceived(Battalion battalion)
    {
        ArgumentNullException.ThrowIfNull(battalion);
        if (_received.TryGetValue(battalion, out var orders) && orders.TryDequeue(out var receipt))
            return receipt;

        return null;
    }

    private bool Dispatch(Packet packet, TacticalCommunicationNode from, long minute)
    {
        var route = _router.FindRoute(from, packet.Destination);
        if (route is null || route.Hops.Count == 0)
            return false;

        var link = route.Hops[0];
        if (minute > long.MaxValue - link.DelayMinutes)
            return false;

        long dueMinute = minute + link.DelayMinutes;
        _pending.Enqueue(new InFlight(packet, link, dueMinute), (dueMinute, _sequence++));
        return true;
    }

    private void Deliver(Packet packet, long minute)
    {
        var order = packet.Order;
        if (!ReferenceEquals(packet.Destination, packet.BattalionNode))
        {
            _regimentReceivedAt[order] = minute;
            Dispatch(packet with { Destination = packet.BattalionNode }, packet.Destination, minute);
            return;
        }

        long regimentMinute = _regimentReceivedAt[order]
            ?? throw new InvalidOperationException("The regiment has not received the order.");

        if (!_received.TryGetValue(order.Battalion, out var orders))
        {
            orders = new Queue<TacticalRegimentalOrderReceipt>();
            _received.Add(order.Battalion, orders);
        }

        orders.Enqueue(new TacticalRegimentalOrderReceipt(order, regimentMinute, minute));
    }

    private void ValidateTime(long minute)
    {
        if (minute < 0 || minute / 60 < _network.Battle.Engagement.StartHour)
            throw new ArgumentOutOfRangeException(nameof(minute));

        if (_lastStepMinute is long previous && minute < previous)
            throw new InvalidOperationException("Communication time cannot move backwards.");
    }
}
```

## 2. Tests

Nouveau fichier `tests/WoF.Simulation.Tests/Combat/Tactical/TacticalRegimentalOrderRelayTests.cs`.

```csharp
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
```

## 3. Vérification

```bash
dotnet build PrototypeWoF.slnx -c Release
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter 'FullyQualifiedName~TacticalRegimentalOrderRelayTests'
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter 'FullyQualifiedName~TacticalRegimentalOrderRelayTests|FullyQualifiedName~TacticalCommunicationNetworkTests'
dotnet test PrototypeWoF.slnx -c Release --no-build
```

Les mutations sont rejouées isolément dans une copie, puis les sources sont restaurées avant de relancer le build et les trois suites.

| Témoins | Mutation |
| --- | --- |
| Dates de remise et destinataire | Adresser le premier paquet au bataillon, dater la remise à la minute du pas plutôt qu’à l’échéance, ignorer une échéance exactement atteinte ou laisser un autre bataillon retirer l’ordre. |
| Passage par un nœud de transit | Remettre le paquet au premier nœud traversé. |
| Coupure d’une liaison | Ignorer la disponibilité du lien avant de remettre le paquet. |
| Route absente sur l’un des trajets | Annoncer l’acceptation sans trajet initial ou livrer au bataillon alors que le départ du second trajet a échoué. |
| Retrait et émission uniques | Garder l’ordre dans la file après sa lecture ou accepter de nouveau la même émission. |
| Ordres de même minute | Inverser le départage avec des réceptions au régiment à deux minutes différentes, puis une échéance commune au bataillon. |
| Appartenance du bataillon et du secteur | Omettre le contrôle de la division ou comparer le régiment ou le secteur par numéro. |
| Horloge | Accepter une minute avant l’ouverture ou une minute de recul après un pas. |

Vérification sous Debian WSL avec le SDK 10.0.401, sur une archive de `7ee74d9` complétée par les deux fichiers C# saisis. La première passe détecte 14 mutations sur 15. Le témoin à échéance commune et dates de réception régimentaire différentes détecte ensuite l’inversion qui survivait. La mutation supplémentaire qui force la remise malgré l’absence du second trajet est aussi détectée. Bilan de **16 mutations compilées et détectées**, aucune survivante à l’issue du complément.

Après restauration, le build Release donne **0 avertissement et 0 erreur**. Les **13 cas du relais**, les **30 tests ciblés** et les **1 166 tests de la suite** passent, aucun ignoré. Les deux fichiers compilés en copie sont identiques aux fichiers saisis.

## 4. Entrée du journal

```markdown
# COMMIT #
### Combat — De la division au bataillon, via le régiment

Un scénario peut maintenant faire descendre un ordre d’avance de la division vers un bataillon par son régiment. Les deux destinataires ont chacun leur minute de réception.

**Règle et modifications**

`TacticalRegimentalOrderRelay.Issue` vérifie les rattachements et l’appartenance du secteur au champ de bataille par référence. Le relais utilise `TacticalMessageRouter` pour faire parvenir le paquet au régiment. `Step` traite les liaisons arrivées à échéance et vérifie leur disponibilité. À la remise au régiment, le relais enregistre la minute, désigne le bataillon comme destinataire et calcule le trajet suivant à partir de cette minute, même lors d’un rattrapage.

Le relais trie les échéances égales par l’ordre de mise en file. Il ajoute la réception à la file du bataillon destinataire, qui retire son ordre avec `TakeReceived`. Une rupture de transmission arrête l’envoi et conserve la trace d’une remise déjà faite au régiment. Le raccordement au moteur de déplacement viendra dans un autre lot.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `OrderReachesEachRecipientAtItsScheduledMinute` | Vérifier les deux dates, au pas exact et en rattrapage, ainsi que la remise au seul bataillon destinataire. |
| `TransitThroughTheBattalionDoesNotDeliverTheOrder` | Distinguer le passage physique par le bataillon de sa réception après le régiment. |
| `InterruptedLinkDropsTheOrderDespiteTheDirectShortcut` | Vérifier qu’une coupure de l’un des deux trajets interrompt l’envoi, même avec un lien direct. |
| `MissingFirstRoutePreventsIssue` et `MissingSecondRoutePreservesOnlyTheRegimentReceipt` | Vérifier le refus à l’émission et la conservation de la remise au régiment si le second trajet manque. |
| `ReceiptCanBeTakenOnceAndTheSameOrderCannotBeIssuedAgain` | Vérifier le retrait unique et le refus d’une deuxième émission du même ordre. |
| `DistinctOrdersDueAtTheSameMinuteKeepTheirIssueOrder` | Vérifier le départage stable d’ordres distincts de même contenu. |
| `OrderRequiresTheActualDivisionRegimentAndBattalionChain` et `OrderRequiresTheActualSectorOfThisBattlefield` | Vérifier les rattachements et le secteur malgré des numéros identiques. |
| `CommunicationUsesMinutesAtOrAfterTheBattleAndLastStep` | Vérifier l’ouverture de la bataille et la progression du temps des transmissions. |

**Correctifs Post build et tests**

La mutation inversant les échéances égales survivait avec deux inversions successives, une à chaque étape de remise. Le test `OrdersWithDifferentRegimentReceiptsKeepTheirOrderAtACommonBattalionDeadline` utilise deux minutes de réception au régiment et une seule échéance commune au bataillon. Il vérifie ainsi le départage de la file à la remise finale.
```

## Hors du lot

Le choix de la compagnie par le bataillon, le passage de la minute de réception à l’heure d’exécution, le déplacement et l’affichage dans le client font partie du raccordement suivant.
