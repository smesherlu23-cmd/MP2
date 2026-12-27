namespace MP.Engine.Tests;

public sealed class LegacyTests
{
    private const string Tree = """
        {
          "id":"a", "name":"Альфа", "state":{"ammo":50},
          "composition":[{"typeId":"foot","current":3,"authorized":5,"recoverable":1}],
          "children":[{"id":"b","name":"Бета","composition":[{"typeId":"old","current":1}],"children":[]}]
        }
        """;

    [Fact]
    public void PreviewDoesNotMutateTheInputAndReportsUnknownTypes()
    {
        var scenario = Duel();
        var before = Files.Write(scenario);
        var preview = Legacy.Preview(scenario, Tree, "L", "a");
        Assert.Equal(before, Files.Write(scenario));
        Assert.Equal("old", Assert.Single(preview.Unknown));
        Assert.Equal(3, preview.Added);
        Assert.Equal(3, preview.Result.Groups.Length);
        Assert.Contains(preview.Warnings, x => x.Contains("вне строя"));
        Assert.Equal(new[]{3,2,2}, preview.Result.Overrides!.Select(x => x.Ammo!.Value));
    }

    [Fact]
    public void CrewsAreCountedOnceAndNestedFormationInheritsAmmo()
    {
        var preview = Legacy.Preview(Duel(), Tree, "L", "a", new() { ["old"] = "car" });
        Assert.Empty(preview.Unknown);
        Assert.Equal(6, preview.Added);
        Assert.Equal("Альфа", preview.Result.Groups[^1].Detachment);
        var battle = new Battle(preview.Result);
        Assert.Equal(2, battle.Participant("MP-b-1-0001").Ammo);
        Assert.Equal(8, battle.Run().Report.Units.Length);
    }

    [Fact]
    public void NoGuessingWhenActualCountIsMissing()
    {
        var data = """{"name":"old","composition":[{"typeId":"foot","authorized":9}]}""";
        Assert.Equal(0, Legacy.Preview(Duel(), data, "L", "a").Added);
        Assert.Throws<InvalidDataException>(() => Legacy.Preview(Duel(), "{}", "L", "a"));
    }
}
