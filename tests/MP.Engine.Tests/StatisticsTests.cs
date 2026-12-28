namespace MP.Engine.Tests;

public sealed class StatisticsTests
{
    [Fact]
    public void RepeatedIdentitiesAndOverlappingLossesUseDifferentCounts()
    {
        var run = new Battle(Duel()).Run();
        var person = run.Report.Unit("l-0001");
        var first = run.Report with
        {
            Units = [
                person with { Wound = Condition.Medium, Status = Status.Captured, Captor = "R", Spent = 3 },
                person with { Id = "missing", Status = Status.Pending, Spent = 7 },
                person with { Id = "car", Kind = Kind.Vehicle, Machine = Machine.Lost,
                    Wound = Condition.Fit, Status = Status.Incapacitated, Spent = 1 }
            ]
        };
        var second = run.Report with
        {
            Battle = "next",
            Units = [
                person with { Wound = Condition.Light, Status = Status.Withdrawn, Spent = 2 },
                person with { Id = "other", Status = Status.Surrendered, Wound = Condition.Fit, Spent = 0 }
            ]
        };
        var stats = BattleStatistics.FromSelected([run with { Report = first }, run with { Report = second }]);
        var totals = new ParticipationTotals(stats.Entries);
        Assert.Equal(2, totals.Battles);
        Assert.Equal(new Occurrences(3, 4), totals.Participants);
        Assert.Equal(new Occurrences(1, 2), totals.Wounded);
        Assert.Equal(new Occurrences(3, 3), totals.Unavailable);
        Assert.Equal(new Occurrences(1, 1), totals.Captured);
        Assert.Equal(new Occurrences(1, 1), totals.Withdrawn);
        Assert.Equal(new Occurrences(1, 1), totals.Surrendered);
        Assert.Equal(new Occurrences(1, 1), totals.LostVehicles);
        Assert.Equal(6, totals.Spent);
        Assert.Equal(2, new ParticipationTotals(stats.Filter(battle: "next").Entries).Spent);
    }

    [Fact]
    public void InitialTeamOwnsTheRecordAndFiltersDoNotDuplicateSideTasksOrAssignOtherGroupTasks()
    {
        var scenario = Duel(Access.Passage);
        scenario = scenario with
        {
            Groups = [
                scenario.Groups[0] with { Player = "Anna", Detachment = "North" },
                scenario.Groups[1] with { Player = "Anna", Detachment = "East" },
                new("aux", "L", "a", 0, [new("extra", "foot", 3)], Player: "Bob", Detachment: "North")
            ],
            Objectives = [.. scenario.Objectives, new("reserve", "L", Goal.Preserve, Group: "aux")],
            Transfers = [new(0, ["l-0001"], "aux")]
        };
        var run = new Battle(scenario).Run();
        var stats = BattleStatistics.FromSelected([run]);
        var view = stats.Filter(side: "L", player: "Anna", detachment: "North");
        Assert.Equal("aux", Assert.Single(view.Entries).Unit.Group);
        var task = Assert.Single(view.Goals);
        Assert.Null(task.Group);
        Assert.Equal("take", task.Result.Id);
        Assert.Equal(2, stats.Filter(player: "Bob").Goals.Length);
        Assert.Empty(stats.Filter(side: "R", detachment: "North").Entries);
        Assert.Empty(stats.Filter(player: "Ann").Goals);
    }

    [Fact]
    public void KeyPointChangesExcludeInitialAndDuplicateStatesAndKeepNeutralTransitions()
    {
        var run = new Battle(Duel(Access.Passage)).Run();
        var report = run.Report with
        {
            Journal = [
                new(0, "control", "a", "L", "a", "Held"),
                new(0, "control", "b", "R", "b", "Held"),
                new(100, "control", "a", null, "a", "Free"),
                new(200, "control", "b", null, "b", "Disputed"),
                new(210, "control", "b", null, "b", "Disputed"),
                new(500, "control", "b", "L", "b", "Held")
            ]
        };
        var selection = run with { Report = report };
        var stats = BattleStatistics.FromSelected([selection, run with { Report = run.Report with { Battle = "next" } }]);
        var change = stats.Filter(side: "R").Changes;
        Assert.Equal(2, change.Length);
        Assert.Equal(new PointResult("b", Control.Held, "R"), change[0].Before);
        Assert.Equal(new PointResult("b", Control.Disputed, null), change[0].After);
        Assert.Equal(change[0].After, change[1].Before);
        Assert.Equal(new PointResult("b", Control.Held, "L"), change[1].After);
        Assert.Equal(500, change[1].TimeMs);
        Assert.Empty(stats.Filter(battle: "next").Changes);
    }

    [Fact]
    public void VillageTotalsAgreeWithTheBattleReportOnEachSide()
    {
        var run = new Battle(Example("village")).Run();
        var stats = BattleStatistics.FromSelected([run]);
        foreach (var side in run.Report.Sides)
        {
            var totals = new ParticipationTotals(stats.Filter(side: side.Side).Entries);
            Assert.Equal(side.People + side.Vehicles, totals.Participants.Cases);
            Assert.Equal(side.Unavailable, totals.Unavailable.Cases);
            Assert.Equal(side.Spent, totals.Spent);
            Assert.Equal(side.Wounded, totals.Wounded.Cases);
            Assert.Equal(side.Dead, totals.Dead.Cases);
            Assert.Equal(side.Captured, totals.Captured.Cases);
            Assert.Equal(side.Evacuated, totals.Evacuated.Cases);
        }
    }
}
