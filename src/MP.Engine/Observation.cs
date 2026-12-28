using MP.Domain;

namespace MP.Engine;

internal sealed record Sight(Unit Observer, Unit[] Visible);

internal sealed class Observation(World world, Encounters encounters)
{
    internal long Next { get; private set; }
    internal readonly List<ObservationResult> History = [];
    private readonly Queue<(long Due, string Group, string Point, long Seen)> messages = [];
    internal long NextReport => messages.TryPeek(out var m) ? m.Due : long.MaxValue;
    private readonly Dictionary<(string Side, string Point), int> focus = [];
    private readonly Dictionary<(string Side, string Point), (long Start, long Last)> watches = [];

    private static int GearBonus(Unit u) =>
        u.EquipmentBroken || u.Dropped ? 0 : u.Gear?.ObservationBonus ?? 0;

    // Учитываем время непрерывного обзора со стороны, даже при смене наблюдателя.
    private int WatchBonus(string side, string point)
    {
        var rules = world.Rules;
        var key = (side, point);
        long start = watches.TryGetValue(key, out var watch) &&
            watch.Last + rules.IntervalSeconds * 1000L == world.Now ? watch.Start : world.Now;
        watches[key] = (start, world.Now);
        long duration = rules.WatchSeconds * 1000L;
        return (int)(Math.Min(world.Now - start, duration) * rules.WatchBonus / duration);
    }

