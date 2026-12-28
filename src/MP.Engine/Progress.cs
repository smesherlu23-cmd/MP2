using MP.Domain;

namespace MP.Engine;

internal sealed class Progress(World world, Encounters encounters)
{
    internal readonly Dictionary<string, PointResult> Points = [];
    private readonly Dictionary<string, long> lost = [];
    private readonly Dictionary<string, Unit[]> initial = [];
    internal long Next { get; private set; }
    internal bool AllFinal { get; private set; }

    internal void Update()
    {
        var holders = world.Actors.Where(u => u.Holding).ToLookup(u => u.Point);
        var stateByPoint = new Dictionary<string, PointResult>();
        foreach (var id in world.Points.Keys)
        {
            var local = holders[id];
            var sides = local.Select(u => u.Side).Distinct().ToArray();
            // Скрытый гарнизон сохраняет своё положение. До контакта он не
            // оспаривает контроль группы, удерживающей пространство снаружи.
            if (sides.Length > 1 && !encounters.Contested(id))
            {
                var known = local.Where(u => u.House == null ||
                    world.Discovered.Contains((u.Side == world.Sides[0] ? world.Sides[1] : world.Sides[0], u.Id)))
                    .Select(u => u.Side).Distinct().ToArray();
                if (known.Length == 1) sides = known;
            }
            bool contested = sides.Length > 1 || encounters.Contested(id);
            Control state = (sides.Length, contested) switch
            {
                (0, false) => Control.Free,
                (0, true) => Control.Grey,
                (_, true) => Control.Disputed,
                _ => Control.Held
            };
            stateByPoint[id] = new(id, state, state == Control.Held ? sides[0] : null);
        }
        foreach (var side in world.Sides)
            MarkRear(stateByPoint, side);
        foreach (var (id, p) in stateByPoint)
        {
            if (Points.GetValueOrDefault(id) == p) continue;
            Points[id] = p;
            world.Log.Add(new(world.Now, "control", id, p.Owner, id, p.Control.ToString()));
        }
        Next = long.MaxValue;
        AllFinal = world.Input.Objectives.Length > 0;
        foreach (var goal in world.Input.Objectives)
        {
            if (goal.Goal is Goal.Arrive or Goal.Preserve && !initial.ContainsKey(goal.Id))
                initial[goal.Id] = world.Actors.Where(u => u.Side == goal.Side &&
                    (goal.Group == null || u.Group == goal.Group)).ToArray();
            if (goal.Goal != Goal.Hold)
            {
                AllFinal = false;
                continue;
            }
            long deadline = (goal.UntilSeconds ?? world.Input.LimitSeconds) * 1000L;
            if (Points[goal.Points![0]].Owner != goal.Side) lost.TryAdd(goal.Id, world.Now);
            if (lost.ContainsKey(goal.Id) || deadline <= world.Now) continue;
            Next = Math.Min(Next, deadline);
            AllFinal = false;
        }
    }

    private void MarkRear(Dictionary<string, PointResult> state, string side)
    {
        var rear = world.Points.Values.Where(p => p.RearOf == side && state[p.Id].Control == Control.Free)
            .Select(p => p.Id).ToArray();
        if (rear.Length == 0) return;
        var exits = world.Edges.Keys.Where(x => world.Open(x.Item1, x.Item2)).ToLookup(x => x.Item1, x => x.Item2);
        var starts = world.Actors.Where(u => u.Active && u.Side != side).Select(u => u.Point).Distinct().ToArray();
        HashSet<string> Reachable(bool respectControl)
        {
            var seen = new HashSet<string>();
            var queue = new Queue<string>(starts);
            while (queue.TryDequeue(out var point))
            {
                if (respectControl && state[point].Owner == side || !seen.Add(point)) continue;
                foreach (var next in exits[point]) queue.Enqueue(next);
            }
            return seen;
        }
        // Изолированный участок карты сам по себе тылом не считается.
        var connected = Reachable(false);
        var reachable = Reachable(true);
        foreach (var id in rear)
            if (connected.Contains(id) && !reachable.Contains(id))
                state[id] = new(id, Control.Protected, side);
    }

    internal GoalResult Evaluate(Objective goal)
    {
        // Сохранённые варианты 0.2.0 применяли флаг ко всем измеримым задачам.
        bool strict = goal.Strict && (goal.Goal == Goal.Arrive || world.Legacy);
        int actual, required;
        switch (goal.Goal)
        {
            case Goal.Control:
                required = goal.Points!.Length;
                actual = goal.Points.Count(id => Points.GetValueOrDefault(id)?.Owner == goal.Side);
                break;
            case Goal.Hold:
                required = goal.UntilSeconds ?? world.Input.LimitSeconds;
                actual = (int)Math.Min(required, lost.GetValueOrDefault(goal.Id, world.Now) / 1000L);
                break;
            case Goal.Arrive:
            case Goal.Preserve:
                var units = initial.TryGetValue(goal.Id, out var assigned) ? assigned :
                    world.Actors.Where(u => u.Side == goal.Side && (goal.Group == null || goal.Group == u.Group)).ToArray();
                required = strict ? units.Length : goal.Required ?? units.Length;
                actual = units.Count(u => goal.Goal == Goal.Preserve ?
                    (u.Available || u.Withdrawn && u.Fit && !u.Lost) :
                    (u.Available || u.Withdrawn) && u.AtGoal && u.Point == goal.Points![0]);
                if (goal.Goal == Goal.Arrive && strict && goal.Group != null && world.FailedGroups.Contains(goal.Group))
                    return new(goal.Id, goal.Side, goal.Goal, actual, required, Outcome.Failure);
                break;
            default:
                return new(goal.Id, goal.Side, goal.Goal, 0, 0, Outcome.ForGM);
        }
        return new(goal.Id, goal.Side, goal.Goal, actual, required,
            actual >= required && required > 0 ? Outcome.Success : actual > 0 && !strict ? Outcome.Partial : Outcome.Failure);
    }
}
