namespace MP.Engine.Tests;

public sealed class RuleComparisonTests
{
    [Fact]
    public void BorrowUsesOnlyGameSettings()
    {
        var scenario = Example("village");
        var current = scenario.Rules;
        var source = Duel().Rules with { Dice = 20, Influence = 80, Weather = -25,
            Radio = Radio.Officers, ReportSeconds = 12, VisibleBonus = 46, Collect = true };
        var before = Files.Write(scenario);
        var next = RuleComparison.Borrow(current, source);
        Assert.Same(current.Models, next.Models);
        Assert.Same(current.Catalogue, next.Catalogue);
        Assert.Same(current.Districts, next.Districts);
        Assert.Same(current.Support, next.Support);
        Assert.Equal(source, RuleComparison.Borrow(source, next));
        Assert.True(new Battle(scenario with { Rules = next }).Step());
        Assert.Equal(before, Files.Write(scenario));
    }

    [Fact]
    public void PreviewShowsTheEngineNumbersForEachFace()
    {
        var rules = Duel().Rules with { Dice = 6, Influence = 10 };
        var result = RuleComparison.Preview(rules, 60, 0);
        Assert.Equal(new decimal[] { 54,57,60,60,63,66 },result.Select(row => row.Probability));
        var adjusted = RuleComparison.Preview(rules,50,-5);
        Assert.Equal(42.75m, adjusted[1].Probability);
        Assert.Equal(45m, adjusted[2].Probability);
        Assert.Equal(45m, adjusted[3].Probability);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(8)]
    [InlineData(10)]
    [InlineData(12)]
    [InlineData(20)]
    public void InfluenceRespectsBothBoundsAndCanBeSwitchedOff(int dice)
    {
        var rules = Duel().Rules with { Dice = dice, Influence = 100 };
        var preview = RuleComparison.Preview(rules, 60, 0);
        Assert.Equal(dice,preview.Length);
        Assert.Equal(0m,preview[0].Probability);
        Assert.Equal(100m,preview[^1].Probability);
        Assert.Equal(60m,preview[dice/2].Probability);
        Assert.All(RuleComparison.Preview(rules with { Influence = 0 },90,25),row=>Assert.Equal(100m,row.Probability));
    }
}
