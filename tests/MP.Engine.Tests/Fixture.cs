global using Xunit;
global using MP.Domain;
global using MP.Application;
global using static MP.Engine.Tests.Fixture;

namespace MP.Engine.Tests;

internal static class Fixture
{
    internal static readonly Model Foot = new("foot", Kind.Person, 2, Ammo: 5, Chance: 100, Power: 2);
    internal static readonly Model Car = new("car", Kind.Vehicle, 4, Ammo: 4, Chance: 100, Power: 1,
        CrewModel: "crew", CrewCount: 2, MinimumCrew: 1);

    internal static Scenario Example(string name) =>
        Files.Load(Path.Combine(AppContext.BaseDirectory, "examples", name + ".json"));

    internal static Scenario Duel(Access mode = Access.Direct, int limit = 20) =>
        new("duel", limit, 135, new([Foot, Car, new("crew", Kind.Person, 1)],
                Observation: 100, Influence: 0),
            [new("a", 100, "field", 5), new("b", 200, "field", 4)],
            [new("a", "b", mode)],
            [new("left", "L", "a", 0, [new("l", "foot", 1)]),
             new("right", "R", "b", 0, [new("r", "foot", 1)])],
            [new("L", Mission.Hold), new("R", Mission.Hold)],
            [new("take", "L", Goal.Control, ["b"]), new("keep", "R", Goal.Hold, ["b"])]);

    internal static BattleReport Simulate(Scenario s) => new Battle(s).Run().Report;
    internal static UnitResult Unit(this BattleReport report, string id) => report.Units.Single(u => u.Id == id);
}
