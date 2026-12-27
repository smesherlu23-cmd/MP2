using MP.Domain;

namespace MP.Engine;

internal sealed class Support
{
    private readonly World world;
    private readonly Dictionary<string, SupportProfile> profiles;
    private readonly Dictionary<string, SupportResult> status = [];
    private readonly Dictionary<string, long> schedule = [];
    private readonly Barrage[] series;
    private readonly Flight[] flights;
    internal long Next => schedule.Count == 0 ? long.MaxValue : schedule.Values.Min();
    internal SupportResult[] Report() => [.. status.Values];

    internal Support(World world)
    {
        this.world = world;
        profiles = (world.Rules.Support ?? []).ToDictionary(x => x.Id);
        series = (world.Input.Barrages ?? []).OrderBy(x => x.Id, StringComparer.Ordinal).ToArray();
        flights = (world.Input.Flights ?? []).OrderBy(x => x.Id, StringComparer.Ordinal).ToArray();
        foreach (var b in series)
        {
            status[b.Id] = new(b.Id, b.Cancelled ? "cancelled" : "pending", 0, b.Count);
            if (!b.Cancelled) schedule[b.Id] = b.AtSeconds * 1000L;
            else world.Log.Add(new(0, "cancelled", b.Id, b.Side, b.Point, "Условие начала не выполнено"));
        }
        foreach (var f in flights)
        {
            status[f.Id] = new(f.Id, "pending", 0, 1, Machine.Intact,
                world.Actors.Where(u => u.OnBoard == f.Id).Select(u => u.Id).ToArray());
            schedule[f.Id] = f.AtSeconds * 1000L;
        }
    }

    internal List<Impact> Tick(Buildings houses, Encounters encounters)
    {
        List<Impact> effects = [];
        if (world.Now != Next) return effects;
        foreach (var b in series)
        {
            if (schedule.GetValueOrDefault(b.Id, -1) != world.Now) continue;
            var profile = profiles[b.Profile];
            int n = status[b.Id].Completed + 1;
            world.Log.Add(new(world.Now, "volley", b.Id, b.Side, b.Point, encounters.References(b.Point), n));
            Area(b.Id, b.Point, profile, houses, effects);
            bool last = b.Count == n;
            status[b.Id] = new(b.Id, last ? "complete" : "active", n, b.Count - n);
            if (last)
            {
                schedule.Remove(b.Id);
                world.Completed.Add(b.Id);
            }
            else schedule[b.Id] += profile.IntervalSeconds * 1000L;
        }
        foreach (var f in flights)
        {
            if (schedule.GetValueOrDefault(f.Id, -1) != world.Now) continue;
            schedule.Remove(f.Id);
            var prior = status[f.Id];
            var aircraft = prior.Aircraft!.Value;
            var defenders = world.Actors.Where(u => u.Point == f.Point && u.Side != f.Side &&
                u.Active && !u.Busy && !u.EquipmentBroken && u.Ammo > 0 &&
                Math.Max(u.Model.AirDefense, u.Gear?.AirDefense ?? 0) > 0).ToArray();
            if (prior.State == "pending" && defenders.Length > 0)
            {
                var defender = defenders[Chance.Pick(Chance.Key(world.Input.Seed, world.Now, "defence", f.Id), defenders.Length)];
                int rating = Math.Max(defender.Model.AirDefense, defender.Gear?.AirDefense ?? 0);
                var check = Chance.Test(world.Rules, rating, 0, Chance.Key(world.Input.Seed, world.Now, "air", f.Id));
                defender.Ammo--;
                defender.Spent++;
                world.Log.Add(new(world.Now, "air-defence", defender.Id, f.Id, f.Point, Value: 1, Check: check));
                if (check.Success)
                {
                    int result = Chance.Pick(Chance.Key(world.Input.Seed, world.Now, "air-result", f.Id), 4);
                    aircraft = result switch { 0 or 1 => Machine.Damaged, 2 => Machine.Disabled, _ => Machine.Lost };
                    if (result == 1)
                    {
                        schedule[f.Id] = world.Now + f.DelaySeconds * 1000L;
                        status[f.Id] = prior with { State = "delayed", Aircraft = aircraft };
                        world.Log.Add(new(world.Now, "delayed", f.Id, f.Aircraft, f.Point));
                        continue;
                    }
                }
            }
            bool landed = aircraft is Machine.Intact or Machine.Damaged;
            string state = landed ? "complete" : aircraft == Machine.Lost ? "lost" : "aborted";
            world.Log.Add(new(world.Now, "flight", f.Id, f.Aircraft, f.Point, state));
            foreach (var id in prior.OnBoard!)
            {
                var u = world.Units[id];
                if (aircraft != Machine.Lost && (!landed || u.Group == f.Crew)) continue;
                u.Point = f.Point;
                u.Offset = 0;
                u.OnBoard = null;
                if (aircraft == Machine.Lost)
                {
                    ulong key = Chance.Key(world.Input.Seed, world.Now, "onboard", f.Id, id);
                    effects.Add(new(f.Id, u, 1 + Chance.Pick(key, 3), key, true));
                }
                else world.Log.Add(new(world.Now, "land", id, f.Id, f.Point));
            }
            status[f.Id] = new(f.Id, state, 1, 0, aircraft,
                prior.OnBoard.Where(id => world.Units[id].OnBoard != null).ToArray());
            if (!landed) continue;
            world.Completed.Add(f.Id);
            if (f.Profile != null) Area(f.Id, f.Point, profiles[f.Profile], houses, effects);
        }
        return effects;
    }

    private void Area(string source, string point, SupportProfile profile, Buildings houses, List<Impact> effects)
    {
        foreach (var u in world.Actors)
        {
            if (u.Point != point || !u.InField || u.Lost || u.Wound == Condition.Heavy) continue;
            var key = Chance.Key(world.Input.Seed, world.Now, "support", source, u.Id);
            if (Chance.Pick(key, 100) >= profile.Accuracy) continue;
            int spread = Chance.Pick(Chance.Key(world.Input.Seed, world.Now, "deviation", source, u.Id),
                profile.Spread * 2 + 1) - profile.Spread;
            effects.Add(new(source, u, Math.Max(0, profile.Power + spread), key));
        }
        if (profile.BuildingDamage > 0 &&
            Chance.Pick(Chance.Key(world.Input.Seed, world.Now, "building", source), 100) < profile.Accuracy)
            houses.AreaHit(point, profile.BuildingDamage);
    }
}
