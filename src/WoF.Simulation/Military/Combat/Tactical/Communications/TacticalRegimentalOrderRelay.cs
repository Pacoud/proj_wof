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

 internal sealed record TacticalReceivedAdvanceResult(
    TacticalRegimentalOrderReceipt Receipt,
    CompanyDeployment Company,
    long ProcessedHour,
    bool Accepted);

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

    /// <summary>
    /// Appel explicite à l'ouverture ou après un cycle achevé.
    /// Traite au plus un ordre pour le bataillon désigné.
    /// </summary>
    internal TacticalReceivedAdvanceResult? ProcessNextAdvance(
        TacticalHourlyCombatOrchestrator orchestrator,
        Battalion battalion,
        CompanyDeployment company)
    {
        ArgumentNullException.ThrowIfNull(orchestrator);
        ArgumentNullException.ThrowIfNull(battalion);
        ArgumentNullException.ThrowIfNull(company);

        // Une erreur de scénario doit laisser la réception disponible.
        var battle = _network.Battle;
        if (!ReferenceEquals(orchestrator.Battle, battle)
            || !battle.Engagement.IsActive
            || !battle.ContainsDeployment(company)
            || !ReferenceEquals(company.Company.ParentBattalion, battalion))
        {
            throw new InvalidOperationException(
                "Expected an active battle and a deployed company of the recipient.");
        }

        // Step conserve les minutes réelles, y compris lors d'un rattrapage.
        long hour = orchestrator.LastResult?.Hour ?? battle.Engagement.StartHour;
        Step(checked(hour * 60));

        var receipt = TakeReceived(battalion);
        if (receipt is null)
            return null;

        // Un refus clôt la tentative. Seul un nouvel ordre peut la renouveler.
        bool accepted = orchestrator.TryOrderAdvance(
            battalion, company, receipt.Order.Sector, hour);
        return new TacticalReceivedAdvanceResult(receipt, company, hour, accepted);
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