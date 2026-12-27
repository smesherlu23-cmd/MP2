namespace MP.Engine.Tests;

public sealed class ControlTests
{
    [Fact]
    public void RestrictedViewDoesNotRevealTheWholeGroup()
    {
        var s = Duel(Access.Direct, 5);
        s.Points[1] = s.Points[1] with { VisibleLimit = 2 };
        s.Groups[1] = s.Groups[1] with { Units = [new("r","foot",37)] };
        var result = Simulate(s);
        var sight = Assert.Single(result.Observations!, x => x.Side == "L" && x.Point == "b");
        Assert.Equal(2, sight.Identified.Length);
        var action = Assert.Single(result.Journal,x=>x.Subject=="l-0001" && x.Event=="attempt");
        Assert.Contains(action.Target!,sight.Identified);
    }

    [Fact]
    public void UnseenInteriorDoesNotPreventControlOutside()
    {
        var s = Duel(Access.Passage, 10);
        s.Points[0] = s.Points[0] with { District = "homes" };
        s.Groups[0] = s.Groups[0] with { Meter = 50 };
        s.Groups[1] = s.Groups[1] with { Point = "a", Units = [new("v", "car", 1)], ArrivalSeconds = 4 };
        var r = Simulate(s with
        {
            Groups = [..s.Groups, new("reserve","R","b",0,[new("x","foot",1)])],
            Objectives = [],
            Rules = s.Rules with { Observation = 0, Districts = [new("homes",1,1,1)] }
        });
        Assert.Equal("R", r.Points.Single(p=>p.Point=="a").Owner);
        Assert.Equal("a/1", r.Unit("l-0001").Position!.House);
        Assert.Equal("L", Assert.Single(r.Houses!).Owner);
    }

    [Fact]
    public void DisabledVehicleCannotHoldByItself()
    {
        var scenario = Duel(Access.Passage);
        scenario.Groups[0] = scenario.Groups[0] with { Units = [new("v", "car", 1)] };
        var report = Simulate(scenario with { Overrides = [new("v-0001", Machine: Machine.Disabled)] });
        Assert.Equal(Control.Free, report.Points.Single(p => p.Point == "a").Control);
        Assert.Equal(Status.Incapacitated, report.Unit("v-0001").Status);
        Assert.Contains(EndReason.SideOut, report.Reasons);
    }

    [Fact]
    public void WatchersRotateWithoutAddingSecondCheckInOneInterval()
    {
        var s = Duel(Access.Direct, 15);
        s.Rules.Models[0] = Foot with { Chance = 0 };
        s.Groups[0] = s.Groups[0] with { Units = [new("l", "foot", 2)] };
        var result = Simulate(s);
        Assert.Equal(1, result.Unit("l-0001").Spent);
        Assert.Equal(1, result.Unit("l-0002").Spent);
        Assert.Equal(2, result.Journal.Count(e => e.Event == "observation" && e.Subject == "L"));
    }

    [Fact]
    public void DisconnectedGroupKeepsItsLastOrderUntilOfficerArrives()
    {
        var s = Duel(Access.Passage, 9);
        var report = Simulate(s with
        {
            Rules = s.Rules with { Radio = Radio.Officers },
            Groups = [..s.Groups, new("HQ","L","a",0,[new("chief","foot",1)],6)],
            Overrides = [new("chief-0001", Officer:true)],
            Transfers = [new(6,["chief-0001"], "left")],
            Orders = [..s.Orders, new("left", Mission.Move, Meter: 90, AtSeconds: 2)]
        });
        Assert.Contains(report.Journal,e=>e.Event=="no-radio" && e.TimeMs==2000);
        Assert.Equal(6,report.Unit("l-0001").Distance);
    }
}