    internal List<Sight> Scan()
    {
        Next = world.Now + world.Rules.IntervalSeconds * 1000L;
        var active = world.Actors.Where(u => u.Active).GroupBy(u => (u.Side, u.Point))
            .ToDictionary(g => g.Key, g => g.ToArray());
        var candidates = world.Actors.Where(u => u.Active ||
                u.InField && u.Wound is Condition.Light or Condition.Medium)
            .ToLookup(u => (u.Side, u.Point));
        var observers = new Dictionary<(string Side, string Point), List<Unit>>();
        var assigned = new Dictionary<(string Side, string Point), int>();
        // В первой версии участок обзора совпадает с точкой. Назначение не использует
        // скрытые позиции другой стороны. Дополнительные наблюдатели расширяют охват.
        foreach (var ((side, point), units) in active)
        {
            var sectors = world.Points.Keys.Where(p => world.AccessBetween(point, p) >= Access.Observe)
                .OrderBy(p => p == point ? 1 : 0).ThenBy(p => p, StringComparer.Ordinal).ToArray();
            // Если наблюдателей мало, продолжаем успешное наблюдение или меняем участок.
            // При полном охвате посты меняются местами, сохраняя число проверок каждого участка.
            int shift = (int)(world.Now / (world.Rules.IntervalSeconds * 1000L) % sectors.Length);
            if (units.Length < sectors.Length)
            {
                var location = (side, point);
                shift = focus.GetValueOrDefault(location);
                assigned[location] = shift;
                focus[location] = (shift + 1) % sectors.Length;
            }
            for (int i = 0; i < units.Length; i++)
            {
                var key = (side, sectors[(i + shift) % sectors.Length]);
                if (!observers.TryGetValue(key, out var list)) observers[key] = list = [];
                list.Add(units[i]);
            }
        }
        List<Sight> result = [];
        HashSet<(string Group, string Point)> reports = [];
        var officers = world.Actors.Where(u => u.Active && u.Officer && u.Custom?.Offline != true)
            .Select(u => (u.Group, u.Point)).ToHashSet();
        foreach (var ((side, point), watching) in observers)
        {
            string other = side == world.Sides[0] ? world.Sides[1] : world.Sides[0];
            Unit[] visible = candidates[(other, point)].ToArray();
            if (!world.Legacy && visible.Any(u => u.House != null) && !watching.Any(u => u.Model.Kind == Kind.Vehicle))
            {
                var houses = watching.Select(u => u.House).ToHashSet();
                visible = visible.Where(u => u.House == null || houses.Contains(u.House)).ToArray();
            }
            if (visible.Length == 0)
            {
                History.Add(new(world.Now,side,point,watching.Select(u=>u.Id).ToArray(),[],false,null));
                continue;
            }
            var terrain = world.Points[point];
            var rules = world.Rules;
            if (terrain.VisibleLimit is int max && visible.Length > max)
            {
                int first = Chance.Pick(Chance.Key(world.Input.Seed, world.Now, "view", side, point), visible.Length);
                var part = new Unit[max];
                for (int i = 0; i < max; i++) part[i] = visible[(first + i) % visible.Length];
                visible = part;
            }
            int moving = visible.Count(u => u.Speed > 0);
            bool obvious = terrain.Open && moving >= rules.LargeGroup;
            int movement = moving > 0 ? rules.MovingBonus : 0;
            int bonus = terrain.Visibility + rules.Conditions + rules.Weather + rules.Light + movement;
            int? face = null;
            string detail = obvious ? "obvious" : "check";
            if (world.Legacy) bonus += watching.Max(u => u.Training);
            else
            {
                // Один наблюдатель даёт и подготовку, и оснащение. Порядок при равенстве
                // устойчив, так как World.Actors отсортирован по постоянным номерам.
                IEnumerable<Unit> eligible = watching;
                if (visible.All(u => u.House != null))
                {
                    var rooms = visible.Select(u => u.House).ToHashSet();
                    eligible = watching.Where(u => u.Model.Kind == Kind.Vehicle || rooms.Contains(u.House));
                }
                var best = eligible.MaxBy(u => u.Training + GearBonus(u))!;
                int gear = GearBonus(best);
                int count = visible.Length >= rules.LargeGroup ? rules.VisibleBonus :
                    (visible.Length - 1) * rules.VisibleBonus / (rules.LargeGroup - 1);
                int duration = WatchBonus(side, point);
                bonus += best.Training + gear + count + duration;
                face = encounters.Face(encounters.Location(best, visible[0]), side);
                if (!obvious)
                    detail = string.Create(System.Globalization.CultureInfo.InvariantCulture,
                        $"Наблюдатель {best.Id} · подготовка {best.Training} · комплект {gear} · численность {count} · " +
                        $"время {duration} · движение {movement} · местность {terrain.Visibility} · погода {rules.Weather} · " +
                        $"свет {rules.Light} · условия {rules.Conditions} п. п.");
            }
            var check = obvious ? null : Chance.Test(rules, rules.Observation, bonus,
                Chance.Key(world.Input.Seed, world.Now, "see", side, point), face);
            world.Log.Add(new(world.Now, "observation", side, other, point,
                detail, visible.Length, check));
            if (check is { Success: false })
            {
                History.Add(new(world.Now,side,point,watching.Select(u=>u.Id).ToArray(),[],false,check));
                continue;
            }
            var groups = watching.GroupBy(u => (u.House, Vehicle: u.Model.Kind == Kind.Vehicle));
            foreach (var post in groups)
            {
                var known = visible.Where(v => v.House == null || post.Key.Vehicle || v.House == post.Key.House).ToArray();
                History.Add(new(world.Now,side,point,post.Select(u=>u.Id).ToArray(),
                    known.Select(u=>u.Id).ToArray(),known.Length > 0,check));
                if (known.Length == 0) continue;
                foreach (var v in known) world.Discovered.Add((side, v.Id));
                var targets = known.Where(v => v.Active).ToArray();
                foreach (var u in post)
                {
                    u.LastSeen = point;
                    u.SeenMs = world.Now;
                    if (targets.Length > 0) result.Add(new(u, targets));
                    if (assigned.TryGetValue((u.Side, u.Point), out var previous))
                        focus[(u.Side, u.Point)] = previous;
                    if (u.Custom?.Offline != true &&
                        (rules.Radio == Radio.Everyone || officers.Contains((u.Group, u.Point))))
                        reports.Add((u.Group, point));
                }
            }
        }
        // Реакция применяется только после всех одновременных наблюдений.
        foreach (var sight in result) Stop(sight.Observer, "personal");
        foreach (var (group, point) in reports.OrderBy(r => r.Group, StringComparer.Ordinal)
                     .ThenBy(r => r.Point, StringComparer.Ordinal))
            messages.Enqueue((world.Now + world.Rules.ReportSeconds * 1000L, group, point, world.Now));
        return result;
    }

    internal void Deliver()
    {
        if (world.Now != NextReport) return;
        var byGroup = world.Actors.Where(u => u.Active && u.Custom?.Offline != true).ToLookup(u => u.Group);
        var officers = world.Actors.Where(u => u.Active && u.Officer && u.Custom?.Offline != true)
            .Select(u => (u.Group, u.Point)).ToHashSet();
        while (world.Now == NextReport)
        {
            var (_, group, point, seen) = messages.Dequeue();
            world.Log.Add(new(world.Now, "report", group, Point: point, Detail: $"Наблюдение {seen} мс"));
            foreach (var u in byGroup[group])
                if (world.Rules.Radio == Radio.Everyone || officers.Contains((group, u.Point)))
                {
                    u.ReportPoint = point;
                    u.ReportMs = world.Now;
                    Stop(u, "report");
                }
        }
    }

    private void Stop(Unit u, string source)
    {
        if (u.Stopped || u.Order == null || u.Order.OnContact == Contact.Continue) return;
        if (u.Order.OnContact == Contact.Withdraw)
        {
            Conduct.Withdraw(world, u, source);
            return;
        }
        if (u.Speed == 0) return;
        u.Stopped = true;
        u.Speed = 0;
        world.Log.Add(new(world.Now, "stopped", u.Id, Point: u.Point, Detail: source));
    }
}
