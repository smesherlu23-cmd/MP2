using MP.Domain;

namespace MP.Application;

public enum ComparisonArea { Summary, Objectives, Conditions, Control, Units }

// Сравниваем значения по идентификаторам, а не по позиции в исходном массиве.
// null означает, что такой строки в одном из вариантов нет.
public sealed record ComparisonRow(ComparisonArea Area, string Title, object?[] Values)
{
    public bool Changed => Values.Skip(1).Any(value => !Equals(Values[0], value));
    public long? Delta(int column) => Values[0] is int first && Values[column] is int next ? (long)next - first : null;
}

public sealed record VariantComparison(RunInfo[] Runs, ComparisonRow[] Rows)
{
    public static VariantComparison Load(IArchive archive, IReadOnlyList<long> ids, CancellationToken token = default)
    {
        if (ids.Count < 2 || ids.Distinct().Count() != ids.Count)
            throw new ArgumentException("Выберите как минимум два разных варианта.");
        var catalog = archive.List().ToDictionary(r => r.Id);
        var runs = ids.Select(id => catalog.TryGetValue(id, out var r) ? r :
            throw new ArgumentException($"Вариант №{id} отсутствует в архиве.")).ToArray();
        var rows = new Dictionary<(ComparisonArea, string, string), ComparisonRow>();
        for (int i = 0; i < ids.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            // Для большого архива оставляем только данные сравнения. Журналы и
            // изображения всех вариантов не должны одновременно находиться в памяти.
            var run = archive.Get(ids[i]);
            void Add(ComparisonArea area, string key, object value, string group = "")
            {
                if (!rows.TryGetValue((area, group, key), out var row))
                {
                    var title = group.Length == 0 ? key : $"{group} · {key}";
                    rows[(area, group, key)] = row = new(area, title, new object?[ids.Count]);
                }
                row.Values[i] = value;
            }

            var report = run.Report;
            Add(ComparisonArea.Summary, "Бой", report.Battle);
            Add(ComparisonArea.Summary, "Время боя", report.TimeMs);
            Add(ComparisonArea.Summary, "Завершение", string.Join(", ",report.Reasons.Select(reason => reason switch
            {
                EndReason.SideOut => "Выбытие стороны", EndReason.GameMaster => "Решение ведущего",
                EndReason.ObjectivesFinal => "Задачи определены", _ => "Лимит времени"
            })));
            foreach (var side in report.Sides)
            {
                void Metric(string title, int value) => Add(ComparisonArea.Summary, title, value, side.Side);
                Metric("Люди", side.People);
                Metric("Машины", side.Vehicles);
                Metric("Выбыли", side.Unavailable);
                Metric("Ранены", side.Wounded);
                Metric("Погибли", side.Dead);
                Metric("Потеряно машин", side.VehiclesLost);
                Metric("Плен", side.Captured);
                Metric("Сдались", side.Surrendered);
                Metric("Отошли", side.Withdrawn);
                Metric("Эвакуированы", side.Evacuated);
                Metric("Ожидаются", side.Pending);
                Metric("Расход", side.Spent);
            }
            foreach (var goal in report.Objectives)
                Add(ComparisonArea.Objectives, goal.Id, goal, goal.Side);
            foreach (var point in report.Points) Add(ComparisonArea.Control, point.Point, point);
            foreach (var unit in report.Units) Add(ComparisonArea.Units, unit.Id, unit);

            var s = run.Scenario;
            var rules = s.Rules;
            void Setting(string name, object value) => Add(ComparisonArea.Conditions, name, value);
            Setting("Версия ядра", run.EngineVersion);
            Setting("Начальное число", s.Seed);
            Setting("Лимит боя, с", s.LimitSeconds);
            Setting("Кубик", $"D{rules.Dice}");
            Setting("Влияние кубика, %", rules.Influence);
            Setting("Погода", rules.Weather);
            Setting("Освещение", rules.Light);
            Setting("Общая поправка", rules.Conditions);
            Setting("Связь", rules.Radio == Radio.Everyone ? "У всех" : "У офицеров");
            Setting("Задержка донесения, с", rules.ReportSeconds);
            Setting("Наблюдение, %", rules.Observation);
            Setting("Обзор каждые, с", rules.IntervalSeconds);
            Setting("Поправка за движение", rules.MovingBonus);
            Setting("Крупная группа", rules.LargeGroup);
            Setting("За численность", rules.VisibleBonus);
            Setting("За длительность", rules.WatchBonus);
            Setting("Время обзора, с", rules.WatchSeconds);
            Setting("Время действия, с", rules.ActionSeconds);
            Setting("Работа служб, с", rules.ServiceSeconds);
            Setting("Штраф за ранение", rules.WoundPenalty);
            Setting("Ранение на борту, %", rules.OnBoardInjuryChance);
            Setting("Сбор трофеев", rules.Collect ? "Да" : "Нет");

            // В коллекциях записи с одинаковым ключом, например приказы
            // одной группе в разные моменты, сравниваются как единое расписание.
            void Describe<T>(string section, IEnumerable<T>? entries, Func<T,string> key, Func<T,string> describe)
            {
                foreach (var group in (entries ?? []).GroupBy(key))
                    Add(ComparisonArea.Conditions, group.Key,
                        string.Join("\n",group.Select(describe).Order(StringComparer.Ordinal)),section);
            }
            Describe("Группа", s.Groups, g => g.Id, g =>
                $"{g.Side} · {g.Point}, {g.Meter} м · прибытие {g.ArrivalSeconds} с · {g.Player} · {g.Detachment}\n" +
                string.Join(", ",g.Units.OrderBy(b=>b.Prefix,StringComparer.Ordinal).Select(b=>$"{b.Model} × {b.Count} ({b.Prefix})")));
            Describe("Приказ", s.Orders, o => o.Target, o =>
                $"{o.AtSeconds} с · {o.Mission switch { Mission.Move=>"Перейти", Mission.Occupy=>"Занять", Mission.Hold=>"Удерживать",
                    Mission.Withdraw=>"Отойти", _=>"Резерв" }} · {string.Join(" → ",o.Route??[])}" +
                (o.Meter is int end ? $" · {end} м" : "") + (o.Delivered ? "" : " · не доставлен") +
                (o.Together ? " · вместе" : "") + (o.WaitSeconds is int wait ? $" · ждать {wait} с" : "") +
                (o.After != null ? $" · после {o.After}" : "") +
                (o.OnContact == Contact.Stop ? " · остановка при контакте" : o.OnContact == Contact.Withdraw ? " · отход при контакте" : "") +
                (o.BreakBelow is int threshold ? $" · отход при составе ниже {threshold}%" : "") +
                (o.Fallback?.Length > 0 ? $" · отход через {string.Join(" → ",o.Fallback)}" : "") +
                (string.IsNullOrWhiteSpace(o.Text) ? "" : $" · {o.Text}"));
            Describe("Перевод", s.Transfers, t => t.ToGroup, t =>
                $"{t.AtSeconds} с · {string.Join(", ",t.Units.Order(StringComparer.Ordinal))}");
            Describe("Задача", s.Objectives, t => t.Id, t =>
                $"{t.Side} · {t.Goal switch { Goal.Control=>"Захват", Goal.Hold=>"Удержание", Goal.Arrive=>"Прибытие",
                    Goal.Preserve=>"Сохранение состава", _=>"Сюжетная" }} · {t.Group} · {string.Join(", ",t.Points??[])}" +
                (t.Required is int required ? $" · требуется {required}" : "") +
                (t.UntilSeconds is int until ? $" · до {until} с" : "") + (t.Strict ? " · строго" : ""));
            foreach (var decision in s.Decisions??[])
                Add(ComparisonArea.Conditions,decision.Objective,decision,"Решение");
            Describe("Точка",s.Points,p=>p.Id,p=>$"{p.Terrain} · {p.Length} м · скорость {p.SpeedLimit} м/с · обзор {p.Visibility}" +
                (p.Open?" · открытая":"")+(p.VisibleLimit is int max?$" · видно до {max}":"")+
                (p.District==null?"":$" · {p.District}")+(p.RearOf==null?"":$" · тыл {p.RearOf}"));
            static string Mode(Access a) => a switch { Access.Direct=>"Прямое действие", Access.Observe=>"Обзор", _=>"Переход" };
            Describe("Связь",s.Links,l=>l.From,l=>$"{(l.OneWay?"→":"↔")} {l.To} · {Mode(l.Access)}" +
                (l.Reverse is Access reverse?$" · обратно {Mode(reverse)}":"")+(l.Requires==null?"":$" · после {l.Requires}"));
            Describe("Серия",s.Barrages,b=>b.Id,b=>$"{b.Side} · {b.Point} · {b.AtSeconds} с · {b.Profile} × {b.Count}"+(b.Cancelled?" · отменена":""));
            Describe("Рейс",s.Flights,f=>f.Id,f=>$"{f.Side} · {f.Point} · {f.AtSeconds} с · {f.Aircraft} · экипаж {f.Crew} · {f.Passengers} · {f.Profile} · задержка {f.DelaySeconds} с");
            Describe("Склад",s.Depots,d=>d.Id,d=>$"{d.Side} · {d.Point} · {d.Meter} м · {d.AtSeconds} с · {d.AmmoType} × {d.Amount}");
            Describe("Работы",s.Works,w=>w.Id,w=>$"{w.Engineer} · начало {w.AtSeconds} с · срок {w.DurationSeconds} с");
            foreach (var m in rules.Models) Add(ComparisonArea.Conditions,m.Id,m with { Picture=null },"Шаблон");
            foreach (var g in rules.Catalogue??[]) Add(ComparisonArea.Conditions,g.Id,g with { Picture=null },"Оснащение");
            foreach (var d in rules.Districts??[]) Add(ComparisonArea.Conditions,d.Id,d,"Застройка");
            foreach (var p in rules.Support??[]) Add(ComparisonArea.Conditions,p.Id,p,"Поддержка");
            foreach (var person in s.Overrides??[]) Add(ComparisonArea.Conditions,person.Unit,person,"Личная карточка");
        }
        return new(runs,[.. rows.Values]);
    }
}
