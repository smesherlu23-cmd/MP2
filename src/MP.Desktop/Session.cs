namespace MP.Desktop;

// Модель рабочего места отделяет редактируемый черновик от выбранного архивного результата.
internal sealed class Session
{
    internal Workspace Store { get; }
    internal Scenario Draft { get; private set; }
    internal readonly Dictionary<string, Scenario> Templates = [];
    internal Battle? Active { get; private set; }
    internal RunRecord? Result { get; private set; }
    internal long? RunId { get; private set; }
    internal BattleReport? Last => Active?.Inspect() ?? Result?.Report;
    internal Scenario Source => Result?.Scenario ?? Draft;
    internal string? PauseEvent;

    internal Session(string folder)
    {
        Store = new Workspace(folder);
        var assembly = typeof(Session).Assembly;
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith("examples/", StringComparison.Ordinal)))
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
            var scenario = Files.Read<Scenario>(reader.ReadToEnd());
            Templates.Add(scenario.Id, scenario);
        }
        Draft = Store.Draft ?? Templates["Бой за деревню"];
    }

    internal void Change(Scenario scenario)
    {
        _ = new Battle(scenario);
        Store.SaveDraft(scenario);
        Draft = scenario;
        Active = null;
        Result = null;
        RunId = null;
    }

    internal void Variant(long id)
    {
        using var archive = Store.OpenArchive();
        Result = archive.Get(id);
        RunId = id;
        Active = null;
    }

    internal void Resume(bool step, bool stop, CancellationToken token)
    {
        Active ??= new Battle(Draft);
        Result = null;
        RunId = null;
        if (stop) { Save(Active.Stop()); return; }
        while (!Active.Finished)
        {
            int start = Active.EventCount;
            Active.Step();
            if (Active.Finished) break;
            if (step || token.IsCancellationRequested || PauseEvent != null &&
                (PauseEvent != "control" || Active.TimeMs != 0) &&
                Active.EventsSince(start).Any(e => e.Event == PauseEvent)) return;
        }
        Save(Active.Run());
    }

    internal void ChangeOrders(Scenario scenario)
    {
        if (Active == null) throw new InvalidOperationException("Расчёт уже завершён.");
        var time = Active.TimeMs;
        var updated = new Battle(scenario);
        do { updated.Step(); } while (!updated.Finished && updated.TimeMs < time);
        if (updated.TimeMs != time || !updated.EventsSince(0).SequenceEqual(Active.EventsSince(0)))
            throw new InvalidOperationException("Изменения затрагивают уже прошедшие события. Сохраните отдельный вариант.");
        Store.SaveDraft(scenario);
        Draft = scenario;
        Active = updated;
    }

    internal void Save(RunRecord run)
    {
        using var archive = Store.OpenArchive();
        RunId = archive.Save(run);
        Result = run;
        Active = null;
    }

    internal void Decide(Decision change)
    {
        var old = Result ?? throw new InvalidOperationException("Нужен завершённый расчёт.");
        if (old.EngineVersion != Battle.Version)
            throw new InvalidOperationException("Сначала пересчитайте исходные условия в текущей версии.");
        var changes = (old.Scenario.Decisions ?? []).Where(d => d.Objective != change.Objective).Append(change).ToArray();
        var scenario = old.Scenario with { Decisions = changes };
        var variant = new Battle(scenario);
        if (old.Report.Reasons.Contains(EndReason.GameMaster))
        {
            do { variant.Step(); } while (!variant.Finished && variant.TimeMs < old.Report.TimeMs);
            Save(variant.Stop());
        }
        else Save(variant.Run());
    }
}
