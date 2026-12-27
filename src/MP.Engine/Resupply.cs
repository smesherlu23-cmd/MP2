using MP.Domain;

namespace MP.Engine;

// К партии присоединяются только заявки, доступные в момент начала работы.
// Более поздние получатели не используют уже прошедшее время другого участника.
internal sealed class Resupply(World world, ServiceRoutes routes)
{
    private sealed record Batch(long Due, Position Destination, Unit[] Members);
    private readonly Dictionary<(string Id, bool Mobile), Batch> pending = [];

    internal long FromStore(Depot d, ref int remaining, Actions actions) =>
        Transfer(d.Id, d.Side, d.AmmoType, new(d.Point, d.Meter), null, ref remaining, actions);

    internal long FromWorker(Unit worker, Actions actions) =>
        Transfer(worker.Id, worker.Side, worker.AmmoType, worker.Location, worker, ref worker.Ammo, actions);

    private long Transfer(string id, string side, string ammo, Position origin, Unit? worker,
        ref int remaining, Actions actions)
    {
        var key = (id, worker != null);
        bool Eligible(Unit u) => u.Side == side && u.Active && !u.Dropped && !u.Busy && !u.HelpAssigned &&
            u.Model.Service != Service.Supply && !actions.IsBusy(u) && u.Speed == 0 &&
            u.AmmoType == ammo && u.Ammo < u.Capacity;
        bool available = worker == null || worker.Active && !worker.HelpAssigned && !actions.IsBusy(worker);
        if (pending.TryGetValue(key, out var current))
        {
            var valid = current.Members.Where(u =>
                available && Eligible(u) && current.Destination == u.Location &&
                (worker == null || routes.RoundTrip(worker, u) != null)).ToArray();
            if (valid.Length < current.Members.Length)
            {
                foreach (var u in current.Members.Except(valid))
                {
                    u.Receiving = false;
                    world.Log.Add(new(world.Now, "supply-cancel", id, u.Id, current.Destination.Point));
                }
                pending[key] = current with { Members = valid };
            }
            if (valid.Length != 0 && current.Due > world.Now) return current.Due;
            pending.Remove(key);
            if (worker != null) worker.Work = null;
            if (valid.Length != 0)
            {
                foreach (var u in valid) u.Receiving = false;
                remaining -= Distribute(id, valid, remaining, ammo);
            }
        }
        if (!available || remaining == 0 || worker?.Busy == true || worker is { Speed: > 0 }) return long.MaxValue;
        var eligible = world.Actors.Where(u => !u.Receiving && Eligible(u));
        foreach (var group in eligible.GroupBy(u => u.Location))
        {
            long? travel = worker == null ? group.Key == origin ? 0 : null : routes.RoundTrip(worker, group.First());
            if (travel == null) continue;
            var members = group.ToArray();
            long due = world.Now + world.Rules.ServiceSeconds * 1000L + travel.Value;
            pending[key] = new(due, group.Key, members);
            foreach (var u in members) u.Receiving = true;
            if (worker != null) worker.Work = "Доставка боеприпасов";
            world.Log.Add(new(world.Now, "supply-start", id, Point: group.Key.Point, Value: members.Length));
            return due;
        }
        return long.MaxValue;
    }

    private int Distribute(string id, Unit[] members, int remaining, string ammo)
    {
        var needs = members.Select(u => (Unit:u, Need:u.Capacity - u.Ammo)).ToArray();
        long total = needs.Sum(n => (long)n.Need);
        int amount = (int)Math.Min(total, remaining);
        int extra = amount - needs.Sum(n => (int)((long)amount * n.Need / total));
        foreach (var n in needs.OrderByDescending(n => (long)amount * n.Need % total)
                     .ThenBy(n => n.Unit.Id, StringComparer.Ordinal))
        {
            int give = (int)((long)amount * n.Need / total) + (extra-- > 0 ? 1 : 0);
            if (give == 0) continue;
            n.Unit.Ammo += give;
            n.Unit.Received += give;
            world.Log.Add(new(world.Now, "supply", id, n.Unit.Id, n.Unit.Point, ammo, give));
        }
        return amount;
    }
}
