namespace MP.Engine.Tests;

public sealed class RuleTests
{
    [Fact]
    public void StrictIsOnlyUsedForFullGroupArrival()
    {
        var s = Duel(Access.Passage, 2);
        s.Groups[0] = s.Groups[0] with { Units = [new("l", "foot", 2)] };
        s = s with
        {
            Overrides = [new("l-0002", Wound: Condition.Medium)],
            Objectives = [
                new("take", "L", Goal.Control, ["a", "b"], Strict: true),
                new("keep", "L", Goal.Hold, ["a"], UntilSeconds: 10, Strict: true),
                new("save", "L", Goal.Preserve, Required: 1, Strict: true),
                new("save-all", "L", Goal.Preserve, Required: 2, Strict: true),
                new("arrive", "L", Goal.Arrive, ["a"], "left", Required: 1, Strict: true),
                new("arrive-part", "L", Goal.Arrive, ["a"], "left")
            ]
        };
        var goals = Simulate(s).Objectives.ToDictionary(x => x.Id);
        Assert.Equal(Outcome.Partial, goals["take"].Outcome);
        Assert.Equal(Outcome.Partial, goals["keep"].Outcome);
        Assert.Equal(Outcome.Success, goals["save"].Outcome);
        Assert.Equal(Outcome.Partial, goals["save-all"].Outcome);
        Assert.Equal(Outcome.Failure, goals["arrive"].Outcome);
        Assert.Equal(2, goals["arrive"].Required);
        Assert.Equal(Outcome.Partial, goals["arrive-part"].Outcome);

        var old = new Battle(s, "0.2.0").Run();
        Assert.Equal(Outcome.Failure, old.Report.Objectives.Single(x => x.Id == "take").Outcome);
        Assert.Equal("0.2.0", Files.Replay(Files.Read<RunRecord>(Files.Write(old))).EngineVersion);
        Assert.Throws<InvalidOperationException>(() => Files.Replay(old with { EngineVersion = "unknown" }));
    }

    [Theory]
    [InlineData(false, 13)]
    [InlineData(true, 8)]
    public void ObservationUsesVisibleCountOneWatchersEquipmentAndElapsedTime(bool broken, int bonus)
    {
        var s = Duel(Access.Passage, 20);
        s.Groups[0] = s.Groups[0] with { Units = [new("l", "foot", 2)] };
        s.Groups[1] = s.Groups[1] with { Point = "a", Units = [new("r", "foot", 37)] };
        s.Points[0] = s.Points[0] with { VisibleLimit = 3, Visibility = -3 };
        s = s with
        {
            Orders = [new("L", Mission.Reserve), new("R", Mission.Reserve)],
            Rules = s.Rules with
            {
                Observation = 50, Weather = -2, Light = 1, VisibleBonus = 12, LargeGroup = 5,
                WatchBonus = 5, WatchSeconds = 10,
                Catalogue = [new("kit", "standard", 0, 0, ObservationBonus: 8)]
            },
            Overrides = [new("l-0001", Equipment: "kit", Training: 3, Broken: broken), new("l-0002", Training: 6)]
        };
        var run = new Battle(s).Run();
        var checks = run.Report.Journal.Where(e => e.Event == "observation" && e.Subject == "L").ToArray();
        Assert.All(checks, e => Assert.Equal(3, e.Value));
        // Три видимых участника из пяти дают половину поправки (6), условия дают −4.
        // Подготовка с комплектом даёт 11, со сломанным выбирается второй участник (6).
        Assert.Equal(new[] { bonus, bonus + 5, bonus + 5 }, checks.Select(e => e.Check!.Adjustment));
        Files.Replay(Files.Read<RunRecord>(Files.Write(run)));
    }

    [Fact]
    public void OutsideWatcherCannotLendTrainingToAnotherPostInsideTheHouse()
    {
        var s = Duel(Access.Passage, 10);
        s.Rules.Models[0] = Foot with { Chance = 0 };
        s.Groups[0] = s.Groups[0] with { Units = [new("l", "foot", 1), new("v", "car", 1)] };
        s.Groups[1] = s.Groups[1] with { Point = "a", Meter = 50 };
        s.Points[0] = s.Points[0] with { District = "homes" };
        s.Orders[0] = new("L", Mission.Reserve);
        var result = Simulate(s with
        {
            Objectives = [],
            Overrides = [new("l-0001", Training: 20)],
            Rules = s.Rules with { WatchBonus = 0, Districts = [new("homes", 1, 1, 1)] }
        });
        var checks = result.Journal.Where(e => e.Event == "observation" && e.Subject == "L").ToArray();
        Assert.Equal(new[] { 20, 0 }, checks.Select(e => e.Check!.Adjustment));
        var report = Assert.Single(result.Observations!, e => e.TimeMs == 10000 && e.Side == "L" && e.Presence);
        Assert.Equal("v-0001", Assert.Single(report.Observers));
    }

