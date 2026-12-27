namespace MP.Engine.Tests;

public sealed class ServiceTests
{
    private static Scenario Setup(Service type, int limit = 20)
    {
        var s = Duel(Access.Passage, limit);
        s.Groups[0] = s.Groups[0] with { Units = [new("l", "foot", 1), new("svc", "service", 1)] };
        return s with
        {
            Rules = s.Rules with
            {
                Models = [.. s.Rules.Models, new("service", Kind.Person, 2, Ammo: 7, Service:type)],
                ServiceSeconds = 5
            },
            Objectives = []
        };
    }

    [Fact]
    public void WorkerDistributesFiniteSupplyAcrossRequestsUsingStableRemainder()
    {
        var s = Setup(Service.Supply);
        s.Groups[0] = s.Groups[0] with { Units = [new("svc","service",1), new("l","foot",2)] };
        var r = Simulate(s with { Overrides = [new("l-0001",Ammo:0), new("l-0002",Ammo:0)] });
        Assert.Equal(4, r.Unit("l-0001").Received);
        Assert.Equal(3, r.Unit("l-0002").Received);
        Assert.Equal(0, r.Unit("svc-0001").Ammo);
        Assert.Equal(0, r.Unit("svc-0001").Spent);
        Assert.Equal(7, r.Units.Where(u => u.Side == "L").Sum(u => u.Ammo));
        Assert.All(r.Journal.Where(e => e.Event == "supply"), e => Assert.Equal(5000, e.TimeMs));
    }

    [Fact]
    public void LaterArrivalCannotUseTheWaitingTimeOfTheFirstRecipient()
    {
        var s = Duel(Access.Passage, 16);
        var r = Simulate(s with
        {
            Groups = [.. s.Groups, new("reinforcement", "L","a",0,[new("x","foot",1)],14)],
            Overrides = [new("l-0001",Ammo:0), new("x-0001",Ammo:0)],
            Depots = [new("inventory","L","a",0,"standard",10)]
        });
        Assert.Equal(5, r.Unit("l-0001").Received);
        Assert.Equal(0, r.Unit("x-0001").Received);
        Assert.Equal(5, Assert.Single(r.Stores!).Remaining);
    }

    [Fact]
    public void InterruptedSupplyPreservesSourceAndRecipient()
    {
        var s = Duel(Access.Passage, 16);
        var r = Simulate(s with
        {
            Orders = [.. s.Orders, new("left",Mission.Move,Meter:80,AtSeconds:8)],
            Overrides = [new("l-0001",Ammo:0)],
            Depots = [new("inventory","L","a",0,"standard",10)]
        });
        Assert.Equal(0, r.Unit("l-0001").Received);
        Assert.Equal(10, Assert.Single(r.Stores!).Remaining);
        Assert.Contains(r.Journal, e => e.Event == "supply-cancel" && e.TimeMs == 8000);
    }

    [Theory]
    [InlineData(14, false)]
    [InlineData(15, true)]
    public void EvacuationIncludesTheReturnTrip(int seconds, bool arrived)
    {
        var s = Setup(Service.Evacuation, seconds);
        var r = Simulate(s with
        {
            Groups = [.. s.Groups,new("team","L","a",10,[new("w","foot",1)])],
            Overrides = [new("w-0001",Wound:Condition.Medium)]
        });
        var wounded = r.Unit("w-0001");
        Assert.Equal(arrived, wounded.Status == Status.Evacuated);
        Assert.Equal(arrived ? 0 : 10, wounded.Position!.Meter);
        Assert.Equal(Condition.Medium, wounded.Wound);
    }

    [Fact]
    public void RepairsAreNotPerformedAcrossAnUnsafeRoute()
    {
        var s = Setup(Service.Repair);
        var r = Simulate(s with
        {
            Groups = [.. s.Groups, new("car","L","b",0,[new("v","car",1)])],
            Overrides = [new("v-0001",Machine:Machine.Disabled)]
        });
        Assert.Equal(Machine.Disabled, r.Unit("v-0001").Machine);
        Assert.DoesNotContain(r.Journal, e => e.Event == "service-start");
    }

