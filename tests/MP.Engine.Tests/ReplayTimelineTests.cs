namespace MP.Engine.Tests;

public sealed class ReplayTimelineTests
{
    [Theory]
    [InlineData(Battle.Version)]
    [InlineData("0.2.0")]
    public void CanScrubBothDirectionsWithoutChangingArchive(string version)
    {
        var scenario = Example("paths");
        var saved = new Battle(scenario, version).Run();
        var original = Files.Write(saved);
        var timeline = new ReplayTimeline(saved);
        Assert.Equal(0, timeline.Times[0]);
        Assert.Equal(saved.Report.TimeMs, timeline.Times[^1]);
        Assert.True(timeline.Last > 1);
        var battle = new Battle(scenario, version);
        foreach (var (time, i) in timeline.Times.Select((time, i) => (time, i)))
        {
            do { battle.Step(); } while (battle.TimeMs < time);
            Assert.Equal(Files.Write(battle.Inspect()), Files.Write(timeline.Frame(i)));
            Assert.Equal(i, timeline.IndexAt(time));
            if (i > 0) Assert.Equal(i - 1, timeline.IndexAt(time - 1));
        }
        var first = timeline.Frame(0);
        var middle = timeline.Frame(timeline.Last / 2);
        Assert.Equal(Files.Write(first), Files.Write(timeline.Frame(0)));
        Assert.True(first.TimeMs < middle.TimeMs);
        Assert.Equal(Files.Write(saved.Report), Files.Write(timeline.Frame(timeline.Last)));
        Assert.Equal(original, Files.Write(saved));
    }

    [Fact]
    public void StopAndDecisionsOnlyAppearAtFinalMark()
    {
        var scenario = Example("platoons");
        var battle = new Battle(scenario with
        {
            Decisions = [new(scenario.Objectives[0].Id, Outcome.Failure, "Ведущий пересмотрел задачу")]
        });
        battle.Step();
        battle.Step();
        var saved = battle.Stop();
        var timeline = new ReplayTimeline(saved);
        Assert.Equal(10_000, timeline.Times[^1]);
        var first = timeline.Frame(0);
        Assert.Empty(first.Reasons);
        Assert.DoesNotContain(first.Journal, e => e.Event == "decision");
        var last = timeline.Frame(timeline.Last);
        Assert.Contains(EndReason.GameMaster, last.Reasons);
        Assert.Single(last.Journal, e => e.Event == "decision");
        Assert.Null(timeline.Adjacent(timeline.Last, true));
    }

    [Fact]
    public void OneInstantCanIncludeTheEntireBattle()
    {
        var saved = new Battle(Duel()).Stop();
        var timeline = new ReplayTimeline(saved);
        Assert.Single(timeline.Times);
        Assert.Equal(0, timeline.IndexAt(-42));
        Assert.Equal(0, timeline.IndexAt(long.MaxValue));
        Assert.Equal(Files.Write(saved.Report), Files.Write(timeline.Frame(0)));
        Assert.Null(timeline.Adjacent(0, false));
        Assert.Null(timeline.Adjacent(0, true));
    }

    [Fact]
    public void RejectsMismatchedReportAndHonoursCancellation()
    {
        var saved = new Battle(Duel()).Run();
        var timeline = new ReplayTimeline(saved);
        var invalid = saved with { Report = saved.Report with { TimeMs = saved.Report.TimeMs + 1 } };
        Assert.Throws<InvalidDataException>(() => new ReplayTimeline(invalid));
        Assert.Throws<InvalidOperationException>(() => new ReplayTimeline(saved with { EngineVersion = "42" }));
        Assert.Throws<OperationCanceledException>(() => new ReplayTimeline(saved, new(true)));
        Assert.Throws<OperationCanceledException>(() => timeline.Frame(0, new(true)));
        Assert.Throws<ArgumentOutOfRangeException>(() => timeline.Frame(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => timeline.Frame(timeline.Last + 1));
        Assert.Equal(0, timeline.Frame(0).TimeMs);
    }

    [Fact]
    public void SimultaneousEventsShareOneMarkEvenForTenThousandParticipants()
    {
        var saved = new Battle(Example("load-10000")).Run();
        var timeline = new ReplayTimeline(saved);
        int hit = timeline.IndexAt(3000);
        Assert.Equal(3000, timeline.Times[hit]);
        Assert.Equal(hit, timeline.Adjacent(0, true, "attempt"));
        Assert.Null(timeline.Adjacent(hit, false, "attempt"));
        Assert.Null(timeline.Adjacent(0, true, "unknown"));
        Assert.Equal(10_000, timeline.Frame(hit).Journal.Count(e => e.Event == "attempt"));
        Assert.DoesNotContain(timeline.Frame(0).Journal, e => e.Event == "attempt");
        if (timeline.Adjacent(hit, true, "attempt") is int next)
        {
            Assert.True(hit < next);
            Assert.Equal(hit, timeline.Adjacent(next, false, "attempt"));
        }
    }
}
