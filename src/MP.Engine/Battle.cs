using MP.Domain;

namespace MP.Engine;

/// <summary>Один независимый расчёт. Step обрабатывает целиком ближайшую отметку времени.</summary>
public sealed class Battle
{
    public const string Version = "0.3.0";
    internal const string LegacyVersion = "0.2.0";
    public static bool SupportsVersion(string engineVersion) => engineVersion is Version or LegacyVersion;
    private readonly World world;
    private readonly Orders orders;
    private readonly Movement movement;
    private readonly Observation observation;
    private readonly Encounters encounters;
    private readonly Actions actions;
    private readonly Progress progress;
    private readonly Support support;
    private readonly Logistics logistics;
    private readonly Conduct conduct;
    private readonly Buildings buildings;
    private readonly List<EndReason> reasons = [];
    private bool initialized;

    public Battle(Scenario scenario, string engineVersion = Version)
    {
        if (!SupportsVersion(engineVersion))
            throw new InvalidOperationException($"Для точного повтора нужен движок {engineVersion}.");
        world = new World(Snapshot(scenario), engineVersion);
        orders = new(world);
        movement = new(world);
        encounters = new(world);
        observation = new(world, encounters);
        actions = new(world, encounters);
        progress = new(world, encounters);
        support = new(world);
        logistics = new(world);
        conduct = new(world);
        buildings = new(world);
    }

    // Копируем все изменяемые коллекции, чтобы изменения шаблона не влияли на текущий бой.
    private static Scenario Snapshot(Scenario s) => s with
    {
        Rules = s.Rules with { Models = [.. s.Rules.Models], Support = s.Rules.Support?.ToArray(),
            Districts = s.Rules.Districts?.ToArray(), Catalogue = s.Rules.Catalogue?.ToArray() },
        Barrages = s.Barrages?.ToArray(), Flights = s.Flights?.ToArray(), Works = s.Works?.ToArray(),
        Depots = s.Depots?.ToArray(), Decisions = s.Decisions?.ToArray(),
        Points = [.. s.Points], Links = [.. s.Links],
        Groups = s.Groups.Select(g => g with { Units = [.. g.Units] }).ToArray(),
        Orders = s.Orders.Select(o => o with { Route = o.Route?.ToArray(), Fallback = o.Fallback?.ToArray() }).ToArray(),
        Objectives = s.Objectives.Select(g => g with { Points = g.Points?.ToArray() }).ToArray(),
        Transfers = s.Transfers?.Select(t => t with { Units = [.. t.Units] }).ToArray(),
        Overrides = s.Overrides?.ToArray()
    };

    public long TimeMs => world.Now;
    public bool Finished => reasons.Count > 0;
    public int EventCount => world.Log.Count;
    public BattleReport Inspect() => CreateReport().Report;
    public IEnumerable<Entry> EventsSince(int index) => world.Log.Skip(index);
    public UnitResult Participant(string id) => world.Units[id].Result();

    public bool Step()
    {
        if (Finished) return false;
        if (initialized)
        {
            var next = Math.Min(Math.Min(movement.Next, orders.Next), Math.Min(observation.Next, actions.Next));
            next = Math.Min(next, Math.Min(progress.Next, world.Limit));
            next = Math.Min(next, Math.Min(support.Next, buildings.Next));
            next = Math.Min(next, Math.Min(logistics.Next, Math.Min(conduct.Next, observation.NextReport)));
            long elapsed = next - world.Now;
            if (elapsed <= 0) throw new InvalidOperationException("Игровые часы остановились.");
            world.Now = next;
            movement.Advance(elapsed);
        }
        initialized = true;
        orders.Apply();
        conduct.Conditions();
        movement.Plan();
        buildings.Tick();
        if (world.Rules.Districts?.Length > 0) movement.Plan();
        actions.InterruptInvalid();
        bool due = support.Next == world.Now;
        var effects = support.Tick(buildings, encounters);
        var started = actions.Resolve(effects, buildings);
        if (due) orders.Apply(true);
        if (started.Count > 0 || due) movement.Plan();
        actions.InterruptInvalid();
        logistics.Update(encounters, actions);
        conduct.Conditions();
        movement.Plan();

        List<Sight>? sights = null;
        if (observation.Next == world.Now)
        {
            sights = observation.Scan();
        }
        observation.Deliver();
        conduct.Resolve();
        conduct.Conditions();
        movement.Plan();
        actions.InterruptInvalid();
        encounters.Update(started);
        progress.Update();
        if (world.Now == world.Limit) reasons.Add(EndReason.TimeLimit);
        if (world.Sides.Any(s => !world.Actors.Any(u => u.Side == s && u.Available) && !logistics.Recoverable(s)))
            reasons.Add(EndReason.SideOut);
        if (progress.AllFinal) reasons.Add(EndReason.ObjectivesFinal);
        if (Finished) actions.InterruptInvalid(true);
        else if (sights != null) actions.Start(sights);
        return true;
    }

    public RunRecord Run(CancellationToken cancellationToken = default)
    {
        while (!Finished)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Step();
        }
        return CreateReport();
    }

    public RunRecord Stop()
    {
        if (!initialized) Step();
        if (!Finished)
        {
            reasons.Add(EndReason.GameMaster);
            actions.InterruptInvalid(true);
        }
        return CreateReport();
    }

    private RunRecord CreateReport()
    {
        var units = world.Units.Values.OrderBy(u => u.Id, StringComparer.Ordinal).Select(u => u.Result()).ToArray();
        var sides = world.Sides.Select(side =>
        {
            var all = units.Where(u => u.Side == side).ToArray();
            var present = all.Where(u => u.Status != Status.Pending).ToArray();
            return new Summary(side, present.Count(u => u.Kind == Kind.Person),
                present.Count(u => u.Kind == Kind.Vehicle), present.Count(u => u.Wound is Condition.Light or Condition.Medium),
                present.Count(u => u.Wound == Condition.Heavy), present.Count(u => u.Machine == Machine.Lost),
                present.Sum(u => u.Spent), all.Length - present.Length,
                present.Count(u => u.Status == Status.Evacuated), present.Count(u => u.Status == Status.Captured),
                present.Count(u => u.Status == Status.Surrendered), present.Count(u => u.Status == Status.Withdrawn),
                present.Count(u => u.Status is Status.Incapacitated or Status.Captured or Status.Surrendered or Status.Evacuated));
        }).ToArray();
        var goals = world.Input.Objectives.OrderBy(g => g.Id, StringComparer.Ordinal).Select(progress.Evaluate).ToArray();
        var log = world.Log.ToList();
        foreach (var decision in (world.Input.Decisions ?? []).OrderBy(d => d.Objective, StringComparer.Ordinal))
        {
            int i = Array.FindIndex(goals, g => g.Id == decision.Objective);
            log.Add(new(world.Now, "decision", decision.Objective, decision.Outcome.ToString(), Detail: decision.Reason));
            goals[i] = goals[i] with { Outcome = decision.Outcome };
        }
        var report = new BattleReport(world.Input.Id, world.Input.Seed, world.Now, [.. reasons], sides,
            goals, [.. progress.Points.Values], units, [.. log], support.Report(), buildings.Report(),
            logistics.Stocks(), logistics.Inventory(), [.. observation.History]);
        return new(world.EngineVersion, Snapshot(world.Input), report);
    }
}
