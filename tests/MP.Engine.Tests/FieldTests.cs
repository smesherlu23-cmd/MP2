namespace MP.Engine.Tests;

public sealed class FieldTests
{
    [Fact]
    public void EmptyRearRequiresAProtectedRouteAndDoesNotTransferToOtherSide()
    {
        var s = Duel(Access.Passage);
        var rear = s with
        {
            Points = [.. s.Points, new("rear", 80, "test", 4, RearOf: "R")],
            Links = [.. s.Links, new("b", "rear")]
        };
        var first = Simulate(rear);
        Assert.Equal(new PointResult("rear", Control.Protected, "R"), first.Points.Single(p => p.Point == "rear"));
        var second = Simulate(rear with { Links = [.. rear.Links, new("a", "rear")] });
        Assert.Equal(new PointResult("rear", Control.Free, null), second.Points.Single(p => p.Point == "rear"));
    }

    [Fact]
    public void UnobservedPointIsNotVisibleEvenIfGroupIsLarge()
    {
        var s = Duel(Access.Passage, 2);
        s.Groups[1] = s.Groups[1] with { Units = [new("moving", "foot", 37)] };
        s.Points[1] = s.Points[1] with { Open = true };
        s.Orders[1] = new("R", Mission.Move, Meter: 20);
        s = s with { Rules = s.Rules with { Observation = 0, MovingBonus = 0 } };
        Assert.DoesNotContain(Simulate(s).Journal, e => e.Event == "observation");
        s.Links[0] = new("a", "b", Access.Observe, Access.Passage);
        var r = Simulate(s);
        Assert.Equal("obvious", Assert.Single(r.Journal, e => e.Event == "observation").Detail);
        Assert.DoesNotContain(r.Journal, e => e.Event == "attempt");
    }

    [Fact]
    public void OffSiteEncounterDoesNotStopIndependentGroupOrRerollOtherStage()
    {
        var s = Duel(limit: 26);
        s.Rules.Models[0] = Foot with { Protection = 30 };
        var r = Simulate(s with
        {
            Points = [.. s.Points, new("x", 50, "test", 2), new("y", 50, "test", 2),
                new("z", 200, "test", 2)],
            Links = [.. s.Links, new("x", "y", Access.Direct)],
            Groups = [.. s.Groups, new("otherL", "L", "x", 0, [new("p", "foot", 1)]),
                new("otherR", "R", "y", 0, [new("q", "foot", 1)]),
                new("march", "L", "z", 0, [new("m", "foot", 1)])],
            Orders = [.. s.Orders, new("otherL", Mission.Move, Meter: 30, AtSeconds: 6),
                new("march", Mission.Move, Meter: 100, OnContact: Contact.Stop)]
        });
        Assert.Equal(52, r.Unit("m-0001").Distance);
        Assert.Single(r.Journal, e => e.Event == "stage-start" && e.Subject == "a");
        Assert.Contains(r.Journal, e => e.Event == "stage-start" && e.Subject == "x" && e.Value == 2);
    }

    [Fact]
    public void ContactReportCanStopAGroupMemberWhoCannotPerformADirectAction()
    {
        var s = Duel(Access.Direct, 3);
        s.Groups[0] = s.Groups[0] with { Units = [new("l", "foot", 2)] };
        s.Orders[0] = new("L", Mission.Move, Meter: 50, OnContact: Contact.Stop);
        var connected = Simulate(s);
        Assert.Equal(0, connected.Unit("l-0002").Distance);
        Assert.Contains(connected.Journal, e => e.Subject == "l-0002" && e.Event == "stopped" && e.Detail == "report");
        Assert.DoesNotContain(connected.Journal, e => e.Subject == "l-0002" && e.Event == "start");
        var disconnected = s with { Rules = s.Rules with { Radio = Radio.Officers } };
        Assert.Equal(6, Simulate(disconnected).Unit("l-0002").Distance);
        var relay = disconnected with { Overrides = [new("l-0001", Officer: true)] };
        Assert.Equal(0, Simulate(relay).Unit("l-0002").Distance);
    }

    [Fact]
    public void FinalHoldEndsAtItsOwnDeadline()
    {
        var r = Simulate(Duel(Access.Passage, 60) with
        {
            Objectives = [new("hold", "R", Goal.Hold, ["b"], UntilSeconds: 13)]
        });
        Assert.Equal(13000, r.TimeMs);
        Assert.Equal(EndReason.ObjectivesFinal, Assert.Single(r.Reasons));
        Assert.Equal(Outcome.Success, Assert.Single(r.Objectives).Outcome);
    }
}
