using Microsoft.EntityFrameworkCore;
using MP.Application;
using MP.Domain;
using MP.Engine;

namespace MP.Infrastructure;

// Храним только вход и позицию на шкале. При восстановлении воспроизводим
// тот же ряд событий до полной обработки нужной отметки, включая нулевую.
public sealed record PausedBattle(string Version, long TimeMs, int EventCount, string? PauseEvent)
{
    public Battle Resume(Scenario draft)
    {
        if (Version != Battle.Version)
            throw new InvalidDataException($"Для продолжения паузы нужна версия {Version}. Черновик сохранён.");
        var battle = new Battle(draft);
        do { battle.Step(); } while (!battle.Finished && battle.TimeMs < TimeMs);
        if (battle.Finished || battle.TimeMs != TimeMs || battle.EventCount != EventCount)
            throw new InvalidDataException("Пауза не совпала с расчётом. Черновик сохранён.");
        return battle;
    }
}

public sealed partial class Workspace
{
    private const string PauseKey = "paused";

    public PausedBattle? LastPause()
    {
        using var db = OpenArchive();
        return Read<PausedBattle>(db, PauseKey);
    }

    public void Pause(Scenario scenario, Battle battle, string? pauseEvent)
    {
        if (battle.Finished) throw new InvalidOperationException("Бой уже завершён.");
        using var db = OpenArchive();
        using var tx = db.Database.BeginTransaction();
        Save(db, "draft", scenario);
        Save(db, PauseKey, new PausedBattle(Battle.Version, battle.TimeMs, battle.EventCount, pauseEvent));
        tx.Commit();
    }

    public void DiscardPause()
    {
        using var db = OpenArchive();
        db.Database.ExecuteSql($"DELETE FROM WorkspaceDocuments WHERE Name = {PauseKey}");
    }

    public long CompleteBattle(RunRecord run)
    {
        using var db = OpenArchive();
        using var tx = db.Database.BeginTransaction();
        long id = db.Save(run);
        db.Database.ExecuteSql($"DELETE FROM WorkspaceDocuments WHERE Name = {PauseKey}");
        tx.Commit();
        return id;
    }
}
