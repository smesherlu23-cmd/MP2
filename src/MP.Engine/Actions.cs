using MP.Domain;

namespace MP.Engine;

internal sealed record Attempt(Unit Actor, Unit Target, Order Order, Area Area, long Due, string? Origin, string? End);
internal sealed record Impact(string Source, Unit Target, int Strength, ulong Key, bool IgnoreProtection = false);

internal sealed class Actions(World world, Encounters encounters)
{
    private readonly PriorityQueue<Attempt, long> queue = new();
    private readonly Dictionary<Unit, Attempt> pending = [];
    internal long Next => queue.TryPeek(out _, out long time) ? time : long.MaxValue;

    internal void Start(IEnumerable<Sight> observations)
    {
        foreach (var (u, visible) in observations)
        {
            if (!u.Ready || u.Speed != 0 || pending.ContainsKey(u) || u.Order == null ||
                u.Order.Mission == Mission.Reserve ||
                world.AccessBetween(u.Point, visible[0].Point) != Access.Direct) continue;
            int index = Chance.Pick(Chance.Key(world.Input.Seed, world.Now, "choice", u.Id), visible.Length);
            var target = visible[index];
            long due = world.Now + world.Rules.ActionSeconds * 1000L;
            var attempt = new Attempt(u, target, u.Order, encounters.Location(u, target), due, u.House, target.House);
            pending.Add(u, attempt);
            queue.Enqueue(attempt, due);
            world.Log.Add(new(world.Now, "start", u.Id, target.Id, u.Point));
        }
    }

    private bool Valid(Attempt a) => a.Actor.Ready && a.Actor.Speed == 0 &&
        ReferenceEquals(a.Actor.Order, a.Order) && a.Target.Active &&
        encounters.Location(a.Actor, a.Target) == a.Area && a.Actor.House == a.Origin && a.Target.House == a.End;

    internal void InterruptInvalid(bool finish = false)
    {
        foreach (var a in pending.Values.OrderBy(x => x.Actor.Id, StringComparer.Ordinal).ToArray())
        {
            if (!finish && Valid(a)) continue;
            pending.Remove(a.Actor);
            world.Log.Add(new(world.Now, "cancel", a.Actor.Id, a.Target.Id, a.Actor.Point,
                finish ? "end" : "conditions"));
        }
    }

    internal bool IsBusy(Unit u) => pending.ContainsKey(u);

    internal HashSet<Area> Resolve(List<Impact> effects, Buildings buildings)
    {
        List<Attempt> due = [];
        while (queue.TryPeek(out var a, out var time) && time == world.Now)
        {
            queue.Dequeue();
            if (ReferenceEquals(pending.GetValueOrDefault(a.Actor), a))
            {
                pending.Remove(a.Actor);
                due.Add(a);
            }
        }
        HashSet<Area> started = [];
        // Сначала проверяются все попытки. Последствия одного действия не отменяют
        // другое действие той же отметки времени.
        foreach (var a in due.OrderBy(x => x.Actor.Id, StringComparer.Ordinal))
        {
            var u = a.Actor;
            ulong Key(string type) => Chance.Key(world.Input.Seed, world.Now, type, u.Id, a.Target.Id);
            var check = Chance.Test(world.Rules, u.Chance, u.Training -
                (u.Wound == Condition.Light ? world.Rules.WoundPenalty : 0), Key("action"),
                encounters.Face(a.Area, u.Side));
            world.Log.Add(new(world.Now, "attempt", u.Id, a.Target.Id, u.Point, Value: 1, Check: check));
            started.Add(a.Area);
            u.Ammo--;
            u.Spent++;
            if (!check.Success) continue;
            var spread = u.Spread;
            int strength = Math.Max(0, u.Power + Chance.Pick(Key("power"), spread * 2 + 1) - spread);
            if (u.Model.Kind == Kind.Vehicle && a.Target.House is { } id)
                buildings.Hit(id, strength);
            else effects.Add(new(u.Id, a.Target, strength, Key("effect")));
        }
        buildings.Resolve(effects);
        // Игровой натиск ограничен одним интервалом. Поддержка не считается вторым участником.
        foreach (var group in due.Where(a => a.Target.RetreatRequested != null ||
                     a.Target.Order?.OnContact == Contact.Withdraw || a.Target.Order?.BreakBelow != null)
                     .GroupBy(a => a.Target))
        {
            if (group.Count() < 2) continue;
            group.Key.BlockedUntil = world.Now + world.Rules.IntervalSeconds * 1000L;
            world.Log.Add(new(world.Now, "pressure", group.Key.Id, Point: group.Key.Point,
                Detail: "Отход временно недоступен", Value: world.Rules.IntervalSeconds));
        }
        foreach (var effect in effects) Apply(effect);
        return started;
    }

    private void Apply(Impact impact)
    {
        var (source, u, strength, key, ignore) = impact;
        int damage = ignore ? strength : Math.Max(0, strength - u.Protection);
        world.Log.Add(new(world.Now, "impact", source, u.Id, u.Point, Value: damage));
        if (damage == 0) return;
        if (u.Model.Kind == Kind.Person)
        {
            var wound = (Condition)Math.Min(3, damage);
            if (u.Fit)
                world.Log.Add(new(world.Now, "aid-request", u.Id, Point: u.Point));
            u.Treated = false;
            if (wound > u.Wound) u.Wound = wound;
            return;
        }

        // Игровые эффекты профиля машины. Повреждение не переносится на другие машины группы.
        if (damage >= 3)
        {
            u.Lost = u.Immobilized = u.EquipmentBroken = true;
            world.Log.Add(new(world.Now, "vehicle", u.Id, source, u.Point, "lost"));
            foreach (var c in u.Crew) Apply(impact with { Target = c });
        }
        else
        {
            int effect = Chance.Pick(key, 3);
            if (damage == 2 || effect == 0) u.Immobilized = true;
            if (damage == 2 || effect == 1) u.EquipmentBroken = true;
            string component = damage == 2 ? "movement+equipment" : effect switch
            {
                0 => "movement", 1 => "equipment", _ => "crew"
            };
            world.Log.Add(new(world.Now, "vehicle", u.Id, source, u.Point, component));
            if (effect == 2) Apply(impact with { Target = u.Crew[Chance.Pick(key ^ (key << 23), u.Crew.Count)] });
        }
    }
}
