using MP.Domain;

namespace MP.Engine;

internal sealed class Buildings
{
    private sealed record House(string Id, string Point, long Offset, District Template)
    {
        internal int Life = Template.Durability;
        internal long Damage;
    }

    private readonly World world;
    private readonly Dictionary<string, House> houses = [];
    private readonly Dictionary<string, House[]> streets = [];
    private readonly Dictionary<Unit, (House House, bool Enter, long Due)> doors = [];
    internal long Next { get; private set; } = long.MaxValue;

    internal Buildings(World world)
    {
        this.world = world;
        foreach (var p in world.Points.Values.Where(p => p.District != null))
        {
            var d = world.Rules.Districts!.Single(x => x.Id == p.District);
            var row = new House[d.Houses];
            for (int i = 0; i < row.Length; i++)
            {
                string id = $"{p.Id}/{i + 1}";
                long offset = (2L * i + 1) * p.Length * 1000 / (2 * row.Length);
                houses.Add(id, row[i] = new(id, p.Id, offset, d));
            }
            streets.Add(p.Id, row);
        }
    }

    internal void Hit(string id, int value) => houses[id].Damage += value;

    internal void AreaHit(string point, int value)
    {
        if (streets.TryGetValue(point, out var street))
            foreach (var h in street) h.Damage += value;
    }

    internal void Resolve(List<Impact> effects)
    {
        foreach (var h in houses.Values)
        {
            if (h.Damage == 0 || h.Life == 0) continue;
            h.Life = (int)Math.Max(0, h.Life - h.Damage);
            h.Damage = 0;
            world.Log.Add(new(world.Now, h.Life == 0 ? "collapse" : "house-damaged", h.Id, Point: h.Point, Value: h.Life));
            if (h.Life > 0) continue;
            foreach (var u in world.Actors.Where(u => u.InField && u.House == h.Id && u.Wound != Condition.Heavy))
                effects.Add(new(h.Id, u, 3, 0, true));
        }
    }

    internal void Tick()
    {
        if (houses.Count == 0) return;
        Next = long.MaxValue;
        var index = new Dictionary<(string Side, string Point), int>();
        foreach (var u in world.Actors)
        {
            if (u.Model.Kind != Kind.Person) continue;
            bool occupying = u.Order?.Mission is Mission.Hold or Mission.Occupy &&
                u.Leg == u.Route.Length && !u.Stopped && !u.Waiting;
            if (doors.TryGetValue(u, out var d))
            {
                if (!u.Active || d.House.Life <= 0 || d.Enter != occupying)
                {
                    doors.Remove(u);
                    u.Work = null;
                }
                else if (d.Due <= world.Now)
                {
                    u.House = d.Enter ? d.House.Id : null;
                    u.Work = null;
                    doors.Remove(u);
                    world.Log.Add(new(world.Now, d.Enter ? "enter" : "leave", u.Id, d.House.Id, u.Point));
                }
                else { Next = Math.Min(Next, d.Due); continue; }
            }
            if (!u.Active || u.Busy || u.Receiving || !streets.TryGetValue(u.Point, out var row)) continue;
            if (!occupying)
            {
                u.Approach = null;
                if (u.House != null) Schedule(u, houses[u.House], false);
                continue;
            }
            var key = (u.Side, u.Point);
            int i = index.GetValueOrDefault(key);
            index[key] = i + 1;
            if (u.House != null || !u.AtGoal) continue;
            var house = u.Approach is long target ? row.FirstOrDefault(x => x.Offset == target) : row[i % row.Length];
            if (house?.Life is not > 0) house = row.FirstOrDefault(x => x.Life > 0);
            if (house == null) { u.Approach = null; continue; }
            u.Approach = house.Offset;
            if (u.Offset == house.Offset) Schedule(u, house, true);
        }
    }

    private void Schedule(Unit u, House h, bool enter)
    {
        u.Work = enter ? "Входит в здание" : "Выходит из здания";
        long due = world.Now + h.Template.EntrySeconds * 1000L;
        doors[u] = (h, enter, due);
        Next = Math.Min(Next, due);
    }

    internal HouseResult[] Report()
    {
        var inside = world.Actors.Where(u => u.Holding && u.House != null).ToLookup(u => u.House);
        return houses.Values.Select(h =>
        {
            var owners = inside[h.Id].Select(u => u.Side).Distinct().ToArray();
            return new HouseResult(h.Id, h.Point, h.Offset / 1000m, h.Life, owners.Length == 1 ? owners[0] : null);
        }).ToArray();
    }
}
