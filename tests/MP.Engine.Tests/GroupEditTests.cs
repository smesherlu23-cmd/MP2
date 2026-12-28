namespace MP.Engine.Tests;

public sealed class GroupEditTests
{
    [Fact]
    public void OnePreviewEditsOnlyPickedGroupsAndPreservesCurrentDraft()
    {
        var scenario = Duel(Access.Passage);
        scenario = scenario with
        {
            LimitSeconds = 83,
            Groups = [.. scenario.Groups,
                new("one", "L", "a", 0, [new("first", "foot", 3)]),
                new("two", "L", "a", 5, [new("second", "foot", 1)])]
        };
        var before = Files.Write(scenario);
        var edit = new GroupEdit("b", 20, 45, " Нина ", "Отряд 2");
        var preview = edit.Preview(scenario, ["two", "one"]);
        Assert.Equal(before, Files.Write(scenario));
        Assert.Equal(83, preview.LimitSeconds);
        Assert.Same(scenario.Orders, preview.Orders);
        Assert.Same(scenario.Groups[0], preview.Groups[0]);
        Assert.Same(scenario.Groups[1], preview.Groups[1]);
        for (int i = 2; i < preview.Groups.Length; i++)
            Assert.Equal(scenario.Groups[i] with { Point = "b", Meter = 20, ArrivalSeconds = 45,
                Player = "Нина", Detachment = "Отряд 2" }, preview.Groups[i]);
    }

    [Fact]
    public void ClearedAssignmentsDifferFromUntouchedFields()
    {
        var scenario = Duel();
        var original = scenario.Groups[0] with { Player = "X", Detachment = "Y", Meter = 35 };
        scenario = scenario with { Groups = [original, scenario.Groups[1]] };
        var edit = new GroupEdit(Player: "   ");
        Assert.Equal(original with { Player = null }, edit.Preview(scenario, ["left"]).Groups[0]);
        var reset = new GroupEdit(Meter: 0, Detachment: "");
        Assert.Equal(original with { Meter = 0, Detachment = null }, reset.Preview(scenario, ["left"]).Groups[0]);
    }

    [Fact]
    public void AnyInvalidRowOrEmptyEditRejectsTheEntireBatch()
    {
        var scenario = Duel();
        var before = Files.Write(scenario);
        string[] both = ["left", "right"];
        Assert.Throws<ArgumentException>(() => new GroupEdit(Meter: 150).Preview(scenario, both));
        Assert.Throws<ArgumentException>(() => new GroupEdit(ArrivalSeconds: 1).Preview(scenario, both));
        Assert.Throws<ArgumentException>(() => new GroupEdit(Point: "missing").Preview(scenario, both));
        Assert.Throws<ArgumentException>(() => new GroupEdit(Meter: 1).Preview(scenario, []));
        Assert.Throws<ArgumentException>(() => new GroupEdit(Meter: 1).Preview(scenario, ["left", "missing"]));
        Assert.Throws<ArgumentException>(() => new GroupEdit(Meter: 0).Preview(scenario, both));
        Assert.Equal(before, Files.Write(scenario));
    }
}
