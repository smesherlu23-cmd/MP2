namespace MP.Engine.Tests;

public sealed class MovementTests
{
    [Theory]
    [InlineData(100, "Лес", 200, false)]
    [InlineData(249, "Лес", 498, false)]
    [InlineData(250, "Окраина", 0, true)]
    public void PlatoonMovesTogetherExceptForPersonalOrder(int limit, string point, int meter, bool crossed)
    {
        var report = Simulate(Example("platoons") with { LimitSeconds = limit });
        Assert.Equal(limit * 1000, report.TimeMs);
        Assert.Equal(80, report.Units.Length);
        Assert.Equal(78, report.Sides.Sum(s => s.People));
        Assert.Equal(2, report.Sides.Sum(s => s.Vehicles));
        Assert.All(report.Units.Where(u => u.Side == "Юг" && u.Id != "F2-0001"), u =>
        {
            Assert.Equal(new Position(point, meter), u.Position);
            Assert.Equal(limit * 2, u.Distance);
        });
        Assert.Equal(0, report.Unit("F2-0001").Distance);
        Assert.Equal(crossed, report.Journal.Any(e => e.Event == "cross"));
        Assert.Equal(Outcome.Failure, report.Objectives.Single(x => x.Goal == Goal.Control).Outcome);
    }

    [Fact]
    public void BothDirectionsUseSameAxisAndNoExtraTransitionTime()
    {
        var s = Duel(Access.Passage, 15);
        s.Groups[1] = s.Groups[1] with { Meter = 10 };
        s.Orders[0] = new("L", Mission.Move, Meter: 90);
        s.Orders[1] = new("R", Mission.Move, ["a"], Meter: 10);
        var r = Simulate(s);
        Assert.Equal(new Position("a", 30), r.Unit("l-0001").Position);
        Assert.Equal(new Position("a", 80), r.Unit("r-0001").Position);
        Assert.Equal(30, r.Unit("r-0001").Distance);
        Assert.Contains(r.Journal, e => e.Event == "cross" && e.TimeMs == 5000);
    }

    [Fact]
    public void SplitAndRejoinKeepsIdentityCrewAndActualState()
    {
        var s = Duel(Access.Passage, 12);
        s.Groups[0] = s.Groups[0] with { Units = [new("v", "car", 2)] };
        s = s with
        {
            Groups = [.. s.Groups, new("extra", "L", "a", 0, [])],
            Orders = [.. s.Orders, new("extra", Mission.Move, Meter: 90)],
            Transfers = [new(2, ["v-0002"], "extra"), new(8, ["v-0002"], "left")],
            Overrides = [new("v-0002", Ammo: 2, Equipment: "custom"), new("v-0002/c1", "Иван")]
        };
        var r = Simulate(s);
        var vehicle = r.Unit("v-0002");
        Assert.Equal("left", vehicle.Group);
        Assert.Equal(24, vehicle.Distance);
        Assert.Equal(0, r.Unit("v-0001").Distance);
        Assert.Equal("custom", vehicle.Equipment);
        Assert.Equal(2, vehicle.Ammo);
        Assert.Equal("Иван", r.Unit("v-0002/c1").Name);
        var crew = r.Units.Where(u => u.Vehicle == vehicle.Id).ToArray();
        Assert.Equal(2, crew.Length);
        Assert.All(crew, c =>
        {
            Assert.Equal(vehicle.Position, c.Position);
            Assert.Equal(vehicle.Group, c.Group);
            Assert.Equal(2, r.Journal.Count(e => e.Event == "transfer" && e.Subject == c.Id));
        });
        Assert.Equal(4, r.Sides.Single(x => x.Side == "L").People);
    }

    [Fact]
    public void OrdersHaveThreePrioritiesAndFailedDeliveryKeepsLastOrder()
    {
        var s = Duel(Access.Passage, 8);
        s.Groups[0] = s.Groups[0] with { Units = [new("l", "foot", 2)] };
        var r = Simulate(s with
        {
            Groups = [.. s.Groups, new("other", "L", "a", 0, [new("x", "foot", 1)])],
            Orders = [.. s.Orders, new("left", Mission.Move, Meter: 40), new("l-0001", Mission.Reserve),
                new("left", Mission.Hold, AtSeconds: 3, Delivered: false)]
        });
        Assert.Equal("l-0001", r.Unit("l-0001").OrderTarget);
        Assert.Equal(0, r.Unit("l-0001").Distance);
        Assert.Equal("left", r.Unit("l-0002").OrderTarget);
        Assert.Equal(16, r.Unit("l-0002").Distance);
        Assert.Equal("L", r.Unit("x-0001").OrderTarget);
    }

    [Fact]
    public void PassingDoesNotCaptureAndIntermediatePointStillCostsTime()
    {
        var s = Duel(Access.Passage, 75);
        s.Orders[0] = new("L", Mission.Move, ["b"], 100);
        s.Orders[1] = new("R", Mission.Reserve);
        var report = Simulate(s);
        Assert.Equal(150, report.Unit("l-0001").Distance);
        Assert.Equal(new Position("b", 50), report.Unit("l-0001").Position);
        Assert.Equal(Control.Free, report.Points.Single(p => p.Point == "b").Control);
    }

    [Fact]
    public void InvalidRouteDuplicateIdOrCrewOnlyTransferRejected()
    {
        var s = Duel();
        s.Orders[0] = new("L", Mission.Move, ["a"]);
        Assert.Throws<ArgumentException>(() => Simulate(s));
        var d = Duel();
        d.Groups[1] = d.Groups[1] with { Units = [new("l", "foot", 1)] };
        Assert.Throws<ArgumentException>(() => new Battle(d));
        var v = Example("platoons") with { Transfers = [new(3, ["V2-0001/c1"], "Второй")] };
        Assert.Throws<ArgumentException>(() => new Battle(v));
    }
}
