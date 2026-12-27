using MP.Domain;

namespace MP.Engine;

internal sealed class Orders
{
    private readonly World world;
    private readonly Dictionary<string, Order> delivered = new(StringComparer.Ordinal);
    private readonly ILookup<long, Order> orders;
    private readonly ILookup<long, Transfer> transfers;
    private readonly ILookup<long, Unit> arrivals;
    private readonly Queue<long> times;
    private readonly Dictionary<Unit, Order> awaiting = [];

    internal Orders(World world)
    {
        this.world = world;
        orders = world.Input.Orders.OrderBy(o => o.Target, StringComparer.Ordinal).ToLookup(o => o.AtSeconds * 1000L);
        transfers = (world.Input.Transfers ?? []).OrderBy(t => t.ToGroup, StringComparer.Ordinal)
            .ToLookup(t => t.AtSeconds * 1000L);
        arrivals = world.Actors.ToLookup(u => u.Initial.ArrivalSeconds * 1000L);
        times = new(orders.Select(g => g.Key).Concat(transfers.Select(g => g.Key))
            .Concat(arrivals.Select(g => g.Key)).Distinct().Order());
    }

    internal long Next => times.TryPeek(out var t) ? t : long.MaxValue;

    internal void Apply(bool refresh = false)
    {
        long now = world.Now;
        if (now != Next && !refresh && awaiting.Count == 0) return;
        if (now == Next)
        {
        times.Dequeue();
        foreach (var u in arrivals[now])
        {
            u.Present = true;
            if (now > 0) world.Log.Add(new(now, "arrival", u.Id, u.Group, u.Point));
        }
        foreach (var t in transfers[now])
        foreach (var id in t.Units.Order(StringComparer.Ordinal))
        {
            var u = world.Units[id];
            world.Log.Add(new(now, "transfer", u.Id, t.ToGroup, u.Point, u.Group));
            u.Group = t.ToGroup;
            foreach (var c in u.Crew)
                world.Log.Add(new(now, "transfer", c.Id, t.ToGroup, u.Point, c.Group));
        }
        foreach (var o in orders[now])
        {
            if (o.Delivered) delivered[o.Target] = o;
            world.Log.Add(new(now, o.Delivered ? "order" : "undelivered", o.Target, Detail: o.Text));
        }
        }
        var officers = world.Actors.Where(u => u.Active && u.Officer && u.Custom?.Offline != true)
            .Select(u => (u.Group, u.Point)).ToHashSet();
        foreach (var u in world.Actors)
        {
            if (!u.Present || u.OnBoard != null) continue;
            var order = delivered.GetValueOrDefault(u.Id) ?? delivered.GetValueOrDefault(u.Group)
                ?? delivered.GetValueOrDefault(u.Side);
            if (ReferenceEquals(order, u.Order) || order != null && ReferenceEquals(order, u.ReplacedOrder)) continue;
            if (order is { AtSeconds: > 0 } && (u.Custom?.Offline == true ||
                world.Rules.Radio == Radio.Officers && !officers.Contains((u.Group, u.Point))))
            {
                if (!ReferenceEquals(order, awaiting.GetValueOrDefault(u)))
                    world.Log.Add(new(now, "no-radio", u.Id, order.Target, u.Point, "Действует прежний приказ"));
                awaiting[u] = order;
                continue;
            }
            awaiting.Remove(u);
            u.ReplacedOrder = null;
            u.Order = order;
            u.Approach = null;
            u.Leg = 0;
            u.Stopped = false;
            if (order is null) continue;
            // При присоединении в середине маршрута уже пройденные точки пропускаются.
            string point = u.Point;
            if (now > 0 && order.AtSeconds * 1000L < now)
                u.Leg = Array.IndexOf(u.Route, point) + 1;
            for (int i = u.Leg; i < u.Route.Length; i++)
            {
                string next = u.Route[i];
                World.Require(world.Edges.ContainsKey((point, next)),
                    $"Приказ {order.Target} для {u.Id}: нет перехода {point} → {next}.");
                point = next;
            }
            World.Require(order.Meter is null || order.Meter <= world.Points[point].Length,
                $"Отметка за границей {point} для {u.Id}.");
            world.Log.Add(new(now, "accepted", u.Id, order.Target, point, order.Mission.ToString()));
        }
    }
}
