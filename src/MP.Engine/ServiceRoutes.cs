using MP.Domain;

namespace MP.Engine;

// Подразделение поддержки резервируется до завершения поездки. Расстояния считаются
// внутри точек. Состояние дорог и безопасность повторно проверяются на каждом событии.
internal sealed class ServiceRoutes(World world)
{
    private readonly Dictionary<(string Side, string Point, long Offset, int Speed),
        Dictionary<(string Point, long Offset), long>> cache = [];
    private readonly ILookup<string, KeyValuePair<(string, string), Edge>> exits =
        world.Edges.ToLookup(x => x.Key.Item1);
    private readonly Dictionary<string, HashSet<string>> unavailable = [];

    internal void Refresh(Encounters encounters)
    {
        cache.Clear();
        unavailable.Clear();
        foreach (var side in world.Sides)
        {
            var excluded = world.Actors.Where(u => u.Active && u.Side != side).Select(u => u.Point).ToHashSet();
            foreach (var p in world.Points.Keys.Where(encounters.Contested)) excluded.Add(p);
            unavailable.Add(side, excluded);
        }
    }

    private long OnPoint(string point, long a, long b, int speed)
    {
        int rate = Math.Min(speed, world.Points[point].SpeedLimit);
        return (Math.Abs(a - b) + rate - 1) / rate;
    }

    private Dictionary<(string Point, long Offset), long> Distances(Unit worker)
    {
        var key = (worker.Side, worker.Point, worker.Offset, worker.Model.Speed);
        if (cache.TryGetValue(key, out var map)) return map;
        map = cache[key] = [];
        var closed = unavailable[worker.Side];
        if (closed.Contains(worker.Point)) return map;
        PriorityQueue<(string Point, long Offset), long> queue = new();
        queue.Enqueue((worker.Point, worker.Offset), 0);
        while (queue.TryDequeue(out var here, out long elapsed))
        {
            if (!map.TryAdd(here, elapsed)) continue;
            foreach (var ((a, b), edge) in exits[here.Point])
            {
                if (closed.Contains(b) || !world.Open(a,b) || !world.Open(b,a) ||
                    !world.Edges.ContainsKey((b,a))) continue;
                long travel = OnPoint(a, here.Offset, edge.Exit, worker.Model.Speed);
                queue.Enqueue((b, edge.Entrance), elapsed + travel);
            }
        }
        return map;
    }

    internal long? RoundTrip(Unit worker, Unit target)
    {
        if (worker.House != target.House) return null;
        if (!worker.Mobile && !worker.Accessible(target)) return null;
        long? fastest = null;
        foreach (var (position, elapsed) in Distances(worker))
        {
            if (position.Point != target.Point) continue;
            long time = elapsed + OnPoint(target.Point, position.Offset, target.Offset, worker.Model.Speed);
            if (fastest == null || time < fastest) fastest = time;
        }
        return fastest * 2;
    }
}
