namespace MP.Engine.Tests;

public sealed class ResolutionTests
{
    [Fact]
    public void SimultaneousActionsIncludeBoundaryAndApplyBothResults()
    {
        var report = Simulate(Duel(limit: 5));
        Assert.Equal(5000, report.TimeMs);
        Assert.Contains(EndReason.TimeLimit, report.Reasons);
        Assert.Contains(EndReason.SideOut, report.Reasons);
        Assert.All(report.Units, u =>
        {
            Assert.Equal(Condition.Medium, u.Wound);
            Assert.Equal(4, u.Ammo);
            Assert.Equal(1, u.Spent);
        });
        Assert.Equal(2, report.Journal.Count(e => e.Event == "roll"));
    }

    [Fact]
    public void TwoSimultaneousImpactsKeepStrongestWoundAndOneRequest()
    {
        // Одна точка и один участок наблюдения, оба исполнителя видят одну цель.
        var s = Duel(Access.Passage);
        s.Groups[1] = s.Groups[1] with { Point = "a" };
        s.Rules.Models[1] = Foot with { Id = "second", Power = 1 };
        s.Groups[0] = s.Groups[0] with { Units = [new("one", "foot", 1), new("two", "second", 1)] };
        s.Orders[1] = new("R", Mission.Reserve);
        var report = Simulate(s);
        Assert.Equal(Condition.Medium, report.Unit("r-0001").Wound);
        Assert.Equal(2, report.Journal.Count(e => e.Event == "impact"));
        Assert.Single(report.Journal, e => e.Event == "aid-request");
        Assert.Equal(1, report.Sides.Single(x => x.Side == "R").Wounded);
    }

    [Fact]
    public void NoSpendingOnInterruptionButMissConsumesAmmo()
    {
        var s = Duel(limit: 5);
        s.Rules.Models[0] = Foot with { Chance = 0 };
        var r = Simulate(s with { Orders = [.. s.Orders, new("L", Mission.Reserve, AtSeconds: 4)] });
        Assert.Equal(0, r.Unit("l-0001").Spent);
        Assert.Equal(1, r.Unit("r-0001").Spent);
        Assert.All(r.Units, u => Assert.Equal(Condition.Fit, u.Wound));
        Assert.Contains(r.Journal, e => e.Event == "cancel" && e.TimeMs == 4000);
    }

    [Fact]
    public void OneVehicleIsDisabledWithoutGroupDamage()
    {
        var s = Duel(limit: 5);
        s.Groups[1] = s.Groups[1] with { Units = [new("v", "car", 2)] };
        s.Orders[1] = new("R", Mission.Reserve);
        var r = Simulate(s);
        Assert.Single(r.Units, u => u.Machine == Machine.Disabled);
        Assert.Single(r.Units, u => u.Machine == Machine.Intact);
        Assert.Equal(4, r.Units.Count(u => u.Vehicle != null));
    }

    [Theory]
    [InlineData(5, 6000, 0)]
    [InlineData(6, 5000, 1)]
    public void ArrivalAtSameTimeCountsButFutureDoesNot(int at, int end, int pending)
    {
        var s = Duel(limit: 6);
        s.Orders[0] = new("L", Mission.Reserve);
        var r = Simulate(s with
        {
            Groups = [.. s.Groups, new("extra", "L", "a", 10, [new("x", "foot", 1)], at)]
        });
        Assert.Equal(end, r.TimeMs);
        Assert.Equal(pending, r.Sides.Single(x => x.Side == "L").Pending);
    }

    [Fact]
    public void ObservationDoesNotStartAnEncounter()
    {
        var s = Duel(Access.Observe) with { Objectives = [] };
        var r = Simulate(s);
        Assert.Contains(r.Journal, e => e.Event == "report");
        Assert.DoesNotContain(r.Journal, e => e.Event is "roll" or "start");
        Assert.All(r.Points, p => Assert.Equal(Control.Held, p.Control));
    }

    [Fact]
    public void SharedObservationDoesNotGiveRepeatedChecks()
    {
        var original = Duel(Access.Observe, 1);
        var single = Simulate(original);
        original.Groups[0] = original.Groups[0] with { Units = [new("l", "foot", 37)] };
        var many = Simulate(original);
        Assert.Equal(single.Journal.Where(e => e.Event == "observation" && e.Subject == "L"),
            many.Journal.Where(e => e.Event == "observation" && e.Subject == "L"));
        Assert.Equal(2, many.Journal.Count(e => e.Event == "observation"));
    }

    [Fact]
    public void RollAppliesAfterOpeningActionAndPersistsAcrossIntervals()
    {
        var s = Duel(limit: 26);
        s.Rules.Models[0] = Foot with { Protection = 10 };
        var r = Simulate(s);
        Assert.Equal(2, r.Journal.Count(e => e.Event == "roll"));
        var attempts = r.Journal.Where(e => e.Event == "attempt" && e.Subject == "l-0001").ToArray();
        Assert.Equal(3, attempts.Length);
        Assert.Null(attempts[0].Check!.Face);
        Assert.NotNull(attempts[1].Check!.Face);
        Assert.Equal(attempts[1].Check!.Face, attempts[2].Check!.Face);
        Assert.Equal(3, r.Unit("l-0001").Spent);
    }

    [Fact]
    public void IndependentRoutesReportPartialControl()
    {
        var r = Simulate(Example("paths"));
        Assert.Equal(Outcome.Partial, r.Objectives.Single(g => g.Side == "Запад").Outcome);
        Assert.Equal("Мост", r.Unit("A-0002").Position!.Point);
        Assert.Equal("Парк", r.Unit("A-0001").Position!.Point);
        Assert.Contains(r.Journal, e => e.Event == "stopped" && e.Subject == "A-0001");
    }

    [Fact]
    public void DiceAdjustRelativeChance()
    {
        Assert.Equal(new decimal[] { -10, -5, 0, 0, 5, 10 },
            Enumerable.Range(1, 6).Select(i => Chance.Modifier(6, 10, i)));
        Assert.Equal(42.75m, Chance.Final(50, -5, -5));
        Assert.Equal(100m, Chance.Final(95, 10, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => Chance.Modifier(6, 13, 1));
    }
}
