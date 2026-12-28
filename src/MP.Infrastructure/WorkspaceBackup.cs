using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using MP.Application;
using MP.Domain;
using MP.Engine;

namespace MP.Infrastructure;

public sealed partial class Workspace
{
    private sealed record Manifest(int Format, bool Draft, RunInfo[] Runs, long[] Ledger,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string[]? Scenarios = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        CardChoice[]? CardChoices = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        PausedBattle? Pause = null);

    private static int Format(int scenarios, int choices, PausedBattle? pause) =>
        choices != 0 || pause != null ? 3 : scenarios == 0 ? 1 : 2;

    private void Checkpoint(Archive db)
    {
        string path = Directory.CreateDirectory(Path.Combine(root, "Backups")).FullName;
        WriteBackup(db, Path.Combine(path, $"MP-{DateTime.UtcNow:yyyyMMdd-HHmmssfff}-{Guid.NewGuid():N}.zip"));
    }

    public void Backup(string zipPath)
    {
        using var db = OpenArchive();
        using var tx = db.Database.BeginTransaction();
        WriteBackup(db, Path.GetFullPath(zipPath));
        tx.Commit();
    }

    private static void WriteBackup(Archive db, string path)
    {
        if (!string.Equals(Path.GetExtension(path), ".zip", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Для архива проекта укажите файл ZIP.");
        string staging = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var zip = ZipFile.Open(staging, ZipArchiveMode.Create))
            {
                static void Add(ZipArchive zip, string name, string json)
                {
                    using var writer = new StreamWriter(zip.CreateEntry(name, CompressionLevel.Fastest).Open(), new UTF8Encoding(false));
                    writer.Write(json);
                }
                var draft = Read<Scenario>(db, "draft");
                var names = Names(db);
                var choices = Choices(db);
                var pause = Read<PausedBattle>(db, PauseKey);
                int format = Format(names.Length, choices.Length, pause);
                var manifest = new Manifest(format, draft != null, [.. db.List()], Ledger(db),
                    names.Length == 0 ? null : names, choices.Length == 0 ? null : choices, pause);
                Add(zip, "manifest.json", Files.Write(manifest));
                if (draft != null) Add(zip, "draft.json", Files.Write(draft));
                for (int i = 0; i < names.Length; i++)
                    Add(zip, $"scenarios/{i}.json", Files.Write(Read<Scenario>(db, Prefix + names[i])!));
                foreach (var run in manifest.Runs)
                    Add(zip, $"runs/{run.Id}.json", Files.Write(db.Get(run.Id)));
            }
            File.Move(staging, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(staging)) File.Delete(staging);
        }
    }

