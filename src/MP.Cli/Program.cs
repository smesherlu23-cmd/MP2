using System.Diagnostics;
using System.Text;
using MP.Application;
using MP.Domain;
using MP.Engine;
using MP.Infrastructure;

Console.OutputEncoding = Encoding.UTF8;
bool standaloneMenu = args.Length == 0;
bool waitForExit = false;
try
{
    if (standaloneMenu || args is ["menu"])
    {
        Console.WriteLine($"MP  ·  Движок ролевой игры  ·  {Battle.Version}");
        var assembly = typeof(Program).Assembly;
        bool embedded = standaloneMenu || !Directory.Exists("examples");
        var files = embedded
            ? assembly.GetManifestResourceNames().Where(n => n.StartsWith("examples/", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal).ToArray()
            : Directory.GetFiles("examples", "*.json").Order(StringComparer.Ordinal).ToArray();
        Scenario LoadExample(string file)
        {
            if (!embedded) return Files.Load(file);
            using var reader = new StreamReader(assembly.GetManifestResourceStream(file)
                ?? throw new InvalidDataException($"Сценарий {file} не найден."));
            return Files.Read<Scenario>(reader.ReadToEnd());
        }
        for (int i = 0; i < files.Length; i++)
        {
            var scenario = LoadExample(files[i]);
            Console.WriteLine($"  {i + 1}. {scenario.Id}  ·  {scenario.LimitSeconds} с  ·  {files[i]}");
        }
        var archivePath = standaloneMenu
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MP", "battles.db")
            : Path.GetFullPath("battles.db");
        Console.WriteLine($"Архив результатов — {archivePath}");
        Console.WriteLine("Для выхода нажмите Enter.");
        Console.Write("Номер сценария или путь к файлу JSON > ");
        var answer = Console.ReadLine();
        if (string.IsNullOrWhiteSpace(answer)) return 0;
        waitForExit = standaloneMenu && !Console.IsInputRedirected;
        Scenario selected;
        if (int.TryParse(answer, out int index))
        {
            if (index < 1 || index > files.Length) throw new ArgumentException("Нет такого сценария.");
            selected = LoadExample(files[index - 1]);
        }
        else selected = Files.Load(answer.Trim().Trim('"'));
        Directory.CreateDirectory(Path.GetDirectoryName(archivePath)!);
        Calculate(selected, archivePath);
        return 0;
    }
    switch (args)
    {
        case ["series", var scenario, var amount]:
        {
            if (!int.TryParse(amount, out int count) || count < 1)
                throw new ArgumentException("Укажите положительное число прогонов.");
            var input = Files.Load(scenario);
            List<double> timings = [];
            var goals = input.Objectives.ToDictionary(g => g.Id, _ => new int[4]);
            long attempts = 0;
            int participants = 0;
            for (int i = 0; i < count; i++)
            {
                var test = input with { Seed = unchecked(input.Seed + i) };
                var timer = Stopwatch.StartNew();
                var result = new Battle(test).Run().Report;
                timings.Add(timer.Elapsed.TotalMilliseconds);
                participants = result.Units.Length;
                attempts += result.Journal.Count(e => e.Event == "attempt");
                foreach (var task in result.Objectives) goals[task.Id][(int)task.Outcome]++;
            }
            timings.Sort();
            Console.WriteLine($"{input.Id} · участников {participants} · прогонов {count} · действий {attempts}");
            double Percentile(double p) => timings[(int)Math.Ceiling(p * count) - 1];
            Console.WriteLine($"Время расчёта с отчётом (мс) · медиана {Percentile(.5):N1} · " +
                $"95-й процентиль {Percentile(.95):N1} · максимум {timings[^1]:N1}");
            foreach (var (name, totals) in goals)
                Console.WriteLine($"{name} · выполнено {totals[0]}, частично {totals[1]}, " +
                    $"не выполнено {totals[2]}, оценит ГМ {totals[3]}");
            break;
        }
        case ["run", _]:
        case ["run", _, _]:
        {
            Calculate(Files.Load(args[1]), args.Length == 3 ? args[2] : null);
            break;
        }
        case ["list", var db]:
        {
            using var archive = new Archive(db);
            foreach (var v in archive.List())
                Console.WriteLine($"#{v.Id}  {v.Battle}  seed={v.Seed}  {v.TimeMs / 1000m} с  {(v.Selected ? "сыгран" : "")}");
            break;
        }
        case ["select" or "replay", _, _]:
        case ["export" or "unit", _, _, _]:
        {
            using var archive = new Archive(args[1]);
            long id = long.Parse(args[2]);
            if (args[0] == "select")
            {
                archive.Select(id);
                Console.WriteLine($"Вариант №{id} выбран для статистики.");
                break;
            }
            var run = archive.Get(id);
            if (args[0] == "replay")
            {
                Print(Files.Replay(run).Report);
                Console.WriteLine("Повтор совпал с сохранённым отчётом.");
            }
            else if (args[0] == "export")
            {
                using var output = new StreamWriter(new FileStream(args[3], FileMode.CreateNew));
                output.Write(Files.Write(run));
            }
            else
            {
                var u = run.Report.Units.SingleOrDefault(x => x.Id == args[3]) ??
                    throw new ArgumentException("Нет участника с таким номером.");
                Console.WriteLine(Files.Write(u));
                foreach (var entry in run.Report.Journal.Where(e => e.Subject == u.Id || e.Target == u.Id))
                    Console.WriteLine(Files.Write(entry));
            }
            break;
        }
        case ["stats", var database]:
        {
            using var archive = new Archive(database);
            var results = archive.Selected();
            Console.WriteLine($"Сыграно боёв — {results.Count}");
            foreach (var side in results.SelectMany(r => r.Report.Sides).GroupBy(x => x.Side))
                Console.WriteLine($"{side.Key} · случаи ранений {side.Sum(s => s.Wounded)}, " +
                    $"гибели {side.Sum(s => s.Dead)}, потери машин {side.Sum(s => s.VehiclesLost)}, " +
                    $"расход {side.Sum(s => (long)s.Spent)}");
            break;
        }
        default:
            Console.WriteLine("""
                MP · движок ролевой игры
                  run    сценарий.json [архив.db]      Рассчитать бой
                  series сценарий.json число          Прогнать серию без записи в базу
                  list   архив.db                     Показать варианты
                  unit   архив.db № личный_номер      Открыть карточку и события
                  replay архив.db №                   Проверить точный повтор
                  export архив.db № новый_файл.json   Выгрузить данные и отчёт
                  select архив.db №                   Выбрать сыгранный вариант
                  stats  архив.db                     Сводка по выбранным вариантам
                """);
            return args is ["--help"] ? 0 : 1;
    }
    return 0;
}
catch (Exception ex) when (ex is ArgumentException or IOException or InvalidOperationException or
    FormatException or OverflowException or System.Text.Json.JsonException or System.Data.Common.DbException
    or InvalidDataException or UnauthorizedAccessException)
{
    Console.Error.WriteLine($"Ошибка. {ex.GetBaseException().Message}");
    return 2;
}
finally
{
    if (waitForExit)
    {
        Console.Write("Нажмите Enter, чтобы закрыть окно.");
        Console.ReadLine();
    }
}

static void Calculate(Scenario data, string? archivePath)
{
    var sw = Stopwatch.StartNew();
    var result = new Battle(data).Run();
    sw.Stop();
    Print(result.Report);
    Console.WriteLine($"Расчёт с формированием отчёта — {sw.Elapsed.TotalMilliseconds:N1} мс.");
    if (archivePath == null) return;
    using var archive = new Archive(archivePath);
    Console.WriteLine($"В архив добавлен вариант №{archive.Save(result)}.");
}

static void Print(BattleReport report)
{
    string Reason(EndReason reason) => reason switch
    {
        EndReason.SideOut => "выбытие стороны", EndReason.GameMaster => "остановка ГМ",
        EndReason.TimeLimit => "лимит времени", _ => "результаты задач определены"
    };
    Console.WriteLine($"{report.Battle} · {report.TimeMs / 1000m} с · {string.Join(", ", report.Reasons.Select(Reason))}");
    foreach (var s in report.Sides)
        Console.WriteLine($"{s.Side} · людей {s.People}, машин {s.Vehicles}, ранено {s.Wounded}, " +
            $"погибло {s.Dead}, потеряно машин {s.VehiclesLost}, расход {s.Spent}, ожидается {s.Pending}");
    foreach (var g in report.Objectives)
    {
        string status = g.Outcome switch
        {
            Outcome.Success => "выполнена", Outcome.Partial => "частично", Outcome.Failure => "не выполнена",
            _ => "оценит ГМ"
        };
        Console.WriteLine($"{g.Side} · {g.Id} — {status} ({g.Actual}/{g.Required})");
    }
    Console.WriteLine($"Записей в журнале — {report.Journal.Length}");
}
