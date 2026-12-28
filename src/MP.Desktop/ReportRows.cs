using System.Windows.Input;
using Condition = MP.Domain.Condition;

namespace MP.Desktop;

internal sealed partial class MainWindow
{
    // Связывает строку, пояснение и историю событий даже после сортировки таблицы.
    private sealed record ReportItem(int View, string Key, string Title, string Detail, long? At = null);

    private static FrameworkElement ReportEmpty(string title, TextBox search, string message)
    {
        var clear = Btn("Очистить поиск", () => { search.Clear(); search.Focus(); });
        bool filtered = search.Text.Trim().Length != 0;
        var body = Stack(Label(filtered ? "Совпадений нет" : title,16,Ink,true),
            filtered ? clear.Gap(0,8) : Label(message,13,Muted).Gap(0,6));
        body.HorizontalAlignment = HorizontalAlignment.Center;
        body.VerticalAlignment = VerticalAlignment.Center;
        return PanelOf(body,10);
    }

    private FrameworkElement ReportRows(BattleReport report, TextBox search)
    {
        string filter = search.Text.Trim();
        bool Match(params string?[] values) => filter.Length == 0 ||
            values.Any(x => x?.Contains(filter,StringComparison.OrdinalIgnoreCase) == true);
        bool MatchedUnit(UnitResult u) => reportGroup != null ? u.Group == reportGroup :
            Match(u.Id,u.Side,u.Model,u.Group,u.Name,u.Position?.Point,
            u.Position?.House,u.Equipment,u.Reason,State(u));
        var units = report.Units;
        Func<object,ReportItem> selection = _ => throw new InvalidOperationException("Неизвестный раздел отчёта.");
        DataGrid GridFor<T>(IEnumerable<T> rows, Func<T,ReportItem> identify)
        {
            selection = item => identify((T)item);
            return Table(rows.ToArray());
        }
        var grid = reportTab switch
        {
            1 => GridFor(units.Where(MatchedUnit).Select(u=>new {
                Номер=u.Id, Имя=u.Name??"—", Состояние=State(u), Статус=u.Reason, Группа=u.Group,
                Положение=LocationText(u.Position), Тип=u.Model, Сторона=u.Side,
                Боезапас=u.Ammo, Расход=u.Spent, Путь_м=u.Distance,
                Помощь=u.Treated?"Да":"—", Комплект=u.Equipment??"—", В_машине=u.Vehicle??"—",
                Видел=u.SeenMs is long at ? $"{u.LastSeen} · {Time(at)}":"—",
                Донесение=u.ReportMs is long received ? $"{u.ReportPoint} · {Time(received)}":"—" }),
                r => new(1,r.Номер,$"{r.Номер}   ·   {r.Тип}   ·   {r.Состояние}   ·   {r.Статус}",
                    $"{r.Группа}   ·   {r.Положение}   ·   Боезапас {r.Боезапас}   ·   Расход {r.Расход}")),
            2 => GridFor(report.Objectives.Where(t=>Match(t.Id,t.Side,ResultText(t.Outcome))).Select(t=>new {
                Задача=t.Id, Сторона=t.Side, Прогресс=ProgressText(t),
                Оценка=IsRunningReport ? "В процессе" : ResultText(t.Outcome), _goal=t }),
                r => new(2,r.Задача,$"{r.Задача}   ·   {r.Прогресс}",GoalNote(r._goal,report))),
            3 => GridFor(report.Points.Where(p=>Match(p.Point,p.Owner,Translate(p.Control.ToString()))).Select(p=>new {
                Позиция=p.Point, Сторона=p.Owner??"—", Контроль=Translate(p.Control.ToString()) }),
                r => new(3,r.Позиция,r.Позиция,$"{r.Контроль}   ·   {r.Сторона}")),
            4 => GridFor((report.Houses??[]).Where(h=>Match(h.Id,h.Point,h.Owner)).Select(h=>new {
                Дом=h.Id, Точка=h.Point, Отметка_м=h.Meter, Прочность=h.Durability, Контроль=h.Owner??"—",
                Внутри=units.Count(u=>u.Position?.House==h.Id && u.Wound!=Condition.Heavy) }),
                r => new(4,r.Дом,r.Дом,$"{r.Точка}   ·   {r.Отметка_м} м   ·   Внутри {r.Внутри}")),
            5 => GridFor((report.Support??[]).Where(t=>Match(t.Id,t.State,Translate(t.State))).Select(t=>new {
                Событие=t.Id, Состояние=Translate(t.State), Выполнено=t.Completed, Осталось=t.Remaining,
                Машина=VehicleState(t.Aircraft), На_борту=t.OnBoard?.Length??0 }),
                r => new(5,r.Событие,r.Событие,r.Состояние)),
            6 => GridFor((report.Stores??[]).Where(t=>Match(t.Id)).Select(t=>new {
                Склад=t.Id, Осталось=t.Remaining, Передано=t.Delivered, Прибыл=t.Present?"Да":"Нет" }),
                r => new(6,r.Склад,r.Склад,$"Передано {r.Передано:N0}   ·   Осталось {r.Осталось:N0}")),
            7 => GridFor((report.Items??[]).Where(t=>Match(t.Owner,t.Equipment,t.Id,t.Origin,t.Location?.Point)).Select(t=>new {
                Предмет=t.Equipment, Исходный_владелец=t.Origin, Владелец=t.Owner??"—", Место=LocationText(t.Location),
                Остаток=t.Ammo, Трофей=t.Trophy?"Да":"Нет", Повреждение=t.Broken?"Да":"Нет" }),
                r => new(7,r.Исходный_владелец,r.Предмет,$"История исходного владельца   ·   {r.Исходный_владелец}")),
            8 => GridFor((report.Observations??[]).Where(o=>Match(o.Point,o.Side) || Match(o.Observers) || Match(o.Identified))
                .Select(o=>new { Время=Time(o.TimeMs), Сторона=o.Side, Участок=o.Point,
                    Заметили=o.Presence ? o.Identified.Length.ToString() : "—",
                    Шанс=o.Check is Check check ? check.Chance.ToString("0.##")+"%" : "—",
                    Личные_номера=string.Join(", ",o.Identified), Наблюдатели=string.Join(", ",o.Observers), _at=o.TimeMs }),
                r => new(8,r.Участок,$"{r.Время}   ·   {r.Участок}   ·   {r.Сторона}",$"Наблюдатели   {r.Наблюдатели}",r._at)),
            // Поиск отдельного бойца не должен менять итоги по всей группе.
            _ => GridFor(units.GroupBy(u=>(u.Side,u.Group)).Where(g => g.Any(MatchedUnit)).Select(g=>new {
                Группа=g.Key.Group, Сторона=g.Key.Side, Люди=g.Count(u=>u.Kind==Kind.Person), Техника=g.Count(u=>u.Kind==Kind.Vehicle),
                Ранены=g.Count(u=>u.Wound is Condition.Light or Condition.Medium), Погибли=g.Count(u=>u.Wound==Condition.Heavy),
                Плен=g.Count(u=>u.Captor!=null), Расход=g.Sum(u=>(long)u.Spent),
                Точки=string.Join(", ",g.Select(u=>u.Position?.Point).OfType<string>().Distinct()) }),
                r => new(0,r.Группа,$"{r.Группа}   ·   {r.Сторона}", $"Люди {r.Люди}   ·   Техника {r.Техника}   ·   {r.Точки}"))
        };

        if (grid.Items.Count == 0)
            return ReportEmpty("Записей пока нет",search,"В этом расчёте для выбранного раздела нет данных.");
        var dock = new DockPanel();
        var foot = new ContentControl();
        DockPanel.SetDock(foot,Dock.Bottom);
        dock.Children.Add(foot);
        dock.Children.Add(grid);
        var message = Split(Label("Выберите строку для разбора. Enter откроет события.",13,Muted),
            Label($"Записей  {grid.Items.Count:N0}",13,Muted));
        foot.Content = message.Gap(1,10,1,2);
        grid.SelectionChanged += (_,_) =>
        {
            if (grid.SelectedItem == null)
            {
                reportSelection = null;
                foot.Content = message;
                return;
            }
            var item = selection(grid.SelectedItem);
            reportSelection = item;
            var actions = Row();
            if (item.View == 0)
                actions.Children.Add(Btn("Участники",()=>SelectReportView(1,item.Key,groupOnly:true)).Gap(0,0,8));
            actions.Children.Add(Btn("События",()=>ViewEvents(item),false,"\uE8A5"));
            var details = Stack(ReportLabel(item.Title,14,Ink,true),ReportLabel(item.Detail).Gap(0,3));
            foot.Content = Split(details.Gap(1,0,12),actions).Gap(0,10,0,1);
        };
        grid.MouseDoubleClick += (_,e) =>
        {
            if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(grid,source) is DataGridRow row)
                Guard(()=>ViewEvents(selection(row.Item)));
        };
        grid.PreviewKeyDown += (_,e) =>
        {
            if (e.Key != Key.Enter || grid.SelectedItem == null) return;
            e.Handled = true;
            Guard(()=>ViewEvents(selection(grid.SelectedItem)));
        };
        if (reportSelection is { } saved && saved.View == reportTab)
        {
            reportSelection = null;
            var row = grid.Items.Cast<object>().FirstOrDefault(r=>
            {
                var match=selection(r);
                return match.Key==saved.Key && match.At==saved.At;
            });
            if (row != null)
            {
                grid.SelectedItem = row;
                grid.Loaded += (_,_) => grid.ScrollIntoView(row);
            }
        }
        else if (grid.Items.Count == 1) grid.SelectedIndex = 0;
        else if (reportTab == 1 && filter.Length > 0)
        {
            // Номер машины входит и в номера членов экипажа. Выделяем точное совпадение.
            var exact = grid.Items.Cast<object>().FirstOrDefault(r=>selection(r).Key == filter);
            if (exact != null)
            {
                grid.SelectedItem = exact;
                grid.Loaded += (_,_) => grid.ScrollIntoView(exact);
            }
        }
        return dock;
    }

    private string GoalNote(GoalResult g, BattleReport report)
    {
        var decision = IsRunningReport ? null : data.Source.Decisions?.FirstOrDefault(d => d.Objective == g.Id);
        if (decision != null) return "Решение ведущего   ·   " + decision.Reason;
        var goal = data.Source.Objectives.Single(x => x.Id == g.Id);
        if (goal.Goal == Goal.Hold)
        {
            string point = goal.Points![0];
            var loss = report.Journal.FirstOrDefault(e=>e.Event=="control" && e.Point==point && e.Target!=goal.Side);
            if (loss != null && loss.TimeMs < g.Required*1000L)
                return $"{point}   ·   Удержание прервано на отметке {Time(loss.TimeMs)}";
            return $"{point}   ·   Непрерывное удержание с начала боя";
        }
        return goal.Goal switch
        {
            Goal.Control => "Ключевые точки   ·   " + string.Join(", ",goal.Points ?? []),
            Goal.Arrive => "Прибытие   ·   " + goal.Group,
            Goal.Preserve => "Сохранить состав   ·   " + (goal.Group ?? goal.Side),
            _ => "Оценку сюжетной задачи задаёт ведущий"
        };
    }
}
