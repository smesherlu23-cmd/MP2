using Microsoft.EntityFrameworkCore;
using MP.Application;
using MP.Domain;
using MP.Engine;

namespace MP.Infrastructure;

public sealed record CardConflict(string Unit, string Reason, UnitResult? Existing, UnitResult? Incoming,
    PersonalSettings? Draft);

public sealed record ChangePreview(string Battle, long? PreviousRunId, int Changed,
    int AmmoDelta, int UnavailableDelta, string[] Conflicts)
{
    public long RunId { get; init; }
    public CardConflict[] Cards { get; init; } = [];
    public bool CanApply => Conflicts.Length == 0;

    internal bool Matches(ChangePreview other) =>
        (this with { Cards = other.Cards, Conflicts = other.Conflicts }) == other && Cards.SequenceEqual(other.Cards);

    public int ChangedAfter(IReadOnlySet<string> replace) =>
        Changed - Cards.Count(c => !replace.Contains(c.Unit) && c.Existing != c.Incoming);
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

    // У каждого переноса есть основной вариант и, только при ручном выборе,
    // исключения по личным номерам. Отчёты и их журнал всегда остаются исходными.
    private sealed record CardChoice(long Run, string Unit, long? Source);
    private sealed record Card(long Source, UnitResult Unit, Item? Trophy);
    private static CardChoice[] Choices(Archive db) => Read<CardChoice[]>(db, "cardChoices") ?? [];

    private static Dictionary<string, Card> CardsOf(long id, RunRecord run)
    {
        var trophies = (run.Report.Items ?? []).Where(i => i.Trophy).ToDictionary(i => i.Origin);
        return Participants(run).ToDictionary(u => u.Id, u => new Card(id, u, trophies.GetValueOrDefault(u.Id)));
    }

    private static Dictionary<string, Card> Posted(Archive db, long id, CardChoice[] choices)
    {
        var cards = CardsOf(id, db.Get(id));
        foreach (var group in choices.Where(c => c.Run == id).GroupBy(c => c.Source))
        {
            var preserved = group.Key is long source ? CardsOf(source, db.Get(source)) : null;
            foreach (var choice in group)
                if (preserved == null) cards.Remove(choice.Unit);
                else cards[choice.Unit] = preserved[choice.Unit];
        }
        return cards;
    }

    private static Dictionary<string, UnitResult> ResolveCards(Archive db, IEnumerable<long> ids, CardChoice[] choices)
    {
        var cards = new Dictionary<string, UnitResult>(StringComparer.Ordinal);
        foreach (var id in ids)
            foreach (var (key, card) in Posted(db, id, choices)) cards[key] = card.Unit;
        return cards;
    }

    public UnitResult[] Cards()
    {
        using var db = OpenArchive();
        return ResolveCards(db, Ledger(db), Choices(db)).Values.OrderBy(u => u.Id, StringComparer.Ordinal).ToArray();
    }

    public Item[] Trophies()
    {
        using var db = OpenArchive();
        return ProjectItems(db, Ledger(db), Choices(db));
    }

    private static Item[] ProjectItems(Archive db, long[] ids, CardChoice[] choices)
    {
        var items = new Dictionary<string, Item>(StringComparer.Ordinal);
        var owners = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in ids)
            foreach (var card in Posted(db, id, choices).Values)
            {
                owners.Add(card.Unit.Id);
                if (card.Trophy is {} item) items[item.Origin] = item;
                else if (card.Unit.Equipment != null && items.GetValueOrDefault(card.Unit.Id)?.Equipment == card.Unit.Equipment)
                    items.Remove(card.Unit.Id);
            }
        foreach (var item in items.Values)
            if (item.Owner == null || !owners.Contains(item.Owner))
                throw new InvalidOperationException($"Для трофея {item.Id} нужен владелец {item.Owner}. " +
                    $"Перенесите карточки {item.Origin} и {item.Owner} вместе.");
        return items.Values.OrderBy(x => x.Id, StringComparer.Ordinal).ToArray();
    }

    // Работоспособность машины также зависит от экипажа. Переносим только
    // фактические поломки, иначе нехватка экипажа превратится в механическую аварию.
    private static PersonalSettings Settings(UnitResult u, bool offline) =>
        new(u.Id, u.Name, u.Ammo, u.Training, u.Officer, u.Equipment, u.Wound, u.Treated,
            u.Machine == Machine.Lost ? Machine.Lost : null, offline, u.Immobilized, u.Broken,
            u.Captor, u.Status == Status.Surrendered);

    /// <summary>Только индивидуальное состояние. Место, задачи, приказы и состав нового боя задаёт ГМ.</summary>
    public Scenario Overlay(Scenario scenario) => PreviewCards(scenario).Updated;

    public ChangePreview Preview(long runId)
    {
        using var db = OpenArchive();
        return Plan(db, runId, Ledger(db), Choices(db), out _);
    }

    public ChangePreview Apply(long runId) => Transfer(runId, null, []);

    // Без явного решения по конфликтам действует прежняя блокировка. Выбор
    // относится только к просмотренному состоянию, повторно проверяем его под транзакцией.
    public ChangePreview Apply(long runId, ChangePreview confirmed, IReadOnlyCollection<string> replace) =>
        Transfer(runId, confirmed, replace.ToHashSet(StringComparer.Ordinal));

    private ChangePreview Transfer(long runId, ChangePreview? confirmed, HashSet<string> replace)
    {
        using var db = OpenArchive();
        using var tx = db.Database.BeginTransaction();
        long[] ids = Ledger(db);
        var choices = Choices(db);
        var preview = Plan(db, runId, ids, choices, out var changes);
        if (confirmed == null && !preview.CanApply) return preview;
        if (confirmed?.RunId == runId && confirmed.PreviousRunId != runId && preview.PreviousRunId == runId)
            return preview;
        if (confirmed != null && (!preview.Matches(confirmed) ||
            !replace.IsSubsetOf(preview.Cards.Select(c => c.Unit))))
            throw new InvalidOperationException("Данные изменились. Проверьте конфликты ещё раз.");
        if (preview.PreviousRunId != runId)
        {
            int index = preview.PreviousRunId is long old ? Array.IndexOf(ids, old) : ids.Length;
            var revised = choices.Where(c => c.Run != preview.PreviousRunId)
                .ToDictionary(c => (c.Run, c.Unit));
            foreach (var card in preview.Cards)
            {
                var change = changes[card.Unit];
                if (!replace.Contains(card.Unit))
                {
                    if (change.Source != null || change.Present)
                        revised[(runId, card.Unit)] = new(runId, card.Unit, change.Source);
                    continue;
                }
                // Учтённый позже бой остаётся в архиве и статистике. Только явно
                // выбранные карточки перестают получать состояние из этого боя.
                foreach (long later in change.Later)
                    revised[(later, card.Unit)] = new(later, card.Unit, null);
            }
            if (index < ids.Length) ids[index] = runId;
            else ids = [.. ids, runId];
            preview = preview with { Changed = preview.ChangedAfter(replace) };
            var updated = revised.Values.ToArray();
            if (updated.Length != 0) ProjectItems(db, ids, updated);
            Checkpoint(db);
            Save(db, "ledger", ids);
            Save(db, "cardChoices", updated);
        }
        db.SelectInTransaction(runId);
        tx.Commit();
        return preview with { Cards = [], Conflicts = [] };
    }

    private sealed record Change(long? Source, bool Present, List<long> Later);

    private static ChangePreview Plan(Archive db, long id, long[] ids, CardChoice[] choices,
        out Dictionary<string, Change> changes)
    {
        changes = [];
        var run = db.Get(id);
        var slots = db.List().ToDictionary(x => x.Id);
        int index = Array.FindIndex(ids, x => slots[x].Battle == run.Report.Battle);
        long? previous = index >= 0 ? ids[index] : null;
        if (previous == id) return new(run.Report.Battle, id, 0, 0, 0, []) { RunId = id };

        var prior = previous.HasValue ? db.Get(previous.Value) : null;
        var old = previous.HasValue ? Posted(db, previous.Value, choices) : [];
        var current = Participants(run).ToDictionary(u => u.Id);
        var all = old.Keys.Union(current.Keys).ToHashSet(StringComparer.Ordinal);
        var draft = Read<Scenario>(db, "draft");
        if (draft?.Id != run.Report.Battle) draft = Read<Scenario>(db, Prefix + run.Report.Battle);
        var edits = (draft?.Overrides ?? []).ToDictionary(u => u.Unit);
        var original = (run.Scenario.Overrides ?? []).ToDictionary(u => u.Unit);
        var before = ResolveCards(db, ids.Take(previous.HasValue ? index : ids.Length), choices);
        var battle = before.Count > 0 ? new Battle(run.Scenario, run.EngineVersion) : null;
        var laterCards = new Dictionary<string, UnitResult>();
        var laterRuns = new Dictionary<string, List<long>>();
        if (previous.HasValue)
            foreach (long later in ids.Skip(index + 1))
                foreach (var (key, card) in Posted(db, later, choices))
                {
                    if (!all.Contains(key)) continue;
                    laterCards[key] = card.Unit;
                    if (!laterRuns.TryGetValue(key, out var list)) laterRuns[key] = list = [];
                    list.Add(later);
                }

        var decisions = choices.Where(c => c.Run == previous).Select(c => c.Unit).ToHashSet();
        var conflicts = new List<CardConflict>();
        int changed = 0;
        foreach (string key in all.Order(StringComparer.Ordinal))
        {
            var reasons = new List<string>();
            var priorCard = old.GetValueOrDefault(key);
            var saved = before.GetValueOrDefault(key);
            var candidate = current.GetValueOrDefault(key);
            var existing = laterCards.GetValueOrDefault(key) ?? priorCard?.Unit ?? saved;
            var incoming = candidate ?? saved;
            var edited = edits.GetValueOrDefault(key);
            if (draft != null && edited != original.GetValueOrDefault(key))
                reasons.Add("Изменены личные настройки черновика.");
            if (decisions.Contains(key)) reasons.Add("Ранее применялся ручной выбор.");
            var later = laterRuns.GetValueOrDefault(key) ?? [];
            foreach (var next in later)
                reasons.Add($"Уже участвовал в следующем бою «{slots[next].Battle}».");
            if (candidate != null && saved != null)
            {
                var start = battle!.Participant(key);
                var input = Settings(start, false) with { Surrendered = original.GetValueOrDefault(key)?.Surrendered ?? false };
                if (start.Side != saved.Side || start.Model != saved.Model || input != Settings(saved, false))
                    reasons.Add("Начальное состояние отличается от сохранённой карточки.");
            }
            if (existing != incoming) changed++;
            if (reasons.Count == 0) continue;
            conflicts.Add(new(key, string.Join(" ", reasons), existing, incoming, edited));
            changes[key] = new(priorCard?.Source, candidate != null, later);
        }

        static int Spent(RunRecord? r) => r?.Report.Sides.Sum(s => s.Spent) ?? 0;
        static int Unavailable(RunRecord? r) => r?.Report.Sides.Sum(s => s.Unavailable) ?? 0;
        return new(run.Report.Battle, previous, changed, Spent(run) - Spent(prior),
            Unavailable(run) - Unavailable(prior), conflicts.Select(c => $"{c.Unit} — {c.Reason}").ToArray())
            { RunId = id, Cards = [.. conflicts] };
    }
}
