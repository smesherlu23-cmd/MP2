using System.Windows.Automation;
using System.Windows.Input;

namespace MP.Desktop;

internal sealed partial class MainWindow
{
    private sealed record ForceRow(string Группа, string Сторона, int Люди, int Машины, Formation _Group);

    private void AddToSide(string side)
    {
        if (data.Active != null || !CommitCurrent()) return;
        var dialog = Dialog($"Добавить на сторону «{side}»");
        var index = data.Draft.Groups.Length;
        bool empty = false;
        dialog.Content=ForceForm(dialog,side,()=>empty=true);
        if (dialog.ShowDialog() != true) return;
        if (empty) ShowPage("groups", side, null, true);
        else ShowPage("groups", side, index);
    }

    private FrameworkElement ForceForm(Window dialog,string side,Action beginEmpty)
    {
        var target = data.Draft;
        var sources = new List<(string Title, Func<Scenario> Read)> { ($"Текущий  ·  {target.Id}", () => target) };
        foreach (var id in data.Store.OtherScenarios())
            sources.Add(($"Проект  ·  {id}", () => data.Store.ReadScenario(id)));
        foreach (var example in data.Templates.Values.OrderBy(x => x.Id))
            sources.Add(($"Пример  ·  {example.Id}", () => example));

        var source = target;
        var pick = Choices(sources.Select(s => s.Title), 0, 360);
        var query = Input("", 266);
        var name = Input("", 360);
        var anchor = target.Groups.First(g => g.Side == side && g.ArrivalSeconds == 0);
        var position = Choices(target.Points.Select(p => p.Id), Array.FindIndex(target.Points, p => p.Id == anchor.Point), 266);
        AutomationProperties.SetName(pick, "Исходный сценарий");
        AutomationProperties.SetName(query, "Поиск по названию группы, стороне или составу");
        AutomationProperties.SetName(name, "Название новой группы");
        AutomationProperties.SetName(position, "Начальная точка");
        var table = Table(Array.Empty<ForceRow>());
        table.AutoGeneratingColumn+=(_,e)=>
        {
            e.Column.Width=new DataGridLength(e.PropertyName switch
            {
                "Группа"=>252, "Сторона"=>178, "Люди"=>82, _=>96
            });
        };
        AutomationProperties.SetName(table, "Штатные составы групп");
        var details = Label("", 13, Muted);
        var capacity = Label("", 13, Muted);
        var used = Counts(target);
        int room = 10000 - used.People - used.Vehicles;
        var names = target.Groups.SelectMany(g => new[] { g.Id, g.Side }).ToHashSet();
        var blank = Btn("+ Пустая группа", () => { beginEmpty(); dialog.DialogResult = true; });
        blank.HorizontalAlignment=HorizontalAlignment.Left;
        var cancel = Btn("Отмена", () => dialog.DialogResult = false);
        cancel.IsCancel = true;
        var add = Btn("Добавить", () =>
        {
            if (table.SelectedItem is not ForceRow row) return;
            var candidate = WithNewGroup(target, side, (string)position.SelectedItem, name.Text.Trim(), source, row._Group);
            new Battle(candidate).Step();
            data.Change(candidate);
            dialog.DialogResult = true;
        }, true);
        add.IsDefault = true;

        void Check()
        {
            var row = table.SelectedItem as ForceRow;
            string title = name.Text.Trim();
            string? problem = row == null ? "Выберите группу." :
                row.Люди + row.Машины > room ? $"Недостаточно места. Можно добавить ещё {room:N0} участников." :
                title.Length == 0 ? "Введите название группы." :
                names.Contains(title) ? "Это название уже занято." : null;
            capacity.Text = problem ?? "Копируется только состав. Участники получат новые номера без личных правок и приказов.";
            capacity.Foreground = ColorOf(problem == null ? Muted : Clay);
            add.IsEnabled = problem == null;
        }
        void Select()
        {
            var row = table.SelectedItem as ForceRow;
            string title = row?.Группа ?? "";
            for (int n = 2; names.Contains(title); n++) title = $"{row?.Группа} · {n}";
            name.Text = title;
            name.IsEnabled = position.IsEnabled = row != null;
            details.Text = row == null ? "Нет подходящих групп" :
                row.Группа+"    ·    "+string.Join("    ·    ", row._Group.Units.Select(b => $"{b.Model} × {b.Count}"));
            details.ToolTip = details.Text;
            Check();
        }
        ForceRow[] catalogue = [];
        void Filter()
        {
            string q = query.Text.Trim();
            var shown = q.Length == 0 ? catalogue : catalogue.Where(row =>
                $"{row.Группа} {row.Сторона} {row._Group.Player} {row._Group.Detachment}".Contains(q, StringComparison.OrdinalIgnoreCase) ||
                row._Group.Units.Any(b => b.Model.Contains(q, StringComparison.OrdinalIgnoreCase))).ToArray();
            table.ItemsSource = shown;
            table.SelectedIndex = shown.Length == 0 ? -1 : 0;
            Select();
        }
        void Load()
        {
            catalogue = [];
            table.ItemsSource = catalogue;
            Select();
            if (pick.SelectedIndex < 0) return;
            source = sources[pick.SelectedIndex].Read();
            var models = source.Rules.Models.ToDictionary(m => m.Id);
            catalogue = source.Groups.Where(g => g.Units.Length > 0).OrderBy(g => g.Side != side).Select(g => new ForceRow(g.Id, g.Side,
                g.Units.Sum(b => b.Count * (models[b.Model].Kind == Kind.Person ? 1 : models[b.Model].CrewCount)),
                g.Units.Where(b => models[b.Model].Kind == Kind.Vehicle).Sum(b => b.Count), g)).ToArray();
            Filter();
        }

        table.SelectionChanged += (_, _) => Select();
        table.MouseDoubleClick += (_, e) =>
        {
            if (add.IsEnabled && e.ChangedButton == MouseButton.Left && e.OriginalSource is DependencyObject child &&
                ItemsControl.ContainerFromElement(table, child) is DataGridRow { IsSelected: true })
                add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        name.TextChanged += (_, _) => Check();
        query.TextChanged += (_, _) => Filter();
        pick.SelectionChanged += (_, _) => Guard(Load);
        var head = Stack(Label($"Добавить на сторону «{side}»", 20, Ink, true), Space(0,12),
            Row(Field("Исходный сценарий", pick), Space(14), Field("Поиск по группе или составу", query))).Gap(0,0,0,10);
        var foot = Stack(details.Gap(0,9,0,11),
            Row(Field("Название новой группы", name), Space(14), Field("Начальная точка", position)),
            capacity.Gap(0,10,0,16), Split(blank, Row(cancel, Space(8), add)));
        var layout = new DockPanel { Width = 640, Height = Math.Min(505, SystemParameters.WorkArea.Height - 110) };
        NameScope.SetNameScope(layout,new NameScope());
        layout.RegisterName("Groups",table);
        layout.RegisterName("Filter",query);
        DockPanel.SetDock(head, Dock.Top);
        DockPanel.SetDock(foot, Dock.Bottom);
        layout.Children.Add(head);
        layout.Children.Add(foot);
        layout.Children.Add(PanelOf(table, 4));
        Load();
        return layout.Gap(20,18,20,18);
    }

    // Копируем только задействованные образцы, их экипажи и комплекты. Совпадение названий
    // не даёт права менять параметры действующей группы или связывать подпись с чужим комплектом.
    private static Scenario WithNewGroup(Scenario target, string side, string point, string name, Scenario source, Formation original)
    {
        var models = target.Rules.Models.ToDictionary(m => m.Id);
        var gear = (target.Rules.Catalogue ?? []).ToDictionary(g => g.Id);
        var labels = models.Values.Select(m => m.Equipment).Concat((target.Overrides ?? []).Select(x => x.Equipment))
            .OfType<string>().Where(id => !gear.ContainsKey(id)).ToHashSet();
        var sourceModels = source.Rules.Models.ToDictionary(m => m.Id);
        var sourceGear = (source.Rules.Catalogue ?? []).ToDictionary(g => g.Id);
        var mapped = new Dictionary<string, string>();

        string? Equipment(string? id)
        {
            if (id == null) return null;
            string key = id;
            if (!sourceGear.TryGetValue(id, out var item))
            {
                for (int i = 2; gear.ContainsKey(key); i++) key = $"{id} · {i}";
                labels.Add(key);
                return key;
            }
            for (int i = 2; labels.Contains(key) || gear.TryGetValue(key, out var other) && other != (item with { Id = key }); i++)
                key = $"{id} · {i}";
            gear.TryAdd(key, item with { Id = key });
            return key;
        }

        string ResolveModel(string id)
        {
            if (mapped.TryGetValue(id, out var done)) return done;
            var model = sourceModels[id];
            if (model.CrewModel != null && (model.Kind != Kind.Vehicle || sourceModels[model.CrewModel].Kind != Kind.Person))
                throw new ArgumentException($"Проверьте экипаж шаблона «{id}».");
            var incoming = model with
            {
                Equipment = Equipment(model.Equipment),
                CrewModel = model.CrewModel == null ? null : ResolveModel(model.CrewModel)
            };
            string key = id;
            for (int i = 2; models.TryGetValue(key, out var other) && other != (incoming with { Id = key }); i++)
                key = $"{id} · {i}";
            models.TryAdd(key, incoming with { Id = key });
            return mapped[id] = key;
        }

        var reserved = target.Groups.SelectMany(g => g.Units).Concat(original.Units).Select(b => b.Prefix).ToHashSet();
        foreach (var id in target.Groups.SelectMany(g => new[] { g.Id, g.Side }).Append(name))
        {
            int delimiter = id.IndexOf('-');
            if (delimiter > 0) reserved.Add(id[..delimiter]);
        }
        int next = 1;
        string Prefix()
        {
            while (!reserved.Add($"U{next}")) next++;
            return $"U{next++}";
        }
        var batches = original.Units.Select(b => new Batch(Prefix(), ResolveModel(b.Model), b.Count)).ToArray();
        var group = new Formation(name, side, point, 0, batches);
        var rules = target.Rules with
        {
            Models = models.Values.ToArray(),
            Catalogue = gear.Count == 0 ? target.Rules.Catalogue : gear.Values.ToArray()
        };
        return target with { Rules = rules, Groups = [..target.Groups, group] };
    }

    private void VerifyForcePicker()
    {
        var start = Starter();
        var target = start with { Rules = start.Rules with { Catalogue = [new Gear("Броня","A",10,2)] } };
        var unit = new Formation("Состав", "Север", "Позиция 1", 0,
            [new("U1","Машина",2), new("U2","Боец",3)], 40, "Игрок", "Отряд");
        var source = start with
        {
            Groups = [..start.Groups, unit], Overrides = [new PersonalSettings("U2-0001", "Имя")],
            Rules = start.Rules with
            {
                Catalogue = [new Gear("Броня","A",25,7), new Gear("Комплект 01","B",30,3)],
                Models = start.Rules.Models.Select(m => m.Id switch
                {
                    "Машина" => m with { Equipment = "Броня" },
                    "Экипаж" => m with { Speed = m.Speed + 1 },
                    _ => m
                }).ToArray()
            }
        };
        string before = Files.Write(target);
        var next = WithNewGroup(target, "Юг", "Позиция 2", "Новая", source, unit);
        new Battle(next).Step();
        var added = next.Groups[^1];
        var tank = next.Rules.Models.Single(m => m.Id == added.Units[0].Model);
        var crew = next.Rules.Models.Single(m => m.Id == tank.CrewModel);
        var person = next.Rules.Models.Single(m => m.Id == added.Units[1].Model);
        var catalogue = next.Rules.Catalogue!;
        if (Files.Write(target) != before || added.Side != "Юг" || added.Point != "Позиция 2" ||
            added.ArrivalSeconds != 0 || added.Player != null || added.Detachment != null ||
            next.Orders != target.Orders || next.Overrides != target.Overrides ||
            added.Units.Any(b => b.Prefix is "U1" or "U2") || !added.Units.Select(b => b.Count).SequenceEqual([2,3]) ||
            !next.Rules.Models.Take(target.Rules.Models.Length).SequenceEqual(target.Rules.Models) ||
            tank.Id == "Машина" || crew.Id == "Экипаж" || crew.Speed != 3 ||
            catalogue.Single(g => g.Id == "Броня").Power != 2 || catalogue.Single(g => g.Id == tank.Equipment).Power != 7 ||
            catalogue.Any(g => g.Id == "Комплект 01") || catalogue.Single(g => g.Id == person.Equipment).Power != 3)
            throw new InvalidOperationException("Ошибка переноса штатного состава между сценариями.");
        var copy = WithNewGroup(next, "Юг", "Позиция 2", "Копия", source, unit);
        new Battle(copy).Step();
        if (!copy.Rules.Models.SequenceEqual(next.Rules.Models) || !copy.Rules.Catalogue!.SequenceEqual(catalogue))
            throw new InvalidOperationException("Повторное добавление состава создало лишние шаблоны.");
    }
}
