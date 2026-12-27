using System.Windows.Input;

namespace MP.Desktop;

internal sealed partial class MainWindow
{
    private static Button ReviewLink(string title, Action run)
    {
        var b = LinkButton(title, run);
        b.Padding = new Thickness(5,3,5,3);
        b.FontSize = 13;
        return b;
    }

    private static FrameworkElement Disclosure(string title, string summary, Func<FrameworkElement> details,
        FrameworkElement? tools = null)
    {
        var body = new Border { Visibility = Visibility.Collapsed };
        var arrow = Icon("\uE76C", Muted, 11);
        var button = ReviewLink(title, () =>
        {
            bool open = body.Visibility != Visibility.Visible;
            if (open && body.Child == null) body.Child = details().Gap(4,8,4,3);
            body.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            arrow.Text = open ? "\uE70D" : "\uE76C";
        });
        var caption = Label(summary,13,Muted);
        caption.ToolTip = summary;
        var line = new DockPanel();
        line.Children.Add(Row(arrow, Space(9), Label(title,14,Ink,true), Space(12)));
        line.Children.Add(caption);
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.Content = line;
        button.ToolTip = "Показать или скрыть подробности";
        return Stack(tools == null ? button : Split(button, tools), body);
    }

    // Индекс строки из формы хранится отдельно от позиции строки после сортировки.
    private static DataGrid ReviewTable<T>(T[] rows, Action<T> open)
    {
        var table = Table(rows, Math.Min(260, rows.Length*34+42));
        table.RowHeight = 34;
        table.ToolTip = "Двойной щелчок или Enter открывает выбранную запись";
        table.PreviewKeyDown += (_,e) =>
        {
            if (e.Key != Key.Enter || table.SelectedItem is not T row) return;
            e.Handled = true;
            Guard(() => open(row));
        };
        table.MouseDoubleClick += (_,e) =>
        {
            if (e.ChangedButton == MouseButton.Left && e.OriginalSource is DependencyObject child &&
                ItemsControl.ContainerFromElement(table, child) is DataGridRow { Item: T row })
                Guard(() => open(row));
        };
        return table;
    }

    private FrameworkElement ReviewField(Scenario s)
    {
        var tools = Row(ReviewLink($"Точки  {s.Points.Length}", () => ShowPage("field")), Space(9),
            ReviewLink($"Связи  {s.Links.Length}", () => ShowPage("links")), Space(9),
            ReviewLink($"Застройка  {s.Rules.Districts?.Length ?? 0}", () => ShowPage("districts")));
        var points = string.Join("  ·  ", s.Points.Select(p => p.Id));
        return PanelOf(Disclosure("Участки боя", points, () =>
        {
            var routes = s.Links.Select(l => (l.From,l.To))
                .Concat(s.Links.Where(l => !l.OneWay).Select(l => (l.To,l.From))).ToLookup(l => l.Item1, l => l.Item2);
            var positions = s.Groups.ToLookup(g => g.Point);
            return ReviewTable(s.Points.Select((p,i) => new
            {
                _Index = i, Точка = p.Id, Местность = p.Terrain, Длина = $"{p.Length} м", Групп = positions[p.Id].Count(),
                Переходы = string.Join(", ",routes[p.Id]), Застройка = p.District ?? "—"
            }).ToArray(), r => ShowPage("field",null,r._Index));
        },tools), 10);
    }

