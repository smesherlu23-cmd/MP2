using System.IO.Compression;
using MP.Infrastructure;

namespace MP.Engine.Tests;

public sealed class WorkspaceTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("mp-tests-");

    private static long Record(Workspace workspace, Scenario scenario)
    {
        using var db = workspace.OpenArchive();
        return db.Save(new Battle(scenario).Run());
    }

    [Fact]
    public void CatalogueSwitchesWithoutLosingEditsAndRestoresWithBackup()
    {
        var workspace = new Workspace(root.FullName);
        var first = Duel() with { Id = "Деревня / утро", LimitSeconds = 61 };
        var second = Duel() with { Id = "Новый бой" };
        workspace.SaveDraft(first);
        workspace.SaveDraft(second, switchScenario: true);
        Assert.Equal(first.Id, Assert.Single(workspace.OtherScenarios()));
        Assert.Throws<ArgumentException>(() => workspace.SaveDraft(second with { Id = first.Id }));
        Assert.Equal(second.Id, workspace.Draft!.Id);
        string zip = Path.Combine(root.FullName, "scenarios.zip");
        workspace.Backup(zip);
        workspace.SaveDraft(workspace.ReadScenario(first.Id), switchScenario: true);
        Assert.Equal(61, workspace.Draft!.LimitSeconds);
        Assert.Equal(second.Id, Assert.Single(workspace.OtherScenarios()));
        workspace.SaveDraft(first with { LimitSeconds = 77 });
        workspace.Restore(zip);
        Assert.Equal(second.Id, workspace.Draft!.Id);
        Assert.Equal(61, workspace.ReadScenario(first.Id).LimitSeconds);
    }

    [Fact]
    public void TransferIsIdempotentAndReplacementChangesSpendByDifference()
    {
        var workspace = new Workspace(root.FullName);
        var first = Record(workspace, Duel());
        var second = Record(workspace, Duel(limit: 3));
        Assert.Empty(workspace.Cards());
        Assert.Equal(2, workspace.Preview(first).AmmoDelta);
        Assert.True(workspace.Apply(first).CanApply);
        Assert.Equal(0, workspace.Apply(first).Changed);
        Assert.All(workspace.Cards(), u => Assert.Equal(4, u.Ammo));
        var preview = workspace.Preview(second);
        Assert.Equal(first, preview.PreviousRunId);
        Assert.Equal(-2, preview.AmmoDelta);
        Assert.True(workspace.Apply(second).CanApply);
        var restored = new Workspace(root.FullName);
        Assert.All(restored.Cards(), u => Assert.Equal(5, u.Ammo));
        using var db = restored.OpenArchive();
        Assert.Equal(second, Assert.Single(db.List(), v => v.Selected).Id);
        Assert.Equal(2, db.List().Count);
        Assert.Equal(2, Directory.GetFiles(Path.Combine(root.FullName, "Backups")).Length);
    }

    [Fact]
    public void PostedNextBattlePreventsAnOlderVariantFromReplacingItsInput()
    {
        var workspace = new Workspace(root.FullName);
        var first = Record(workspace, Duel(limit: 3));
        var other = Record(workspace, Duel());
        workspace.Apply(first);
        var next = workspace.Overlay(Duel() with { Id = "next" });
        var nextId = Record(workspace, next);
        Assert.True(workspace.Apply(nextId).CanApply);
        Assert.False(workspace.Preview(other).CanApply);
        Assert.False(workspace.Apply(other).CanApply);
        using var db = workspace.OpenArchive();
        Assert.Equal(2, db.Selected().Count);
        Assert.True(db.List().Single(x => x.Id == first).Selected);
        Assert.True(db.List().Single(x => x.Id == nextId).Selected);
    }

    [Fact]
    public void MissingCrewDoesNotBreakMachineWhenCopied()
    {
        var workspace = new Workspace(root.FullName);
        var s = Duel(Access.Passage);
        s.Groups[0] = s.Groups[0] with { Units = [new("v", "car", 1), new("p","foot",1)] };
        var damaged = s with
        {
            Overrides = [new("v-0001/c1", Wound: Condition.Medium), new("v-0001/c2", Wound: Condition.Medium)]
        };
        workspace.Apply(Record(workspace, damaged));
        var next = workspace.Overlay(s with { Id = "после" });
        var v = Assert.Single(next.Overrides!, x => x.Unit == "v-0001");
        Assert.False(v.Immobilized);
        Assert.False(v.Broken);
        Assert.Null(v.Machine);
        Assert.Equal(Machine.Disabled, Simulate(next).Unit("v-0001").Machine);
        Assert.True(workspace.Apply(Record(workspace, next)).CanApply);
    }

    [Fact]
    public void TrophyRemainsWithPickerAndDoesNotReappearOnPreviousOwner()
    {
        var workspace = new Workspace(root.FullName);
        var s = Duel(Access.Passage, limit: 5);
        s.Rules.Models[0] = Foot with { Equipment = "Комплект" };
        s = s with
        {
            Rules = s.Rules with { Collect = true, ServiceSeconds = 1 },
            Groups = [.. s.Groups, new("wounded", "R", "a", 0, [new("w", "foot", 1)])],
            Overrides = [new("w-0001", Wound: Condition.Medium)]
        };
        workspace.Apply(Record(workspace, s));
        var item = Assert.Single(workspace.Trophies());
        Assert.Equal("l-0001", item.Owner);
        Assert.Equal(5, item.Ammo);
        var updated = workspace.Overlay(s with { Id = "после" });
        Assert.Null(new Battle(updated).Participant("w-0001").Equipment);
    }

    [Fact]
    public void ManualCardEditDoesNotDisappearOnTransfer()
    {
        var workspace = new Workspace(root.FullName);
        var id = Record(workspace, Duel());
        workspace.SaveDraft(Duel() with { Overrides = [new("l-0001", Ammo: 13)] });
        Assert.False(workspace.Apply(id).CanApply);
        Assert.Equal(13, workspace.Draft!.Overrides![0].Ammo);
        Assert.Empty(workspace.Cards());
    }

    [Fact]
    public void ZipRoundTripPreservesRunIdsPicturesAndCurrentSelection()
    {
        var workspace = new Workspace(root.FullName);
        var input = Duel();
        input.Rules.Models[0] = Foot with { Picture = "data:image/png;base64,AA==" };
        workspace.SaveDraft(input);
        var first = Record(workspace, input);
        workspace.Apply(first);
        var path = Path.Combine(root.FullName, "test.zip");
        workspace.Backup(path);
        Assert.Contains("1", workspace.Inspect(path));
        var restored = new Workspace(Path.Combine(root.FullName, "copy"));
        Record(restored, Duel() with { Id = "replace" });
        restored.Restore(path);
        Assert.Equal(Files.Write(input), Files.Write(restored.Draft));
        Assert.Equal(2, restored.Cards().Length);
        using var db = restored.OpenArchive();
        Assert.Equal(first, Assert.Single(db.List()).Id);
        Assert.True(Assert.Single(db.List()).Selected);
        Files.Replay(db.Get(first));
    }

    [Fact]
    public void InvalidZipCannotInjectFilesOrWipeExistingProject()
    {
        var workspace = new Workspace(root.FullName);
        var id = Record(workspace, Duel());
        var path = Path.Combine(root.FullName, "bad.zip");
        workspace.Backup(path);
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Update))
            zip.CreateEntry("../unexpected.txt");
        Assert.Throws<InvalidDataException>(() => workspace.Restore(path));
        using var db = workspace.OpenArchive();
        Assert.Equal(id, Assert.Single(db.List()).Id);
    }

    [Fact]
    public void PartialTransferPreservesManualEditsAndUnselectedCardsAcrossRestore()
    {
        var workspace = new Workspace(root.FullName);
        var first = Record(workspace, Duel(limit: 3));
        var second = Record(workspace, Duel());
        workspace.Apply(first);
        var draft = Duel() with { Overrides = [new("l-0001", Ammo: 13)] };
        workspace.SaveDraft(draft);
        var preview = workspace.Preview(second);
        Assert.Equal("l-0001", Assert.Single(preview.Cards).Unit);
        Assert.Equal(1, workspace.Apply(second, preview, []).Changed);
        Assert.Equal(0, workspace.Apply(second, preview, []).Changed);
        Assert.Equal(2, Directory.GetFiles(Path.Combine(root.FullName, "Backups")).Length);
        string zip = Path.Combine(root.FullName, "partial.zip");
        workspace.Backup(zip);
        var copy = new Workspace(Path.Combine(root.FullName, "copy"));
        copy.Restore(zip);
        Assert.Equal(Files.Write(draft), Files.Write(copy.Draft));
        var cards = copy.Cards();
        Assert.Equal(5, cards.Single(u => u.Id == "l-0001").Ammo);
        Assert.Equal(4, cards.Single(u => u.Id == "r-0001").Ammo);
        Assert.Equal(second, Assert.Single(copy.AppliedRuns()));
        Assert.True(copy.Apply(second).CanApply);
        Assert.Equal(cards, copy.Cards());
    }

    [Fact]
    public void OverrideOneLaterCardWithoutMutatingArchivedRunOrOtherCards()
    {
        var workspace = new Workspace(root.FullName);
        var first = Record(workspace, Duel(limit: 3));
        var second = Record(workspace, Duel());
        workspace.Apply(first);
        var next = workspace.Overlay(Duel(limit: 3) with { Id = "next" });
        var nextId = Record(workspace, next);
        workspace.Apply(nextId);
        using var db = workspace.OpenArchive();
        var later = db.Get(nextId);
        var preview = workspace.Preview(second);
        Assert.Equal(2, preview.Cards.Length);
        Assert.True(workspace.Apply(second, preview, ["l-0001"]).CanApply);
        var cards = workspace.Cards();
        Assert.Equal(4, cards.Single(u => u.Id == "l-0001").Ammo);
        Assert.Equal(5, cards.Single(u => u.Id == "r-0001").Ammo);
        Assert.Equal(Files.Write(later), Files.Write(db.Get(nextId)));
        Files.Replay(db.Get(nextId));
        Assert.Equal([second, nextId], db.List().Where(r => r.Selected).Select(r => r.Id));
        var zip = Path.Combine(root.FullName, "posted.zip");
        workspace.Backup(zip);
        workspace.Restore(zip);
        Assert.Equal(cards, workspace.Cards());
    }

    [Fact]
    public void UnknownDecisionsAndStalePreviewsLeaveProjectUntouched()
    {
        var workspace = new Workspace(root.FullName);
        var id = Record(workspace, Duel());
        workspace.SaveDraft(Duel() with { Overrides = [new("l-0001", Ammo: 13)] });
        var preview = workspace.Preview(id);
        Assert.Throws<InvalidOperationException>(() => workspace.Apply(id, preview, ["r-0001"]));
        workspace.SaveDraft(Duel() with { Overrides = [new("l-0001", Ammo: 14)] });
        Assert.Throws<InvalidOperationException>(() => workspace.Apply(id, preview, ["l-0001"]));
        Assert.Empty(workspace.Cards());
        using var db = workspace.OpenArchive();
        Assert.Empty(db.Selected());
        Assert.False(Directory.Exists(Path.Combine(root.FullName, "Backups")));
        Assert.True(workspace.Apply(id, workspace.Preview(id), []).CanApply);
        Assert.Equal("r-0001", Assert.Single(workspace.Cards()).Id);
        Assert.Equal(14, Assert.Single(workspace.Draft!.Overrides!).Ammo);
    }

    [Fact]
    public void KeepingThePreviousOwnersCardAlsoKeepsTheirTrophyHistory()
    {
        var workspace = new Workspace(root.FullName);
        var s = Duel(Access.Passage, limit: 5);
        s.Rules.Models[0] = Foot with { Equipment = "Комплект" };
        s = s with
        {
            Rules = s.Rules with { Collect = true, ServiceSeconds = 1 },
            Groups = [.. s.Groups, new("wounded", "R", "a", 0, [new("w", "foot", 1)])],
            Overrides = [new("w-0001", Wound: Condition.Medium)]
        };
        var first = Record(workspace, s);
        workspace.SaveDraft(s with { Overrides = [.. s.Overrides!, new("l-0001", Ammo: 13)] });
        Assert.Throws<InvalidOperationException>(() => workspace.Apply(first, workspace.Preview(first), []));
        Assert.Empty(workspace.Cards());
        workspace.SaveDraft(s);
        var second = Record(workspace, s with { Overrides = null, LimitSeconds = 1 });
        workspace.Apply(first);
        var trophy = Assert.Single(workspace.Trophies());
        workspace.SaveDraft(s);
        workspace.Apply(second, workspace.Preview(second), []);
        Assert.Equal(trophy, Assert.Single(workspace.Trophies()));
        Assert.Null(workspace.Cards().Single(u => u.Id == trophy.Origin).Equipment);
        var third = Record(workspace, s with { Overrides = null, LimitSeconds = 1 });
        workspace.Apply(third, workspace.Preview(third), [trophy.Origin]);
        Assert.Empty(workspace.Trophies());
        Assert.Equal("Комплект", workspace.Cards().Single(u => u.Id == trophy.Origin).Equipment);
    }

    [Fact]
    public void ZipRestoresPausedBattleAndRejectsMismatchedPauseBeforeReplacingProject()
    {
        var workspace = new Workspace(root.FullName);
        var scenario = Duel();
        var battle = new Battle(scenario);
        battle.Step();
        workspace.Pause(scenario, battle, "control");
        var path = Path.Combine(root.FullName, "paused.zip");
        workspace.Backup(path);
        var restored = new Workspace(Path.Combine(root.FullName, "copy"));
        Assert.Contains("незавершённый бой", restored.Inspect(path));
        restored.Restore(path);
        var pause = Assert.IsType<PausedBattle>(restored.LastPause());
        Assert.Equal("control", pause.PauseEvent);
        Assert.Equal(Files.Write(battle.Run()), Files.Write(pause.Resume(restored.Draft!).Run()));
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            var manifest = zip.GetEntry("manifest.json")!;
            string json;
            using (var reader = new StreamReader(manifest.Open())) json = reader.ReadToEnd();
            manifest.Delete();
            using var writer = new StreamWriter(zip.CreateEntry("manifest.json").Open());
            writer.Write(json.Replace("\"eventCount\":", "\"eventCount\":999"));
        }
        Assert.Throws<InvalidDataException>(() => restored.Restore(path));
        Assert.Equal(pause, restored.LastPause());
    }

    public void Dispose()
    {
        // These are unique disposable test folders created above.
        if (root.Parent?.FullName != new DirectoryInfo(Path.GetTempPath()).FullName.TrimEnd(Path.DirectorySeparatorChar) ||
            !root.Name.StartsWith("mp-tests-", StringComparison.Ordinal)) return;
        root.Delete(true);
    }
}
