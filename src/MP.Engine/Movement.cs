using MP.Domain;

namespace MP.Engine;

internal sealed class Movement(World world)
{
    internal long Next { get; private set; }

    internal void Advance(long elapsed)
    {
        foreach (var u in world.Actors)
        {
            if (u.Speed == 0) continue;
            long delta = u.Destination - u.Offset;
            long moved = Math.Min(Math.Abs(delta), elapsed * u.Speed);
            u.Offset += Math.Sign(delta) * moved;
            u.Distance += moved;
            if (u.Offset == u.Destination && u.Leg == u.Route.Length)
                world.Log.Add(new(world.Now, "reached", u.Id, Point: u.Point));
        }
    }

    internal void Plan()
    {
        Next = long.MaxValue;
        // Только идущие вместе с одинаковым приказом разделяют темп.
        Dictionary<(string Group, string Target, string Point, int Leg, long Offset), int> pace = [];
        foreach (var u in world.Actors)
        {
            u.Speed = 0;
            if (!u.Mobile || u.Stopped || u.Order == null || u.Waiting || u.Busy || u.House != null) continue;
            while (u.Leg < u.Route.Length)
            {
                var next = u.Route[u.Leg];
                var edge = world.Edges[(u.Point, next)];
                if (u.Offset != edge.Exit || !world.Open(u.Point, next)) break;
                world.Log.Add(new(world.Now, "cross", u.Id, next, u.Point));
                u.Point = next;
                u.Offset = edge.Entrance;
                u.Leg++;
            }
            if (u.AtGoal)
            {
                if (u.Order.Mission == Mission.Withdraw)
                {
                    u.Withdrawn = true;
                    world.Log.Add(new(world.Now, "withdrawn", u.Id, Point: u.Point));
                }
                continue;
            }
            u.Destination = u.Leg < u.Route.Length
                ? world.Edges[(u.Point, u.Route[u.Leg])].Exit : u.Approach ?? u.Order.Meter!.Value * 1000L;
            if (u.Destination == u.Offset)
            {
                u.Waiting = true;
                u.WaitReason = "Переход закрыт";
                continue;
            }
            var key = (u.Group, u.Order.Target, u.Point, u.Leg, u.Offset);
            u.Speed = Math.Min(u.Model.Speed, world.Points[u.Point].SpeedLimit);
            pace[key] = Math.Min(u.Speed, pace.GetValueOrDefault(key, int.MaxValue));
        }
        foreach (var u in world.Actors)
        {
            if (u.Speed == 0) continue;
            u.Speed = pace[(u.Group, u.Order!.Target, u.Point, u.Leg, u.Offset)];
            var distance = Math.Abs(u.Destination - u.Offset);
            Next = Math.Min(Next, world.Now + (distance + u.Speed - 1) / u.Speed);
        }
        foreach (var u in world.Units.Values)
            u.FollowVehicle();
    }
}