    private FrameworkElement ReviewTeam(Scenario s, string side, string dot)
    {
        var (people,machines) = Counts(s,side);
        var groups = s.Groups.Select((g,i) => (g,i)).Where(x => x.g.Side == side).ToArray();
        var summary = Label($"{people:N0} чел.    ·    Техника  {machines:N0}",13,Muted);
        summary.ToolTip = "Включая экипажи и подкрепления";
        var header = new DockPanel();
        header.Children.Add(new Border { Background = ColorOf(dot), Width = 10, Height = 10,
            CornerRadius = new CornerRadius(5), VerticalAlignment = VerticalAlignment.Center }.Gap(0,0,9));
        header.Children.Add(Split(Label(side,17,Ink,true),summary));
        var detachments = string.Join(", ", groups.Select(x => x.g.Detachment ?? x.g.Id).Distinct());
        var forces = Disclosure($"Группы  {groups.Length}", detachments, () =>
        {
            var models = s.Rules.Models.ToDictionary(m => m.Id);
            var roster = groups.Select(x => new
            {
                _Index = x.i, Группа = x.g.Id, Точка = x.g.Point,
                Люди = x.g.Units.Sum(b => b.Count*(models[b.Model].Kind == Kind.Person ? 1 : models[b.Model].CrewCount)),
                Машины = x.g.Units.Where(b => models[b.Model].Kind == Kind.Vehicle).Sum(b => b.Count)
            }).ToArray();
            return ReviewTable(roster, r => ShowPage("groups",side,r._Index));
        }, ReviewLink("Состав", () => ShowPage("groups",side)));

        var add = Btn("+ Добавить на сторону…",() => AddToSide(side));
        add.FontSize = 12;
        add.Padding = new Thickness(9,4,9,4);
        add.HorizontalAlignment = HorizontalAlignment.Left;
        var order = Array.FindIndex(s.Orders,o => o.Target == side && o.AtSeconds == 0);
        string orderText = order < 0 ? "Не задан" : s.Orders[order] switch
        {
            { Delivered: false } => "Не доставлен",
            { Text: { Length: > 0 } text } => text,
            var o => MissionText(o.Mission)
        };
        var title = Label(orderText,14,Ink,true);
        title.ToolTip = orderText;
        var divider = new Border { Height = 1, Background = ColorOf(Line) };
        var content = Stack(header, Space(0,8), forces, add.Gap(0,6), divider.Gap(0,11,0,6),
            Split(Label("Общий приказ",13,Muted), ReviewLink(order < 0 ? "+ Приказ" : "Приказы",
                () => ShowPage("orders",side,order < 0 ? null : order,order < 0))), title,
            Split(Label("Задачи",13,Muted), ReviewLink("+ Задача", () => ShowPage("goals",side,null,true))).Gap(0,8));
        if (!s.Objectives.Any(o => o.Side == side)) content.Children.Add(Label("Итог оценит ведущий",13,Muted));
        foreach (var (goal,index) in s.Objectives.Select((g,i) => (g,i)).Where(x => x.g.Side == side))
        {
            var goalLink = ReviewLink(goal.Id, () => ShowPage("goals",side,index));
            goalLink.Content = Label(goal.Id,14,Blue,true);
            goalLink.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            goalLink.Padding = new Thickness(0,1,0,1);
            var detail = goal.Goal switch
            {
                Goal.Control => "Контроль точек",
                Goal.Hold => goal.UntilSeconds is int t ? "Удержание до " + Duration(t) : "Удержание до конца боя",
                Goal.Arrive => "Прибытие",
                Goal.Preserve => "Сохранение состава",
                _ => "Оценка ведущего"
            };
            if (goal.Group != null) detail += "  ·  " + goal.Group;
            if (goal.Required != null) detail += "  ·  Требуется " + goal.Required;
            if (goal.Points is { Length:>0 }) detail += "  ·  " + string.Join(", ",goal.Points);
            var note = Label(detail,13,Muted);
            note.TextWrapping = TextWrapping.Wrap;
            goalLink.ToolTip = goal.Id + "\n" + detail;
            content.Children.Add(goalLink);
            content.Children.Add(note.Gap(0,1,0,2));
        }
        Button Support(string name, string key, IEnumerable<string> sides)
        {
            var owners = sides.ToArray();
            int first = Array.IndexOf(owners,side);
            return ReviewLink(first < 0 ? "+ " + name : $"{name}  {owners.Count(x => x == side)}",
                () => ShowPage(key,side,first < 0 ? null : first,first < 0));
        }
        content.Children.Add(new Border { Height = 1, Background = ColorOf(Line) }.Gap(0,10,0,6));
        var support = Row(Support("Артиллерия","support",(s.Barrages ?? []).Select(x => x.Side)),Space(6),
            Support("Авиация","air",(s.Flights ?? []).Select(x => x.Side)));
        content.Children.Add(Split(Label("Поддержка",13,Muted),support));
        return PanelOf(content,14);
    }