    public string Inspect(string zipPath)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        var manifest = Validate(zip);
        return $"Вариантов боёв — {manifest.Runs.Length}, выбрано — {manifest.Runs.Count(r => r.Selected)}, " +
               $"перенесено в карточки — {manifest.Ledger.Length}. Сценариев — {(manifest.Draft ? 1 : 0) + (manifest.Scenarios?.Length ?? 0)}." +
               (manifest.Pause is {} pause ? $" Есть незавершённый бой на отметке {pause.TimeMs / 1000m} с." : "") +
               (manifest.CardChoices?.Length > 0 ? " Сохранён выбор карточек при переносе." : "");
    }

    public void Restore(string zipPath)
    {
        // Не извлекаем файлы из ZIP в каталог проекта. Считываем только данные
        // фиксированной схемы и пересобираем базу в единой транзакции.
        using var zip = ZipFile.OpenRead(zipPath);
        var manifest = Validate(zip);
        using var db = OpenArchive();
        using var tx = db.Database.BeginTransaction();
        Checkpoint(db);
        db.ClearForRestore();
        if (manifest.Draft) Save(db, "draft", Get<Scenario>(zip, "draft.json"));
        if (manifest.Pause != null) Save(db, PauseKey, manifest.Pause);
        for (int i = 0; i < (manifest.Scenarios?.Length ?? 0); i++)
            Save(db, Prefix + manifest.Scenarios![i], Get<Scenario>(zip, $"scenarios/{i}.json"));
        foreach (var run in manifest.Runs)
        {
            db.RestoreVariant(run.Id, Get<RunRecord>(zip, $"runs/{run.Id}.json"));
            if (run.Selected) db.SelectInTransaction(run.Id);
        }
        Save(db, "ledger", manifest.Ledger);
        if (manifest.CardChoices != null)
        {
            ProjectItems(db, manifest.Ledger, manifest.CardChoices);
            Save(db, "cardChoices", manifest.CardChoices);
        }
        tx.Commit();
    }

    private static T Get<T>(ZipArchive zip, string name) where T : class
    {
        var entry = zip.GetEntry(name) ?? throw new InvalidDataException($"В проекте отсутствует {name}.");
        try
        {
            using var reader = new StreamReader(entry.Open(), new UTF8Encoding(false, true));
            return Files.Read<T>(reader.ReadToEnd());
        }
        catch (JsonException ex) { throw new InvalidDataException($"Некорректные данные {name}.", ex); }
    }

    private static Manifest Validate(ZipArchive zip)
    {
        const long maxEntry = 256L * 1024 * 1024;
        if (zip.Entries.Any(e => e.Length > maxEntry) ||
            zip.Entries.Select(e => e.FullName).Distinct(StringComparer.Ordinal).Count() != zip.Entries.Count)
            throw new InvalidDataException("Слишком крупная запись или повтор файла в архиве.");
        var manifest = Get<Manifest>(zip, "manifest.json");
        var names = manifest.Scenarios ?? [];
        var choices = manifest.CardChoices ?? [];
        if (manifest.Format != Format(names.Length, choices.Length, manifest.Pause) ||
            manifest.Pause != null && !manifest.Draft ||
            zip.Entries.Count != 1 + (manifest.Draft ? 1 : 0) + manifest.Runs.Length + names.Length)
            throw new InvalidDataException("Неизвестный формат или состав архива MP.");
        var scenarioIds = new HashSet<string>(StringComparer.Ordinal);
        if (manifest.Draft)
        {
            var draft = Get<Scenario>(zip, "draft.json");
            CheckScenario(draft);
            manifest.Pause?.Resume(draft);
            scenarioIds.Add(draft.Id);
        }
        for (int i = 0; i < names.Length; i++)
        {
            var s = Get<Scenario>(zip, $"scenarios/{i}.json");
            CheckScenario(s);
            if (s.Id != names[i] || !scenarioIds.Add(s.Id))
                throw new InvalidDataException("Повтор или несовпадение имени сценария.");
        }
        var selected = new HashSet<string>();
        var indexed = new Dictionary<long, string>();
        foreach (var run in manifest.Runs)
        {
            if (run == null || run.Id <= 0 || !indexed.TryAdd(run.Id, run.Battle) ||
                run.Selected && !selected.Add(run.Battle))
                throw new InvalidDataException("Некорректный список вариантов.");
            var saved = Get<RunRecord>(zip, $"runs/{run.Id}.json");
            CheckScenario(saved.Scenario, validateRules: Battle.SupportsVersion(saved.EngineVersion));
            if (run.Battle != saved.Report.Battle || run.Battle != saved.Scenario.Id ||
                run.Seed != saved.Report.Seed || run.Seed != saved.Scenario.Seed ||
                run.TimeMs != saved.Report.TimeMs || saved.Report.TimeMs < 0 ||
                saved.Report.TimeMs > saved.Scenario.LimitSeconds * 1000L ||
                saved.Report.Sides.Any(s => s == null) || saved.Report.Points.Any(p => p == null) ||
                saved.Report.Objectives.Any(g => g == null) || saved.Report.Items?.Any(i => i == null) == true ||
                saved.Report.Units.Any(u => u == null || u.Ammo < 0 || u.Spent < 0) ||
                saved.Report.Units.Select(u => u.Id).Distinct().Count() != saved.Report.Units.Length ||
                saved.Report.Journal.Any(e => e == null || e.TimeMs < 0 || e.TimeMs > run.TimeMs))
                throw new InvalidDataException($"Отчёт №{run.Id} расходится с описанием варианта.");
        }
        var posted = new HashSet<string>();
        foreach (long id in manifest.Ledger)
            if (!indexed.TryGetValue(id, out var battle) || !posted.Add(battle))
                throw new InvalidDataException("Некорректная последовательность переноса в карточки.");
        var runs = manifest.Ledger.ToHashSet();
        var seen = new HashSet<(long, string)>();
        foreach (var choice in choices)
            if (choice == null || string.IsNullOrWhiteSpace(choice.Unit) || !runs.Contains(choice.Run) ||
                !seen.Add((choice.Run, choice.Unit)) || choice.Source is long source &&
                (!indexed.TryGetValue(source, out var from) || from != indexed[choice.Run]))
                throw new InvalidDataException("Некорректная ссылка на вариант для карточки.");
        foreach (var group in choices.Where(c => c.Source != null).GroupBy(c => c.Source))
        {
            var participants = Participants(Get<RunRecord>(zip, $"runs/{group.Key}.json")).Select(u => u.Id).ToHashSet();
            if (group.Any(c => !participants.Contains(c.Unit)))
                throw new InvalidDataException("В сохранённом варианте отсутствует участник переноса.");
        }
        return manifest;
    }

    private static void CheckScenario(Scenario scenario, bool validateRules = true)
    {
        if (scenario.Groups.Any(g => g == null || g.Units.Any(b => b == null)) ||
            scenario.Rules.Models.Any(m => m == null) || scenario.Points.Any(p => p == null) ||
            scenario.Links.Any(l => l == null) || scenario.Orders.Any(o => o == null) ||
            scenario.Objectives.Any(o => o == null) || scenario.Format != 1 ||
            scenario.Transfers?.Any(t => t == null) == true || scenario.Overrides?.Any(o => o == null) == true ||
            scenario.Rules.Catalogue?.Any(g => g == null) == true || scenario.Rules.Support?.Any(s => s == null) == true ||
            scenario.Rules.Districts?.Any(d => d == null) == true || scenario.Decisions?.Any(d => d == null) == true ||
            scenario.Barrages?.Any(b => b == null) == true || scenario.Flights?.Any(f => f == null) == true ||
            scenario.Works?.Any(w => w == null) == true || scenario.Depots?.Any(d => d == null) == true)
            throw new InvalidDataException("Повреждён состав сценария.");
        if (!validateRules) return;
        try { _ = new Battle(scenario); }
        catch (ArgumentException ex) { throw new InvalidDataException($"Сценарий «{scenario.Id}» не прошёл проверку.", ex); }
    }
}
