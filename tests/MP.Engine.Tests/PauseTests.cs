using MP.Infrastructure;

namespace MP.Engine.Tests;

public sealed class PauseTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("mp-pause-");

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void ReopenAndContinueExactlyOnce(int steps)
    {
        var scenario = Example("platoons");
        var battle = new Battle(scenario);
        for (int i = 0; i < steps; i++) battle.Step();
        var store = new Workspace(root.FullName);
        store.Pause(scenario, battle, "control");
        var reopened = new Workspace(root.FullName);
        var saved = reopened.LastPause()!;
        Assert.Equal("control", saved.PauseEvent);
        var restored = saved.Resume(reopened.Draft!);
        Assert.Equal(Files.Write(battle.Inspect()), Files.Write(restored.Inspect()));
        var id = reopened.CompleteBattle(restored.Run());
        Assert.Null(store.LastPause());
        using var archive = store.OpenArchive();
        Assert.Equal(id, Assert.Single(archive.List()).Id);
        Assert.Equal(Files.Write(battle.Run()), Files.Write(archive.Get(id)));
    }

    [Fact]
    public void DiscardKeepsDraftAndDoesNotPostAnOutcome()
    {
        var scenario = Duel();
        var battle = new Battle(scenario);
        battle.Step();
        var store = new Workspace(root.FullName);
        store.Pause(scenario, battle, null);
        var saved = store.LastPause()!;
        Assert.Throws<InvalidDataException>(() => (saved with { EventCount = -1 }).Resume(scenario));
        Assert.Throws<InvalidDataException>(() => (saved with { Version = "unknown" }).Resume(scenario));
        store.DiscardPause();
        Assert.Null(store.LastPause());
        Assert.Equal(Files.Write(scenario), Files.Write(store.Draft));
        using var archive = store.OpenArchive();
        Assert.Empty(archive.List());
    }

    public void Dispose() => root.Delete(true);
}
