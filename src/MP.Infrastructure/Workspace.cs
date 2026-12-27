using Microsoft.EntityFrameworkCore;
using MP.Application;
using MP.Domain;
using MP.Engine;

namespace MP.Infrastructure;

public sealed record ChangePreview(string Battle, long? PreviousRunId, int Changed,
    int AmmoDelta, int UnavailableDelta, string[] Conflicts)
{
    public bool CanApply => Conflicts.Length == 0;
}

/// <summary>Проект ведущего. В SQLite отдельно хранятся черновик, выбор варианта
/// для статистики и последовательность подтверждённых переносов в карточки.</summary>
public sealed partial class Workspace
{
    private readonly string root;
    private readonly string database;

    public Workspace(string directory)
    {
        root = Path.GetFullPath(directory);
        Directory.CreateDirectory(root);
        database = Path.Combine(root, "battles.db");
        using var db = OpenArchive();
        db.Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS WorkspaceDocuments (
                Name TEXT NOT NULL PRIMARY KEY, Body TEXT NOT NULL
            )
            """);
    }

    public Archive OpenArchive() => new(database);

    private static T? Read<T>(Archive db, string name) where T : class
    {
        var data = db.Database.SqlQuery<string>(
            $"SELECT Body AS Value FROM WorkspaceDocuments WHERE Name = {name}").SingleOrDefault();
        return data is null ? null : Files.Read<T>(data);
    }

    private static void Save<T>(Archive db, string name, T value) => db.Database.ExecuteSql(
        $"INSERT INTO WorkspaceDocuments (Name, Body) VALUES ({name}, {Files.Write(value)}) ON CONFLICT(Name) DO UPDATE SET Body=excluded.Body");

    public Scenario? Draft
    {
        get
        {
            using var db = OpenArchive();
            return Read<Scenario>(db, "draft");
        }
    }

    // Активный сценарий остаётся под прежним ключом. Другие сценарии читаются
    // по одному, чтобы для вывода списка не загружать все фотографии в память.
    private const string Prefix = "scenario:";
    private static string[] Names(Archive db) => db.Database.SqlQuery<string>(
        $"SELECT Name AS Value FROM WorkspaceDocuments WHERE substr(Name,1,{Prefix.Length}) = {Prefix} ORDER BY Name")
        .ToArray().Select(x => x[Prefix.Length..]).ToArray();

    public string[] OtherScenarios()
    {
        using var db = OpenArchive();
        return Names(db);
    }

    public Scenario ReadScenario(string id)
    {
        using var db = OpenArchive();
        return Read<Scenario>(db, Prefix + id) ?? throw new ArgumentException($"Сценарий «{id}» не найден.");
    }

    public long[] AppliedRuns()
    {
        using var db = OpenArchive();
        return Ledger(db);
    }

    public void SaveDraft(Scenario scenario, bool switchScenario = false)
    {
        using var db = OpenArchive();
        using var tx = db.Database.BeginTransaction();
        string key = Prefix + scenario.Id;
        if (switchScenario)
        {
            var old = Read<Scenario>(db, "draft");
            if (old != null && old.Id != scenario.Id) Save(db, Prefix + old.Id, old);
            db.Database.ExecuteSql($"DELETE FROM WorkspaceDocuments WHERE Name = {key}");
        }
        else if (db.Database.SqlQuery<string>($"SELECT Name AS Value FROM WorkspaceDocuments WHERE Name = {key}").Any())
            throw new ArgumentException("Сценарий с таким названием уже есть в каталоге. Введите другое название.");
        Save(db, "draft", scenario);
        tx.Commit();
    }

    // В ledger ровно один снимок на бой. При замене остаётся тот же порядковый номер.
    // Это позволяет восстановить исходные остатки при замене, включая бойцов,
    // которые участвовали только в одной из версий.
    private static long[] Ledger(Archive db) => Read<long[]>(db, "ledger") ?? [];

    private static IEnumerable<UnitResult> Participants(RunRecord run) =>
        run.Report.Units.Where(u => u.Status != Status.Pending);

    private static Dictionary<string, UnitResult> ResolveCards(IEnumerable<RunRecord> runs)
    {
        var cards = new Dictionary<string, UnitResult>(StringComparer.Ordinal);
        foreach (var run in runs)
            foreach (var u in Participants(run)) cards[u.Id] = u;
        return cards;
    }

    public UnitResult[] Cards()
    {
        using var db = OpenArchive();
        return ResolveCards(Ledger(db).Select(db.Get)).Values.OrderBy(u => u.Id, StringComparer.Ordinal).ToArray();
    }

    public Item[] Trophies()
    {
        using var db = OpenArchive();
        var items = new Dictionary<string, Item>(StringComparer.Ordinal);
        foreach (var run in Ledger(db).Select(db.Get))
            foreach (var item in run.Report.Items ?? [])
                if (item.Trophy) items[item.Id] = item;
        return items.Values.OrderBy(x => x.Id, StringComparer.Ordinal).ToArray();
    }

    // Работоспособность машины также зависит от экипажа. Переносим только
    // фактические поломки, иначе нехватка экипажа превратится в механическую аварию.
    private static PersonalSettings Settings(UnitResult u, bool offline) =>
        new(u.Id, u.Name, u.Ammo, u.Training, u.Officer, u.Equipment, u.Wound, u.Treated,
            u.Machine == Machine.Lost ? Machine.Lost : null, offline, u.Immobilized, u.Broken,
            u.Captor, u.Status == Status.Surrendered);

    /// <summary>Только индивидуальное состояние. Место, задачи, приказы и состав нового боя задаёт ГМ.</summary>
    public Scenario Overlay(Scenario scenario)
    {
        var battle = new Battle(scenario);
        var overrides = (scenario.Overrides ?? []).ToDictionary(x => x.Unit, StringComparer.Ordinal);
        foreach (var u in Cards())
        {
            UnitResult initial;
            try { initial = battle.Participant(u.Id); }
            catch (KeyNotFoundException) { continue; }
            if (initial.Side != u.Side || initial.Model != u.Model || initial.Kind != u.Kind)
                throw new InvalidOperationException($"Номер {u.Id} теперь относится к другой карточке. Измените префикс.");
            var card = Settings(u, overrides.GetValueOrDefault(u.Id)?.Offline ?? false);
            // null наследует комплект вида бойца. Пустая строка сохраняет потерю комплекта.
            if (u.Equipment == null && (initial.Equipment != null || overrides.GetValueOrDefault(u.Id)?.Equipment == ""))
                card = card with { Equipment = "" };
            overrides[u.Id] = card;
        }
        return scenario with { Overrides = overrides.Values.OrderBy(x => x.Unit, StringComparer.Ordinal).ToArray() };
    }

    public ChangePreview Preview(long runId)
    {
        using var db = OpenArchive();
        return Plan(db, runId, Ledger(db));
    }

    public ChangePreview Apply(long runId)
    {
        using var db = OpenArchive();
        using var tx = db.Database.BeginTransaction();
        long[] ids = Ledger(db);
        var preview = Plan(db, runId, ids);
        if (!preview.CanApply) return preview;
        if (preview.PreviousRunId != runId)
        {
            Checkpoint(db);
            if (preview.PreviousRunId is long old) ids[Array.IndexOf(ids, old)] = runId;
            else ids = [.. ids, runId];
            Save(db, "ledger", ids);
        }
        db.SelectInTransaction(runId);
        tx.Commit();
        return preview;
    }

    private static ChangePreview Plan(Archive db, long id, long[] ids)
    {
        var run = db.Get(id);
        var slots = db.List().ToDictionary(x => x.Id);
        int index = Array.FindIndex(ids, x => slots[x].Battle == run.Report.Battle);
        long? previous = index >= 0 ? ids[index] : null;
        if (previous == id) return new(run.Report.Battle, id, 0, 0, 0, []);

        var prior = previous.HasValue ? db.Get(previous.Value) : null;
        var old = prior is null ? new Dictionary<string, UnitResult>() : Participants(prior).ToDictionary(u => u.Id);
        var current = Participants(run).ToDictionary(u => u.Id);
        var all = old.Keys.Union(current.Keys).ToHashSet(StringComparer.Ordinal);
        var conflicts = new List<string>();
        var draft = Read<Scenario>(db, "draft");
        if (draft != null && draft.Id == run.Report.Battle)
        {
            var edits = (draft.Overrides ?? []).ToDictionary(u => u.Unit);
            var original = (run.Scenario.Overrides ?? []).ToDictionary(u => u.Unit);
            foreach (var key in all)
                if (edits.GetValueOrDefault(key) != original.GetValueOrDefault(key))
                    conflicts.Add($"{key} — индивидуальные настройки черновика изменились.");
        }
        if (previous.HasValue)
        {
            foreach (var later in ids.Skip(index + 1).Select(db.Get))
                foreach (var u in Participants(later))
                    if (all.Contains(u.Id)) conflicts.Add($"{u.Id} уже участвовал в следующем бою «{later.Report.Battle}».");
        }

        // Новый прогон должен начинаться с состояния предыдущего подтверждённого боя.
        var before = ResolveCards(ids.Take(previous.HasValue ? index : ids.Length).Select(db.Get));
        if (before.Count > 0)
        {
            var battle = new Battle(run.Scenario);
            var settings = (run.Scenario.Overrides ?? []).ToDictionary(x => x.Unit);
            foreach (var key in current.Keys)
            {
                if (!before.TryGetValue(key, out var saved)) continue;
                var start = battle.Participant(key);
                var input = Settings(start, false) with { Surrendered = settings.GetValueOrDefault(key)?.Surrendered ?? false };
                if (start.Side != saved.Side || start.Model != saved.Model ||
                    input != Settings(saved, false))
                    conflicts.Add($"{key} — исходное состояние отличается от сохранённой карточки.");
            }
        }

        int changed = all.Count(key => old.GetValueOrDefault(key) != current.GetValueOrDefault(key));
        static int Spent(RunRecord? r) => r?.Report.Sides.Sum(s => s.Spent) ?? 0;
        static int Unavailable(RunRecord? r) => r?.Report.Sides.Sum(s => s.Unavailable) ?? 0;
        return new(run.Report.Battle, previous, changed, Spent(run) - Spent(prior),
            Unavailable(run) - Unavailable(prior), [.. conflicts]);
    }
}
