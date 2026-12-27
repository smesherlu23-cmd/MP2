using MP.Domain;

namespace MP.Engine;

internal sealed class Conduct(World world)
{
    private readonly Dictionary<(Order Order, string Group), Unit[]> required = [];
    private readonly HashSet<(Order Order, string Group)> broken = [];
    internal long Next { get; private set; } = long.MaxValue;

    internal void Conditions()
    {
        Next = long.MaxValue;
        foreach (var u in world.Actors)
        {
            u.Waiting = false;
            if (u.RetreatRequested != null && !ReferenceEquals(u.Order, u.RetreatRequested))
                u.RetreatRequested = null;
            if (u.RetreatRequested != null && u.BlockedUntil > world.Now)
                Next = Math.Min(Next, u.BlockedUntil);
            if (u.Order is not { } o) continue;
            if (o.After != null && !world.Completed.Contains(o.After))
            {
                u.Waiting = true;
                u.WaitReason = "Ожидает " + o.After;
            }
            if (!o.Together || required.ContainsKey((o, u.Group))) continue;
            required[(o, u.Group)] = world.Actors.Where(v => v.Group == u.Group &&
                ReferenceEquals(o, v.Order) && v.Present).ToArray();
        }
        foreach (var (key, members) in required)
        {
            if (broken.Contains(key)) continue;
            bool failed = members.Any(u => u.Terminal || u.Group != key.Group || !ReferenceEquals(key.Order, u.Order));
            bool delayed = members.Any(u => !u.Mobile || (u.Busy && !u.AtGoal) || u.Stopped);
            long deadline = key.Order.WaitSeconds is int seconds
                ? ((long)key.Order.AtSeconds + seconds) * 1000 : long.MaxValue;
            if (failed || delayed && world.Now >= deadline)
            {
                broken.Add(key);
                world.FailedGroups.Add(key.Group);
                world.Log.Add(new(world.Now, "together-failed", key.Group, key.Order.Target,
                    Detail: failed ? "Состав изменился" : "Срок ожидания истёк", Value: members.Count(u => u.AtGoal)));
            }
            else if (delayed)
            {
                Next = Math.Min(Next, deadline);
                foreach (var u in members)
                {
                    u.Waiting = true;
                    u.WaitReason = "Ожидает полный состав";
                }
            }
        }
    }

    internal static void Withdraw(World world, Unit u, string reason)
    {
        string[] route = u.Order!.Fallback ?? [];
        int index = Array.IndexOf(route, u.Point);
        if (index >= 0) route = route[(index + 1)..];
        string? blocked = !u.Mobile ? "Нет подвижности" :
            u.BlockedUntil > world.Now ? "Временное давление" :
            route.Length == 0 && index < 0 ? "Нет пути отхода" : null;
        string p = u.Point;
        foreach (string next in route)
        {
            if (blocked != null) break;
            if (!world.Edges.ContainsKey((p, next)) || !world.Open(p, next)) blocked = "Переход закрыт";
            p = next;
        }
        if (blocked != null)
        {
            if (u.RetreatRequested == null)
                world.Log.Add(new(world.Now, "withdraw-blocked", u.Id, Point: u.Point, Detail: blocked));
            u.RetreatRequested = u.Order;
            u.Stopped = true;
            return;
        }
        u.RetreatRequested = null;
        u.ReplacedOrder = u.Order;
        u.Order = new(u.Id, Mission.Withdraw, route);
        u.Stopped = false;
        u.Approach = null;
        u.Leg = 0;
        world.Log.Add(new(world.Now, "retreat", u.Id, Point: u.Point, Detail: reason));
    }

    internal void Resolve()
    {
        foreach (var u in world.Actors.Where(u => u.Active && u.RetreatRequested != null && u.BlockedUntil <= world.Now))
            Withdraw(world, u, "Повторная проверка пути");
        if (world.Input.Orders.Any(o => o.BreakBelow != null))
        {
            foreach (var group in world.Actors.Where(u => u.Present && u.Order?.BreakBelow != null)
                         .GroupBy(u => (u.Group, u.Order)))
            {
                if (group.Count(u => u.Available) * 100 >= group.Count() * group.Key.Order!.BreakBelow) continue;
                foreach (var u in group.Where(u => u.Active && u.RetreatRequested == null))
                    Withdraw(world, u, "Условие сохранения состава");
            }
        }
        var active = world.Actors.Where(u => u.Active).ToLookup(u => u.Location);
        var capable = world.Actors.Where(u => u.Active &&
            (u.Equipped || u.Receiving || u.HelpAssigned || u.Busy || u.RetreatRequested == null && u.Mobile))
            .Select(u => (u.Point, u.House, u.Side)).ToHashSet();
        foreach (var u in world.Actors)
        {
            if (!u.InField || u.Model.Kind != Kind.Person || u.Wound == Condition.Heavy ||
                capable.Contains((u.Point, u.House, u.Side))) continue;
            var opponent = active[u.Location].FirstOrDefault(v => v.Side != u.Side && (u.Fit ? v.Equipped : v.Available) &&
                world.Discovered.Contains((v.Side, u.Id)));
            if (opponent == null) continue;
            if (!u.Fit)
            {
                u.Captor = opponent.Side;
                world.Log.Add(new(world.Now, "captured", u.Id, opponent.Id, u.Point));
            }
            else if (u.RetreatRequested != null && u.BlockedUntil <= world.Now)
            {
                u.Surrendered = true;
                world.Log.Add(new(world.Now, "surrender", u.Id, opponent.Id, u.Point,
                    "Отход заблокирован, сопротивление и помощь недоступны"));
            }
        }
    }
}