    private FrameworkElement ReviewPlan(Scenario s)
    {
        var plan = new List<(int Time,string Kind,string Name,string Page,int Index)>();
        void Add<T>(T[]? records, string kind, string key, Func<T,int> at, Func<T,string> describe, Func<T,bool>? include = null)
        {
            if (records == null) return;
            for (int i=0; i<records.Length; i++)
            {
                var item = records[i];
                if (include == null || include(item)) plan.Add((at(item),kind,describe(item),key,i));
            }
        }
        Add(s.Groups, "Подкрепление","groups",x => x.ArrivalSeconds,x => x.Id+"  ·  "+x.Point,x => x.ArrivalSeconds > 0);
        Add(s.Orders, "Приказ","orders",x => x.AtSeconds,x => x.Target+"  ·  "+MissionText(x.Mission)
            + (x.After == null ? "" : "  ·  После «"+x.After+"»") + (x.Delivered ? "" : "  ·  Не доставлен"));
        Add(s.Transfers, "Перевод","transfer",x => x.AtSeconds,x => $"{x.Units.Length} → {x.ToGroup}");
        Add(s.Barrages, "Артиллерия","support",x => x.AtSeconds,x => $"{x.Id}  ·  {x.Point}  ·  Залпов {x.Count}"
            + (x.Cancelled ? "  ·  Отменено" : ""));
        Add(s.Flights, "Авиация","air",x => x.AtSeconds,x => x.Id+"  ·  "+x.Point);
        Add(s.Depots, "Снабжение","supply",x => x.AtSeconds,x => $"{x.Id}  ·  {x.Point}  ·  {x.Amount}");
        Add(s.Works, "Работы","work",x => x.AtSeconds,x => x.Id+"  ·  "+Duration(x.DurationSeconds));
        var tools = Row(ReviewLink("Приказы",() => ShowPage("orders")),Space(9),
            ReviewLink("Переводы",() => ShowPage("transfer")),Space(9), ReviewLink("Склады",() => ShowPage("supply")),
            Space(9),ReviewLink("Работы",() => ShowPage("work")),Space(9),ReviewLink("Решения ГМа",() => ShowPage("decisions")));
        return PanelOf(Disclosure("План боя",$"Событий  {plan.Count}", () =>
        {
            if (plan.Count == 0) return Label("В плане пока нет событий.",13,Muted);
            var events = plan.OrderBy(p => p.Time).Select(p => new
            {
                _Page = p.Page, _Index = p.Index, Время = Time(p.Time*1000L), Событие = p.Kind, Подробности = p.Name
            }).ToArray();
            return ReviewTable(events,r => ShowPage(r._Page,null,r._Index));
        },tools),10);
    }

    private static FrameworkElement ReviewRatio(Scenario s, string[] sides)
    {
        var a = Counts(s,sides[0]);
        var b = Counts(s,sides[1]);
        string Ratio(int x, int y) => x == 0 || y == 0 ? $"{x} ∶ {y}" :
            x >= y ? $"{(double)x/y:0.##} ∶ 1" : $"1 ∶ {(double)y/x:0.##}";
        var hint = $"Люди  {Ratio(a.People,b.People)}    ·    Техника  {Ratio(a.Vehicles,b.Vehicles)}";
        return PanelOf(Disclosure("Соотношение сил",hint,() =>
        {
            var totals = s.Groups.GroupBy(g => g.Side).ToDictionary(side => side.Key,
                side => side.SelectMany(g => g.Units).GroupBy(batch => batch.Model)
                    .ToDictionary(model => model.Key,model => model.Sum(batch => batch.Count)));
            var left = totals[sides[0]];
            var right = totals[sides[1]];
            var rows = left.Keys.Union(right.Keys).Select(model => new
            {
                Образец = model, Первая = left.GetValueOrDefault(model), Вторая = right.GetValueOrDefault(model),
                Соотношение = Ratio(left.GetValueOrDefault(model),right.GetValueOrDefault(model))
            }).ToArray();
            var table = Table(rows,Math.Min(260,rows.Length*34+42));
            table.RowHeight = 34;
            table.AutoGeneratingColumn += (_,e) =>
            {
                if (e.PropertyName == "Первая") e.Column.Header = sides[0];
                if (e.PropertyName == "Вторая") e.Column.Header = sides[1];
            };
            return Stack(table,Label("В сводке учтены экипажи, в таблице показан состав групп по образцам.",12,Muted).Gap(0,7));
        }),10);
    }
}