    [Fact]
    public void VehicleRecoveryKeepsCrewAndDamage()
    {
        var s = Setup(Service.Recovery);
        var r = Simulate(s with
        {
            Groups = [.. s.Groups,new("car","L","a",10,[new("v","car",1)])],
            Overrides = [new("v-0001",Machine:Machine.Disabled)]
        });
        var vehicle = r.Unit("v-0001");
        Assert.Equal(Machine.Disabled, vehicle.Machine);
        Assert.Equal(Status.Evacuated, vehicle.Status);
        Assert.Equal(0, vehicle.Position!.Meter);
        Assert.All(r.Units.Where(u => u.Vehicle == vehicle.Id), c =>
        {
            Assert.Equal(vehicle.Position, c.Position);
            Assert.Equal(Status.Evacuated, c.Status);
        });
    }

    private static Scenario ContactScenario(int limit)
    {
        var s = Duel(Access.Passage,limit);
        s.Groups[1] = s.Groups[1] with { Point = "a" };
        s.Orders[1] = new("R",Mission.Reserve);
        return s with
        {
            Groups = [.. s.Groups,new("elsewhere","L","b",0,[new("x","foot",1)])],
            Rules = s.Rules with { Collect = true, ServiceSeconds = 5 },
            Objectives = []
        };
    }

