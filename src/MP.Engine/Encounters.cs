using MP.Domain;

namespace MP.Engine;

// Первая и вторая точки соответствуют постоянному порядку сторон, а не порядку действий.
internal readonly record struct Area(string First, string Second);
internal sealed record Stage(int Number, int FirstFace, int SecondFace, int Capabilities);

internal sealed class Encounters(World world)
{
    private readonly Dictionary<Area, Stage> current = [];
    private readonly Dictionary<Area, int> numbers = [];

    internal Area Location(Unit source, Unit target) => source.Side == world.Sides[0]
        ? new(source.Point, target.Point) : new(target.Point, source.Point);
    internal int? Face(Area area, string side) => current.TryGetValue(area, out var stage)
        ? side == world.Sides[0] ? stage.FirstFace : stage.SecondFace : null;

    internal bool Contested(string point) => current.Keys.Any(a => a.First == point || a.Second == point);
    internal string References(string point) => string.Join(", ", current
        .Where(x => x.Key.First == point || x.Key.Second == point)
        .Select(x => $"{x.Key.First}/{x.Key.Second} #{x.Value.Number}"));

    internal void Update(HashSet<Area> started)
    {
        if (current.Count + started.Count == 0) return;
        var index = world.Actors.Where(u => u.Active).ToLookup(u => (u.Side, u.Point));
        static int Capabilities(IEnumerable<Unit> units)
        {
            int state = 0;
            foreach (var u in units)
                state |= (u.Ready && u.Order != null && u.Order.Mission != Mission.Reserve ? 1 : 0) |
                    (u.Speed > 0 ? 2 : 0) | (u.Holding ? 4 : 0) | 8;
            return state;
        }
        foreach (var area in current.Keys.Union(started).OrderBy(a => a.First, StringComparer.Ordinal)
                     .ThenBy(a => a.Second, StringComparer.Ordinal).ToArray())
        {
            int a = Capabilities(index[(world.Sides[0], area.First)]);
            int b = Capabilities(index[(world.Sides[1], area.Second)]);
            int signature = a | (b << 4);
            bool ongoing = a != 0 && b != 0 && ((a & 1) != 0 &&
                world.AccessBetween(area.First, area.Second) == Access.Direct || (b & 1) != 0 &&
                world.AccessBetween(area.Second, area.First) == Access.Direct);
            if (current.TryGetValue(area, out var previous))
            {
                if (ongoing && previous.Capabilities == signature) continue;
                current.Remove(area);
                world.Log.Add(new(world.Now, "stage-end", area.First, area.Second, Value: previous.Number));
            }
            if (!ongoing && !started.Contains(area)) continue;
            if (!ongoing && previous != null) continue;
            int n = numbers[area] = numbers.GetValueOrDefault(area) + 1;
            int Roll(string side)
            {
                var face = 1 + Chance.Pick(Chance.Key(world.Input.Seed, world.Now,
                    "stage", area.First, area.Second, side, n.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    world.Rules.Dice);
                world.Log.Add(new(world.Now, "roll", side, area.Second, area.First, Value: face));
                return face;
            }
            world.Log.Add(new(world.Now, "stage-start", area.First, area.Second, Value: n));
            var stage = new Stage(n, Roll(world.Sides[0]), Roll(world.Sides[1]), signature);
            if (ongoing) current[area] = stage;
            else world.Log.Add(new(world.Now, "stage-end", area.First, area.Second, Value: n));
        }
    }
}
