namespace MP.Engine.Tests;

public sealed class OperationsTests
{
    private static Scenario Series(int limit, int power = 0)
    {
        var s = Duel(Access.Passage, limit);
        return s with
        {
            Rules = s.Rules with { Support = [new("profile", 3, 100, power)] },
            Barrages = [new("series", "L", "a", "profile", 3, 2)],
            Orders = [new("L", Mission.Move, Meter: 90, After: "series"), new("R", Mission.Reserve)],
            Objectives = []
        };
    }

    [Theory]
    [InlineData(7, 2, 0)]
    [InlineData(8, 3, 0)]
    [InlineData(10, 3, 4)]
    public void StartsOnLastVolleyAndPreservesRemainder(int limit, int count, int distance)
    {
        var r = Simulate(Series(limit));
        Assert.Equal(count, r.Support![0].Completed);
        Assert.Equal(3 - count, r.Support[0].Remaining);
        Assert.Equal(distance, r.Unit("l-0001").Distance);
    }

    [Fact]
    public void CancelledSeriesDoesNotReleaseOrder()
    {
        var s = Series(30);
        s.Barrages![0] = s.Barrages[0] with { Cancelled = true };
        var r = Simulate(s);
        Assert.Equal(0, r.Unit("l-0001").Distance);
        Assert.Contains(r.Journal, e => e.Event == "cancelled");
    }

    [Fact]
    public void SameEventAffectsBothSidesOnlyOnceEach()
    {
        var s = Series(2, 2);
        s.Groups[1] = s.Groups[1] with { Point = "a" };
        var r = Simulate(s);
        Assert.All(r.Units, u => Assert.Equal(Condition.Medium, u.Wound));
        Assert.Equal(2, r.Journal.Count(e => e.Event == "impact"));
        Assert.Single(r.Journal, e => e.Event == "volley");
    }

    [Fact]
    public void AircraftAndGroundUnitsNeverDuplicate()
    {
        var s = Duel(Access.Passage, 2);
        s = s with
        {
            Groups = [.. s.Groups, new("pass", "R", "b", 0, [new("pass", "foot", 3)]),
                new("air", "R", "b", 0, [new("c", "crew", 2)])],
            Flights = [new("flight","R","a",1,"транспорт","air","pass")]
        };
        var r = Simulate(s);
        Assert.Equal(7, r.Units.Length);
        Assert.Equal(2, r.Support![0].OnBoard!.Length);
        Assert.Equal("a", r.Unit("pass-0001").Position!.Point);
        s.Rules.Models[0] = Foot with { AirDefense = 100 };
        var runs = Enumerable.Range(0, 100).Select(seed => Simulate(s with { Seed = seed })).ToArray();
        var loss = runs.First(x => x.Support![0].Aircraft == Machine.Lost);
        Assert.All(loss.Units.Where(u => u.Group is "pass" or "air"), u => Assert.NotEqual(Condition.Fit, u.Wound));
        Assert.Contains(runs, x => x.Support![0].State == "delayed");
        Assert.Contains(runs, x => x.Support![0].State == "aborted" && x.Support[0].OnBoard!.Length == 5);
    }

    [Fact]
    public void BuildingsSeparateInteriorsFromVehiclesAndCollapseAtTheDeadline()
    {
        var s = Series(2);
        s.Points[0] = s.Points[0] with { District = "row" };
        s.Groups[0] = s.Groups[0] with { Meter = 50, Units = [new("p","foot",1), new("v","car",1)] };
        s.Rules.Support![0] = s.Rules.Support[0] with { BuildingDamage = 1 };
        var r = Simulate(s with
        {
            Rules = s.Rules with { Districts = [new("row",1,1,1)] },
            Orders = [new("L",Mission.Hold)]
        });
        Assert.Equal(Condition.Heavy, r.Unit("p-0001").Wound);
        Assert.Equal(Machine.Intact, r.Unit("v-0001").Machine);
        Assert.Null(r.Unit("v-0001").Position!.House);
        Assert.Equal(0, Assert.Single(r.Houses!).Durability);
        Assert.Equal(0, r.Unit("p-0001").Distance);
    }

    [Fact]
    public void SupplySharesTheAvailableAmountOnlyAtActualPosition()
    {
        var s = Duel(Access.Passage);
        s.Groups[0] = s.Groups[0] with { Units = [new("x","foot",2)] };
        s.Rules.Models[0] = Foot with { Ammo = 10 };
        var r = Simulate(s with
        {
            Depots = [new("store","L","a",0,"standard",12,5),new("far","L","a",50,"standard",20)],
            Overrides = [new("x-0001",Ammo:0),new("x-0002",Ammo:0)]
        });
        Assert.Equal(6, r.Unit("x-0001").Ammo);
        Assert.Equal(6, r.Unit("x-0002").Ammo);
        Assert.Equal(20, r.Stores!.Sum(x => x.Remaining));
    }

    [Fact]
    public void MedicRestoresLightWoundWithoutRemovingIt()
    {
        var s = Duel(Access.Passage);
        s.Rules.Models[1] = Foot with { Id = "med", Service = Service.Medic };
        s.Groups[0] = s.Groups[0] with { Units = [new("m","med",1),new("l","foot",1)] };
        var r = Simulate(s with { Overrides = [new("l-0001", Wound:Condition.Light)] });
        Assert.True(r.Unit("l-0001").Treated);
        Assert.True(r.Unit("l-0001").CanMove);
        Assert.Equal(Condition.Light, r.Unit("l-0001").Wound);
    }

    [Fact]
    public void EngineerUnlocksZeroDistanceTransitionAtExactTime()
    {
        var s = Duel(Access.Passage,8);
        s.Rules.Models[1] = Foot with { Id = "eng", Service = Service.Engineer };
        s.Links[0] = s.Links[0] with { Requires = "job" };
        s.Groups[0] = s.Groups[0] with { Meter = 100, Units = [new("e","eng",1),new("l","foot",1)] };
        s.Orders[0] = new("l-0001", Mission.Move, ["b"], 50);
        var r = Simulate(s with { Works = [new("job","e-0001",0,6)] });
        Assert.Equal(new Position("b",4), r.Unit("l-0001").Position);
    }

    [Fact]
    public void VillageRoundTripAccountsForEveryone()
    {
        var run = new Battle(Example("village")).Run();
        Assert.Equal(782, run.Report.Units.Length);
        Assert.Equal(18, run.Report.Units.Count(u => u.Kind == Kind.Vehicle));
        Assert.Equal(9, run.Report.Houses!.Length);
        Assert.Contains(run.Report.Journal, e => e.Event == "enter");
        Assert.Contains(run.Report.Journal, e => e.Event == "flight");
        Assert.Equal(3, run.Report.Journal.Count(e => e.Event == "volley"));
        Assert.Equal(3600000, run.Report.TimeMs);
        Files.Replay(Files.Read<RunRecord>(Files.Write(run)));
    }
}