    [Fact]
    public void GapInCoverageResetsObservationTime()
    {
        var s = Duel(Access.Observe, 20);
        s = s with { Rules = s.Rules with { Observation = 0, WatchBonus = 30, WatchSeconds = 10 } };
        var checks = Simulate(s).Journal.Where(e => e.Event == "observation" && e.Subject == "L").ToArray();
        Assert.Equal(new long[] { 0, 20000 }, checks.Select(e => e.TimeMs));
        Assert.All(checks, e => Assert.Equal(0, e.Check!.Adjustment));
    }

    [Fact]
    public void ObservationUsesTheActiveEncounterRollOnlyAfterItStarts()
    {
        var s = Duel(Access.Direct, 10);
        s.Rules.Models[0] = Foot with { Protection = 30 };
        var r = Simulate(s);
        var checks = r.Journal.Where(e => e.Event == "observation" && e.Subject == "L").ToArray();
        Assert.Null(checks[0].Check!.Face);
        Assert.Equal(Assert.Single(r.Journal, e => e.Event == "roll" && e.Subject == "L").Value,
            checks[1].Check!.Face);
    }

    private static Scenario FlightScenario()
    {
        var s = Duel(Access.Passage, 12);
        s.Rules.Models[0] = Foot with { AirDefense = 100 };
        return s with
        {
            Groups = [.. s.Groups, new("pass", "R", "b", 0, [new("pass", "foot", 3)]),
                new("air", "R", "b", 0, [new("c", "crew", 2)])],
            Flights = [new("flight","R","a",1,"транспорт","air","pass")],
            Orders = [new("R", Mission.Reserve), new("L", Mission.Reserve)],
            Rules = s.Rules with { OnBoardInjuryChance = 0 }
        };
    }

    [Fact]
    public void DamagedFlightChecksPeopleOnceAndDoesNotLandWithoutCrew()
    {
        var s = FlightScenario();
        var delayed = Enumerable.Range(0, 100).Select(seed => Simulate(s with { Seed = seed }))
            .First(r => r.Journal.Any(e => e.Event == "delayed"));
        Assert.Equal(Machine.Damaged, delayed.Support![0].Aircraft);
        Assert.Equal("complete", delayed.Support[0].State);
        Assert.Equal(2, delayed.Support[0].OnBoard!.Length);
        var checks = delayed.Journal.Where(e => e.Event == "onboard-check").ToArray();
        Assert.Equal(5, checks.Length);
        Assert.All(checks, e => Assert.Equal(1000, e.TimeMs));
        Assert.Equal(5, checks.Select(e => e.Target).Distinct().Count());

        var injured = new Battle(s with
        {
            Seed = delayed.Seed, Rules = s.Rules with { OnBoardInjuryChance = 100 }
        }).Run();
        var flight = Assert.Single(injured.Report.Support!);
        Assert.Equal(Machine.Damaged, flight.Aircraft);
        Assert.Equal("aborted", flight.State);
        Assert.Equal(5, flight.OnBoard!.Length);
        Assert.All(flight.OnBoard, id =>
        {
            var u = injured.Report.Unit(id);
            Assert.Equal(Status.OnBoard, u.Status);
            Assert.Null(u.Position);
            Assert.True(u.Wound is Condition.Light or Condition.Medium);
            Assert.Single(injured.Report.Journal, e => e.Event == "impact" && e.Target == id);
        });
        Assert.DoesNotContain(injured.Report.Journal, e => e.Event is "land" or "delayed");
        Files.Replay(Files.Read<RunRecord>(Files.Write(injured)));
        var old = new Battle(injured.Scenario, "0.2.0").Run();
        Assert.DoesNotContain(old.Report.Journal, e => e.Event == "onboard-check");
        Assert.Equal("complete", old.Report.Support![0].State);
        Files.Replay(old);
    }

    [Fact]
    public void ObservationAndFlightSettingsAreValidated()
    {
        var s = Duel();
        foreach (var invalid in new[]
        {
            s.Rules with { WatchSeconds = 0 }, s.Rules with { VisibleBonus = 101 },
            s.Rules with { WatchBonus = -1 }, s.Rules with { OnBoardInjuryChance = 101 },
            s.Rules with { Catalogue = [new("bad", "type", 0, 0, ObservationBonus: -101)] }
        })
            Assert.Throws<ArgumentException>(() => new Battle(s with { Rules = invalid }));
    }
}
