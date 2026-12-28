namespace MP.Engine.Tests;

public sealed class ScenarioLayoutTests
{
    [Fact]
    public void EditedMapSurvivesRoundTripAndRunsWithoutChangingUndoSnapshots()
    {
        var original = Duel(Access.Passage);
        var before = Files.Write(original);
        var added = ScenarioLayout.Add(original, new("c", 30, "роща", 5));
        var firstUndo = Files.Write(added);
        var edited = ScenarioLayout.Edit(added, added.Points[^1] with { Length = 10, SpeedLimit = 1 });
        var extended = ScenarioLayout.Add(edited, new("d", 50, "холм", 3));
        var connected = ScenarioLayout.Connect(extended, new("a", "c", OneWay: true));
        var path = ScenarioLayout.Connect(connected, new("c", "d"));
        var secondUndo = Files.Write(path);
        var placed = ScenarioLayout.Place(path, "left", "a", 94);
        string[] stops = ["c", "d"];
        var routed = ScenarioLayout.Route(placed, "left", stops);
        stops[0] = "b";

        var json = Files.Write(routed);
        var loaded = Files.Read<Scenario>(json);
        Assert.Equal(json, Files.Write(loaded));
        var report = Simulate(loaded);
        Assert.Equal(new Position("d", 0), report.Unit("l-0001").Position);
        Assert.Equal(16, report.Unit("l-0001").Distance);
        // 6 м со скоростью 2 м/с и 10 м с ограничением 1 м/с.
        Assert.Contains(report.Journal, e => e.Event == "cross" && e.TimeMs == 13_000);
        Assert.Equal(before, Files.Write(original));
        Assert.Equal(firstUndo, Files.Write(added));
        Assert.Equal(secondUndo, Files.Write(path));
        Assert.Equal(2, placed.Orders.Length);
    }

    [Fact]
    public void OneWayEdgesCanBePairedAndDisconnectedIndependently()
    {
        var empty = Duel() with { Links = [] };
        var forward = new Link("a", "b", OneWay: true);
        var backward = new Link("b", "a", Access.Observe, OneWay: true);
        var one = ScenarioLayout.Connect(empty, forward);
        Assert.True(ScenarioLayout.Connected(one, "a", "b"));
        Assert.False(ScenarioLayout.Connected(one, "b", "a"));
        Assert.Throws<ArgumentException>(() => ScenarioLayout.Connect(one, forward));
        Assert.Throws<ArgumentException>(() => ScenarioLayout.Connect(one, new("b", "a")));
        Assert.Throws<ArgumentException>(() => ScenarioLayout.Route(one, "right", ["a"]));
        Assert.Throws<ArgumentException>(() => ScenarioLayout.Route(one, "left", ["b", "a"]));

        var both = ScenarioLayout.Connect(one, backward);
        _ = new Battle(both);
        var remaining = ScenarioLayout.Disconnect(both, forward);
        Assert.Equal(backward, Assert.Single(remaining.Links));
        Assert.Equal(2, both.Links.Length);
        Assert.Throws<ArgumentException>(() => ScenarioLayout.Disconnect(remaining, forward));
    }

    [Fact]
    public void AsymmetricTwoWayEdgeReservesBothDirectionsAndAllowsReturn()
    {
        var s = Duel() with { Links = [] };
        var edge = new Link("a", "b", Access.Observe, Reverse: Access.Passage);
        var linked = ScenarioLayout.Connect(s, edge);
        Assert.True(ScenarioLayout.Connected(linked, "a", "b"));
        Assert.True(ScenarioLayout.Connected(linked, "b", "a"));
        Assert.Throws<ArgumentException>(() => ScenarioLayout.Connect(linked, new("b", "a", OneWay: true)));
        var routed = ScenarioLayout.Route(linked, "right", ["a"]);
        Assert.Equal(Access.Passage, Assert.Single(routed.Links).Reverse);
        Assert.True(new Battle(routed).Step());
        Assert.Empty(ScenarioLayout.Disconnect(linked, edge).Links);
    }

    [Fact]
    public void RouteReplacesOnlyTheStartingOrderForTheChosenGroup()
    {
        var s = Duel(Access.Passage);
        var draft = s with
        {
            Orders = [.. s.Orders, new("left", Mission.Reserve), new("l-0001", Mission.Hold),
                new("left", Mission.Hold, AtSeconds: 10), new("right", Mission.Hold)]
        };
        var next = ScenarioLayout.Route(draft, "left", ["b"]);
        Assert.Equal(draft.Orders.Length, next.Orders.Length);
        Assert.Equal(Mission.Reserve, draft.Orders[2].Mission);
        Assert.Equal(Mission.Move, next.Orders[2].Mission);
        Assert.Equal("b", Assert.Single(next.Orders[2].Route!));
        Assert.Equal(draft.Orders.Where((_, i) => i != 2), next.Orders.Where((_, i) => i != 2));
        Assert.Equal(0, Simulate(next).Unit("l-0001").Distance);
    }