    [Theory]
    [InlineData(4, false)]
    [InlineData(5, true)]
    public void TrophyHasOneLocationAndOneAmmoBalanceAfterPickup(int limit, bool completed)
    {
        var s = ContactScenario(limit);
        var r = Simulate(s with { Overrides = [new("l-0001",Ammo:3,Equipment:"набор",Wound:Condition.Medium)] });
        var item = Assert.Single(r.Items!);
        Assert.Equal(completed, item.Trophy);
        Assert.Equal(completed, item.Location == null);
        Assert.Equal(completed ? "r-0001" : null, item.Owner);
        Assert.Equal(3, item.Ammo);
        Assert.Equal(0, r.Unit("l-0001").Ammo);
        Assert.Null(r.Unit("l-0001").Equipment);
    }

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(100, 1, false)]
    [InlineData(100, 0, true)]
    public void CaptureRequiresDiscoveryAccessAndNoResistance(int observation, int offset, bool captured)
    {
        var s = ContactScenario(5);
        s.Groups[1] = s.Groups[1] with { Meter = offset };
        var r = Simulate(s with
        {
            Rules = s.Rules with { Observation = observation },
            Overrides = [new("l-0001",Wound:Condition.Medium)]
        });
        Assert.Equal(captured, r.Unit("l-0001").Status == Status.Captured);
        Assert.Equal(1, r.Sides.Single(x => x.Side == "L").Unavailable);
        Assert.Equal(Condition.Medium, r.Unit("l-0001").Wound);
    }

    [Theory]
    [InlineData(0, Contact.Continue, false)]
    [InlineData(2, Contact.Withdraw, false)]
    [InlineData(0, Contact.Withdraw, true)]
    public void SurrenderRequiresBothBlockedRetreatAndNoResistance(int ammo, Contact contact, bool surrendered)
    {
        var s = ContactScenario(2);
        s.Orders[0] = new("left",Mission.Hold,OnContact:contact);
        var r = Simulate(s with { Overrides = [new("l-0001", Ammo:ammo)] });
        Assert.Equal(surrendered, r.Unit("l-0001").Status == Status.Surrendered);
        Assert.Equal(surrendered ? 1 : 0, r.Journal.Count(e => e.Event == "surrender"));
    }

    [Fact]
    public void BlockedRetreatRetriesOnceAfterOpening()
    {
        var s = ContactScenario(7);
        s.Rules.Models[0] = Foot with { Protection = 3 };
        s.Groups[0] = s.Groups[0] with { Meter = 100 };
        s.Links[0] = s.Links[0] with { Requires = "bridge" };
        s.Orders[0] = new("left", Mission.Hold, OnContact: Contact.Withdraw, Fallback:["b"]);
        var r = Simulate(s with
        {
            Rules = s.Rules with { Models = [.. s.Rules.Models,new("engineer",Kind.Person,2,Service:Service.Engineer)] },
            Groups = [.. s.Groups,new("repair","L","b",0,[new("e","engineer",1)])],
            Works = [new("bridge","e-0001",0,6)]
        });
        Assert.Equal(Status.Withdrawn, r.Unit("l-0001").Status);
        Assert.Single(r.Journal, e => e.Event == "withdraw-blocked");
        Assert.Single(r.Journal, e => e.Event == "retreat" && e.TimeMs == 6000);
    }

    [Fact]
    public void PressureExpiresAndDoesNotTriggerImmediateSurrender()
    {
        var s = ContactScenario(16);
        s.Rules.Models[0] = Foot with { Protection = 3 };
        s.Groups[0] = s.Groups[0] with { Meter = 100 };
        s.Groups[1] = s.Groups[1] with { Units = [new("r","foot",2)] };
        s.Links[0] = s.Links[0] with { Requires = "bridge" };
        var r = Simulate(s with
        {
            Rules = s.Rules with { Models = [.. s.Rules.Models,new("engineer",Kind.Person,2,Service:Service.Engineer)] },
            Groups = [.. s.Groups,new("repair","L","b",0,[new("e","engineer",1)])],
            Orders = [new("left",Mission.Hold,OnContact:Contact.Withdraw,Fallback:["b"]), new("R",Mission.Hold),
                new("R",Mission.Reserve, AtSeconds:6)],
            Works = [new("bridge","e-0001",0,6)]
        });
        Assert.Equal(Status.Withdrawn, r.Unit("l-0001").Status);
        Assert.Single(r.Journal, e => e.Event == "pressure" && e.TimeMs == 5000);
        Assert.Single(r.Journal, e => e.Event == "retreat" && e.TimeMs == 15000);
        Assert.DoesNotContain(r.Journal, e => e.Event == "surrender");
    }

    [Fact]
    public void ArrivalUsesTransferredMembershipAndPreserveCreditsAnOrderedWithdrawal()
    {
        var s = Duel(Access.Passage, 2);
        s.Groups[0] = s.Groups[0] with { Meter = 100, Units = [new("l","foot",2)] };
        var r = Simulate(s with
        {
            Groups = [..s.Groups, new("separated", "L","a",0,[])],
            Transfers = [new(0,["l-0001"],"separated")],
            Orders = [new("separated", Mission.Withdraw, ["b"]),new("left",Mission.Reserve),new("R",Mission.Reserve)],
            Objectives = [new("arrive","L",Goal.Arrive,["b"],"separated",Strict:true),
                new("keep","L",Goal.Preserve)]
        });
        Assert.Equal(Status.Withdrawn, r.Unit("l-0001").Status);
        Assert.Equal(1, r.Objectives.Single(x => x.Goal == Goal.Arrive).Required);
        Assert.All(r.Objectives, o => Assert.Equal(Outcome.Success, o.Outcome));
    }

    [Fact]
    public void IncompatibleAmmoAndUnreachableWorkersLeaveTheRequestOutstanding()
    {
        var s = Setup(Service.Supply);
        s.Rules.Models[0] = Foot with { Equipment = "gear" };
        var r = Simulate(s with
        {
            Rules = s.Rules with { Catalogue = [new("gear", "special", 50,1)] },
            Overrides = [new("l-0001", Ammo:0)],
            Depots = [new("dep","L","a",1,"special",10)]
        });
        Assert.Equal(0, r.Unit("l-0001").Ammo);
        Assert.Equal(7, r.Unit("svc-0001").Ammo);
        Assert.Equal(10, Assert.Single(r.Stores!).Remaining);
    }
}
