using MP.Infrastructure;

namespace MP.Engine.Tests;

public sealed class ReplayTests
{
    [Theory]
    [InlineData("platoons")]
    [InlineData("paths")]
    public void ReorderingRowsPausingAndEditingTheTemplateCannotChangeTheCalculation(string name)
    {
        var s = Example(name);
        var before = Simulate(s);
        Array.Reverse(s.Groups);
        Array.Reverse(s.Rules.Models);
        Array.Reverse(s.Orders);
        Array.Reverse(s.Points);
        Array.Reverse(s.Objectives);
        foreach (var group in s.Groups) Array.Reverse(group.Units);
        var battle = new Battle(s);
        Assert.True(battle.Step());
        Assert.True(battle.Step());
        Assert.True(battle.EventCount > 0);
        s.Rules.Models[0] = Foot with { Chance = 0 };
        s.Points[0] = s.Points[0] with { Length = 1 };
        var after = battle.Run();
        Assert.Equal(Files.Write(before), Files.Write(after.Report));
        Assert.False(battle.Step());
        Files.Replay(Files.Read<RunRecord>(Files.Write(after)));
    }

    [Fact]
    public void GameMasterStopIsReproducible()
    {
        var battle = new Battle(Example("platoons"));
        battle.Step();
        battle.Step();
        var run = battle.Stop();
        Assert.Equal(10000, run.Report.TimeMs);
        Assert.Contains(EndReason.GameMaster, run.Report.Reasons);
        Files.Replay(run);
    }

    [Fact]
    public void ReopenArchiveAndReplaceSelectedRunExactlyOnce()
    {
        string path = Path.Combine(Path.GetTempPath(), $"mp-{Guid.NewGuid():N}.db");
        try
        {
            long first, second;
            using (var db = new Archive(path))
            {
                first = db.Save(new Battle(Duel()).Run());
                second = db.Save(new Battle(Duel(limit: 3)).Run());
                Assert.Empty(db.Selected());
                db.Select(first);
            }
            using (var db = new Archive(path))
            {
                Assert.Equal(2, Assert.Single(db.Selected()).Report.Sides.Sum(s => s.Spent));
                db.Select(second);
                db.Select(second);
                Assert.Equal(0, Assert.Single(db.Selected()).Report.Sides.Sum(s => s.Spent));
                Assert.Equal(2, db.List().Count);
                Assert.Equal(second, Assert.Single(db.List(), v => v.Selected).Id);
                Files.Replay(db.Get(first));
                Assert.Throws<ArgumentException>(() => db.Select(123456));
                Assert.Single(db.Selected());
            }
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void TenThousandIndividualParticipantsRemainDistinct()
    {
        var r = Simulate(Example("load-10000"));
        Assert.Equal(10000, r.Units.Select(u => u.Id).Distinct().Count());
        Assert.Equal(10000, r.Sides.Sum(s => s.People));
        Assert.Equal(10000, r.Journal.Count(e => e.Event == "attempt" && e.TimeMs == 3000));
        Assert.Equal(r.Sides.Sum(s => s.Spent), r.Journal.Count(e => e.Event == "attempt"));
        Assert.All(r.Units, u => Assert.Equal(6, u.Ammo + u.Spent));
    }

    [Fact]
    public void HundredSeedsDoNotChangeResourceAccountingOrAllowImpossibleCapture()
    {
        var sample = Example("platoons");
        var variations = new HashSet<int>();
        for (int seed = 0; seed < 100; seed++)
        {
            var run = Simulate(sample with { Seed = seed });
            Assert.Equal(80, run.Units.Length);
            Assert.Equal(74 * 6 + 2 * 4 + 2, run.Units.Sum(u => u.Ammo + u.Spent));
            Assert.Equal(run.Sides.Sum(s => s.Spent), run.Journal.Count(e => e.Event == "attempt"));
            Assert.All(run.Units, u => Assert.True(u.Ammo >= 0));
            variations.Add(run.Sides.Sum(s => s.Spent));
            var isolated = Simulate(Duel(Access.Passage) with { Seed = seed });
            Assert.Equal(Outcome.Failure, isolated.Objectives.Single(x => x.Goal == Goal.Control).Outcome);
            Assert.Equal(Outcome.Success, isolated.Objectives.Single(x => x.Goal == Goal.Hold).Outcome);
        }
        Assert.True(variations.Count > 1);
    }
}