    [Fact]
    public void PointEditsAndPositionsRespectBounds()
    {
        var s = Duel();
        var p = s.Points[0];
        Assert.Same(s, ScenarioLayout.Edit(s, p));
        Assert.Same(s, ScenarioLayout.Place(s, "left", "a", 0));
        Assert.Throws<ArgumentException>(() => ScenarioLayout.Add(s, p));
        Assert.Throws<ArgumentException>(() => ScenarioLayout.Add(s, p with { Id = " " }));
        Assert.Throws<ArgumentException>(() => ScenarioLayout.Edit(s, p with { Visibility = -101 }));
        Assert.Throws<ArgumentException>(() => ScenarioLayout.Edit(s, p with { VisibleLimit = 0 }));
        Assert.Throws<ArgumentException>(() => ScenarioLayout.Edit(s, p with { SpeedLimit = 0 }));
        Assert.Throws<ArgumentException>(() => ScenarioLayout.Place(s, "left", "a", -1));
        Assert.Throws<ArgumentException>(() => ScenarioLayout.Place(s, "left", "a", 101));
        var placed = ScenarioLayout.Place(s, "right", "a", 100);
        Assert.Equal(s.Groups[1] with { Point = "a", Meter = 100 }, placed.Groups[1]);
        Assert.Throws<ArgumentException>(() => ScenarioLayout.Edit(placed, p with { Length = 99 }));
        var supplied = s with { Depots = [new("supply", "L", "a", 90, "basic", 1)] };
        Assert.Throws<ArgumentException>(() => ScenarioLayout.Edit(supplied, p with { Length = 89 }));
    }

    [Fact]
    public void RemovingPointRequiresAllReferencesToBeCleared()
    {
        var original = Duel();
        var free = ScenarioLayout.Add(original, new("c", 50, "park", 5));
        Scenario[] referenced =
        [
            ScenarioLayout.Connect(free, new("a", "c")),
            ScenarioLayout.Connect(free, new("c", "b")),
            ScenarioLayout.Place(free, "left", "c", 0),
            free with { Orders = [new("L", Mission.Move, ["c"])] },
            free with { Orders = [new("L", Mission.Hold, Fallback: ["c"])] },
            free with { Objectives = [new("take", "L", Goal.Control, ["c"])] },
            free with { Depots = [new("store", "L", "c", 0, "basic", 5)] },
            free with { Barrages = [new("series", "L", "c", "profile", 1)] },
            free with { Flights = [new("flight", "L", "c", 0, "plane", "crew")] }
        ];
        foreach (var draft in referenced)
            Assert.Throws<ArgumentException>(() => ScenarioLayout.Remove(draft, "c"));
        Assert.Equal(Files.Write(original), Files.Write(ScenarioLayout.Remove(free, "c")));
        Assert.Equal(3, free.Points.Length);
    }

    [Fact]
    public void SavingDetectsDelayedInvalidRoutesWithoutWritingAResult()
    {
        var s = Duel(Access.Passage);
        var delayed = s with { Orders = [..s.Orders, new("left",Mission.Move,["b"],AtSeconds:1)] };
        ScenarioLayout.Validate(delayed);
        var missing = ScenarioLayout.Disconnect(delayed,delayed.Links[0]);
        Assert.True(new Battle(missing).Step());
        Assert.Contains("нет перехода", Assert.Throws<ArgumentException>(()=>ScenarioLayout.Validate(missing)).Message);
        Assert.Throws<OperationCanceledException>(()=>ScenarioLayout.Validate(delayed,new CancellationToken(true)));
    }

    [Fact]
    public void InvalidSelectionsNeverCreateDanglingLinksOrOrders()
    {
        var s = Duel();
        Assert.Throws<ArgumentException>(() => ScenarioLayout.Connect(s, new("a", "a")));
        Assert.Throws<ArgumentException>(() => ScenarioLayout.Connect(s, new("a", "unknown")));
        Assert.Throws<ArgumentException>(() => ScenarioLayout.Route(s, "left", []));
        Assert.Throws<ArgumentException>(() => ScenarioLayout.Route(s, "left", ["unknown"]));
        Assert.Throws<ArgumentException>(() => ScenarioLayout.Route(s, "missing", ["b"]));
        Assert.Throws<ArgumentException>(() => ScenarioLayout.Place(s, "missing", "a", 0));
        Assert.Throws<ArgumentException>(() => ScenarioLayout.Remove(s, "unknown"));
    }
}
