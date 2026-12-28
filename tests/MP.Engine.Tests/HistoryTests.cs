using MP.Infrastructure;

namespace MP.Engine.Tests;

public sealed class HistoryTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("mp-history-");

    private static long Record(Workspace workspace, Scenario scenario)
    {
        using var db = workspace.OpenArchive();
        return db.Save(new Battle(scenario).Run());
    }

    [Fact]
    public void ComparesThreeVariantsByIdentityWithoutChangingSelection()
    {
        var workspace = new Workspace(root.FullName);
        var original = Duel();
        var altered = Duel(limit:3);
        altered = altered with { Seed = 245, Rules = altered.Rules with { Weather = -15 } };
        var baseline = Record(workspace,original);
        var other = Record(workspace,altered);
        var reordered = Record(workspace,original with { Groups = [..original.Groups.Reverse()] });
        using var archive = workspace.OpenArchive();
        archive.Select(reordered);
        var result = VariantComparison.Load(archive,[baseline,other,reordered]);
        Assert.Equal([baseline,other,reordered],result.Runs.Select(r=>r.Id));
        var spent=Assert.Single(result.Rows,r=>r.Title=="L · Расход");
        Assert.Equal(-1,spent.Delta(1));
        Assert.Equal(0,spent.Delta(2));
        Assert.True(spent.Changed);
        Assert.True(Assert.Single(result.Rows,r=>r.Title=="Погода").Changed);
        Assert.False(Assert.Single(result.Rows,r=>r.Title=="Группа · left").Changed);
        Assert.Contains(result.Rows,r=>r.Area==ComparisonArea.Objectives && r.Changed);
        Assert.Contains(result.Rows,r=>r.Area==ComparisonArea.Control);
        Assert.Equal(2,result.Rows.Count(r=>r.Area==ComparisonArea.Units && r.Changed));
        Assert.Equal(reordered,Assert.Single(archive.List(),r=>r.Selected).Id);
        Assert.Throws<ArgumentException>(()=>VariantComparison.Load(archive,[baseline,baseline]));
        Assert.Throws<ArgumentException>(()=>VariantComparison.Load(archive,[baseline]));
        Assert.Throws<ArgumentException>(()=>VariantComparison.Load(archive,[baseline,100]));
    }

    [Fact]
    public void ChangedRulingWithSameExplanationIsAChangedCondition()
    {
        var workspace = new Workspace(root.FullName);
        var reason = "Решение ведущего";
        long Trial(Outcome outcome) => Record(workspace,Duel() with { Decisions=[new("take",outcome,reason)] });
        var ids = new[] { Trial(Outcome.Partial), Trial(Outcome.Success), Trial(Outcome.Partial) };
        using var archive = workspace.OpenArchive();
        var result = VariantComparison.Load(archive,ids);
        var row = Assert.Single(result.Rows,r=>r.Area==ComparisonArea.Conditions && r.Title=="Решение · take");
        Assert.True(row.Changed);
        Assert.Equal(row.Values[0],row.Values[2]);
        Assert.NotEqual(row.Values[0],row.Values[1]);
    }

    [Fact]
    public void MissingParticipantAndMissingObjectiveAreNotZero()
    {
        var workspace = new Workspace(root.FullName);
        var original = Duel();
        var altered = Duel();
        altered.Groups[0] = altered.Groups[0] with { Units = [new("extra","foot",1)] };
        altered = altered with { Objectives = [altered.Objectives[1]] };
        var first = Record(workspace,original);
        var other = Record(workspace,altered);
        using var archive = workspace.OpenArchive();
        var result = VariantComparison.Load(archive,[first,other]);
        Assert.Null(Assert.Single(result.Rows,r=>r.Title=="extra-0001").Values[0]);
        Assert.Null(Assert.Single(result.Rows,r=>r.Title=="L · take").Values[1]);
    }

    [Fact]
    public void HistoryDistinguishesTheSourceOfACardFromSelectionAndTrials()
    {
        var workspace = new Workspace(root.FullName);
        var first = Record(workspace,Duel(limit:3));
        var replacement = Record(workspace,Duel());
        workspace.Apply(first);
        var second = Record(workspace, workspace.Overlay(Duel() with { Id = "next" }));
        workspace.Apply(second);
        var preview = workspace.Preview(replacement);
        workspace.Apply(replacement,preview,["r-0001"]);
        var left = workspace.History("l-0001");
        Assert.Equal(3,left.Length);
        Assert.Equal(second,Assert.Single(left,v=>v.Latest).Run.Id);
        Assert.True(Assert.Single(left,v=>v.Run.Id==first).Applied);
        Assert.False(Assert.Single(left,v=>v.Run.Id==replacement).Applied);
        var right = workspace.History("r-0001");
        Assert.Equal(replacement,Assert.Single(right,v=>v.Latest).Run.Id);
        Assert.False(Assert.Single(right,v=>v.Run.Id==second).Applied);
        Assert.True(Assert.Single(right,v=>v.Run.Id==second).Run.Selected);
        Assert.Contains(right,v=>v.Events>0);
        Assert.Empty(workspace.History("unknown"));
    }

    [Fact]
    public void PreviewTouchesOnlyChosenUnitsAndDoesNotSave()
    {
        var workspace = new Workspace(root.FullName);
        var draft = Duel() with { Id="next", Overrides=[new("l-0001",Offline:true),new("r-0001",Ammo:12)] };
        workspace.Apply(Record(workspace,Duel()));
        workspace.SaveDraft(draft);
        var saved=Files.Write(draft);
        var result=workspace.PreviewCards(draft,["l-0001"]);
        Assert.Equal(1,result.Changed);
        Assert.Equal(1,result.Matched);
        Assert.True(result.Updated.Overrides!.Single(s=>s.Unit=="l-0001").Offline);
        Assert.Equal(12,result.Updated.Overrides!.Single(s=>s.Unit=="r-0001").Ammo);
        Assert.Equal(0,workspace.PreviewCards(result.Updated,["l-0001"]).Changed);
        Assert.Throws<InvalidOperationException>(()=>workspace.PreviewCards(draft,["unknown"]));
        Assert.Equal(saved,Files.Write(workspace.Draft));
        var missing = Duel();
        missing.Groups[0]=missing.Groups[0] with { Units=[new("new","foot",1)] };
        Assert.Equal(1,workspace.PreviewCards(missing,["l-0001"]).Missing);
    }

    public void Dispose() => root.Delete(true);
}
