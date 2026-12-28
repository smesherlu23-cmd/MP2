using Point = MP.Domain.Point;

namespace MP.Desktop;

public sealed partial class Editor : UserControl
{
    private sealed record Section(string Key, string Title, string Hint, Type Entity, List<object> Rows)
    {
        public bool Single => Entity == typeof(Scenario) || Entity == typeof(RuleSet);
    }

    private sealed record Row(int Index, string Title, string Subtitle);

    private readonly Section[] pages;
    private Section page;
    private int selected = -1;
    private bool switching;
    private Func<object>? read;
    private readonly Scenario initial;
    private readonly Dictionary<string, (int Index, string Filter)> history = [];
    private static readonly string[][] steps =
    [
        ["scenario", "rules"],
        ["field", "links", "districts"],
        ["groups", "models", "gear", "personal", "transfer"],
        ["orders", "goals", "decisions"],
        ["support", "air", "profiles", "supply", "work"]
    ];

    public Editor(Scenario scenario, string section)
    {
        initial = scenario;
        InitializeComponent();
        PreviewKeyDown += EditorShortcuts;
        Views.SelectedIndex = scenario.Groups.Length > 250 ? 1 : 0;
        var rules = scenario.Rules;
        static Section List<T>(string key, string name, string help, T[]? data) where T : class =>
            new(key, name, help, typeof(T), (data ?? []).Cast<object>().ToList());
        pages =
        [
            List<Scenario>("scenario", "Основное", "Для отдельного боя задайте новое название. Если хотите сравнить несколько исходов, оставьте прежнее.", [scenario]),
            List("groups", "Силы", "Состав группы задаётся по шаблонам. У каждого участника свой номер.", scenario.Groups),
            List("models", "Шаблоны", "Для машины укажите вид экипажа, число мест и минимальный состав. Боевые свойства предмета берутся из каталога, если выбран комплект.", rules.Models),
            List("gear", "Оснащение", "Свойства комплекта действуют у всех его носителей. Тип боеприпасов должен совпадать с запасами склада.", rules.Catalogue),
            List("personal", "Личные карточки", "Укажите номер участника и индивидуальные отличия от образца. Пустое поле боезапаса сохраняет стандартный запас.", scenario.Overrides),
            List("transfer", "Переводы", "Для выделения бойца или машины укажите номер и группу назначения. Экипаж следует за машиной.", scenario.Transfers),
            List("field", "Точки", "Длина задаёт путь внутри точки. Шаблон застройки добавляет здания автоматически.", scenario.Points),
            List("links", "Связи", "Конец первой точки соединён с началом второй. Пустой обратный режим повторяет прямой. Можно привязать открытие к завершению работы.", scenario.Links),
            List("districts", "Застройка", "По этому шаблону движок сам расположит дома. Время входа учитывается и на выходе.", rules.Districts),
            List("orders", "Приказы", "Выберите сторону, группу или участника. Движок использует поля приказа, а текст остаётся для ведущего.", scenario.Orders),
            List("goals", "Задачи", "Выберите критерий выполнения задачи.", scenario.Objectives),
            List("support", "Артиллерия", "Серия завершается после последнего залпа. В приказе можно задать ожидание серии по её названию.", scenario.Barrages),
            List("air", "Авиация", "Выберите отдельные группы для экипажа и пассажиров. ПВО учитывается по моделям и личному оснащению.", scenario.Flights),
            List("profiles", "Профили", "Условные игровые параметры события. Шаблон можно назначить серии залпов или воздушному заданию.", rules.Support),
            List("supply", "Склады", "Выдача доступна в указанном месте с момента доставки. Оставьте время равным нулю для начальных запасов.", scenario.Depots),
            List("work", "Работы", "Выберите участника с инженерной службой. Название работы можно использовать в связи и приказе.", scenario.Works),
            List("decisions", "Решения ГМа", "Замените оценку задачи и укажите причину. Изменение отразится в журнале нового расчёта.", scenario.Decisions),
            List<RuleSet>("rules", "Правила", "Кубик и его влияние сохранятся при выборе другого шаблона.", [rules])
        ];
        page = pages.Single(p => p.Key == section);
        OpenPage(page);
    }

    internal event Action<string>? SectionNavigated;
    internal event Action? RecordSelected;
    internal event Action<int>? ModelDesignerRequested;
    internal event Action? RuleStudioRequested;
    internal string SectionKey => page.Key;
    internal int SelectedIndex => selected;

    internal bool NavigateTo(string key)
    {
        if (!Commit()) return false;
        OpenPage(pages.Single(p => p.Key == key));
        return true;
    }

    internal void FocusSide(string side)
    {
        int index=page.Rows.FindIndex(x => x switch {
            Formation g=>g.Side==side, Order o=>o.Target==side, Objective goal=>goal.Side==side, _=>false });
        if (index<0 && page.Key=="orders")
        {
            var groups=Rows<Formation>().Where(g=>g.Side==side).Select(g=>g.Id).ToHashSet();
            index=page.Rows.FindIndex(x=>x is Order o && groups.Contains(o.Target));
        }
        if (index >= 0) SelectRecord(index);
    }

    internal bool SelectRecord(int index)
    {
        if (index < 0 || index >= page.Rows.Count || !Commit()) return false;
        switching = true;
        Filter.Clear();
        switching = false;
        SetInspector(true);
        RefreshRows(index);
        return true;
    }

    internal bool TryRead(out Scenario scenario)
    {
        scenario = initial;
        if (!Commit()) return false;
        scenario = Draft();
        return true;
    }

    private T[] Rows<T>() where T : class => pages.Single(p => p.Entity == typeof(T)).Rows.Cast<T>().ToArray();

    private T[]? Optional<T>(T[]? original) where T : class
    {
        var rows = Rows<T>();
        return original == null && rows.Length == 0 ? null : rows;
    }

    private Scenario Draft()
    {
        var scenario = Rows<Scenario>().Single();
        var rules = Rows<RuleSet>().Single();
        return scenario with
        {
            Rules = rules with
            {
                Models = Rows<Model>(), Catalogue = Optional(rules.Catalogue),
                Support = Optional(rules.Support), Districts = Optional(rules.Districts)
            },
            Groups = Rows<Formation>(), Points = Rows<Point>(), Links = Rows<Link>(),
            Orders = Rows<Order>(), Objectives = Rows<Objective>(), Overrides = Optional(scenario.Overrides),
            Transfers = Optional(scenario.Transfers), Works = Optional(scenario.Works), Flights = Optional(scenario.Flights),
            Barrages = Optional(scenario.Barrages), Depots = Optional(scenario.Depots), Decisions = Optional(scenario.Decisions)
        };
    }

    private void OpenPage(Section next)
    {
        switching = true;
        if (Entries.ItemsSource != null)
            history[page.Key] = (selected, Filter.Text);
        page = next;
        var tabs = steps.Single(s => s.Contains(page.Key));
        if (!Sections.Items.Contains(page))
            Sections.ItemsSource = tabs.Select(key => pages.Single(p => p.Key == key)).ToArray();
        Sections.SelectedItem = page;
        ConfigurePanes();
        ListTitle.Text = page.Title;
        var prior = history.GetValueOrDefault(page.Key, (Index: 0, Filter: ""));
        Filter.Text = prior.Filter;
        Hint.Text = page.Hint;
        switching = false;
        RefreshRows(prior.Index);
    }

    private void RefreshRows(int preferred)
    {
        switching = true;
        string query = Filter.Text.Trim();
        var matches = page.Rows.Select((v, i) => Describe(i, v))
            .Where(x => query.Length == 0 || $"{x.Title} {x.Subtitle}".Contains(query, StringComparison.OrdinalIgnoreCase) ||
                page.Rows[x.Index] is Formation f && ($"{f.Player} {f.Detachment}".Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    f.Units.Any(b => $"{b.Model} {b.Prefix}".Contains(query, StringComparison.OrdinalIgnoreCase)))).ToArray();
        Entries.ItemsSource = matches;
        Entries.SelectedItem = matches.FirstOrDefault(x => x.Index == preferred) ?? matches.FirstOrDefault();
        RowCount.ToolTip = null;
        RowCount.Text = $"Показано {matches.Length} из {page.Rows.Count}";
        RebuildChart();
        switching = false;
        ShowRow();
    }

    private static Row Describe(int i, object value)
    {
        (string title, string info) = value switch
        {
            Formation x => (x.Id, $"{x.Side}  ·  {x.Point}  ·  {x.Units.Sum(b => (long)b.Count)} ед."),
            Model x => (x.Id, $"{Translate(x.Kind)}  ·  {x.Equipment ?? Translate(x.Service)}"),
            Gear x => (x.Id, $"Боеприпасы {x.AmmoType}"),
            PersonalSettings x => (x.Name ?? x.Unit, $"{x.Unit}  ·  {Translate(x.Wound)}"),
            Transfer x => (x.ToGroup, $"{x.AtSeconds} с  ·  {x.Units.Length} ед."),
            Point x => (x.Id, $"{x.Terrain}  ·  {x.Length} м"),
            Link x => ($"{x.From} {(x.OneWay ? "→" : "↔")} {x.To}", Translate(x.Access)),
            District x => (x.Id, $"Зданий {x.Houses}"),
            Order x => (x.Target, $"{Translate(x.Mission)}  ·  {x.AtSeconds} с"),
            Objective x => (x.Id, $"{x.Side}  ·  {Translate(x.Goal)}"),
            Barrage x => (x.Id, $"{x.Point}  ·  {x.Count} залп.  ·  {x.AtSeconds} с"),
            Flight x => (x.Id, $"{x.Point}  ·  {x.Aircraft}"),
            SupportProfile x => (x.Id, $"Интервал {x.IntervalSeconds} с"),
            Depot x => (x.Id, $"{x.Point}  ·  {x.Amount} ед."),
            Work x => (x.Id, $"{x.Engineer}  ·  {x.DurationSeconds} с"),
            Decision x => (x.Objective, Translate(x.Outcome)),
            Scenario x => (x.Id, "Сценарий"),
            _ => ("Правила", "")
        };
        return new(i, string.IsNullOrWhiteSpace(title) ? "Новая запись" : title, info);
    }

    private void ShowRow()
    {
        Fields.Children.Clear();
        NameScope.SetNameScope(Fields, new NameScope());
        Scroll.ScrollToTop();
        var row = Entries.SelectedItem as Row;
        selected = row?.Index ?? -1;
        Actions.IsEnabled = selected >= 0;
        Hint.Text = page.Hint;
        editorName = null;
        Feedback.Visibility = Visibility.Collapsed;
        FormTitle.Text = page.Key switch
        {
            "scenario" => "Название и время боя",
            "rules" => "Правила расчёта",
            _ => row?.Title ?? page.Title
        };
        FormTitle.ToolTip = FormTitle.Text;
        if (row == null)
        {
            read = null;
            bool empty = page.Rows.Count == 0;
            Fields.Children.Add(Label(empty ? "В этом разделе пока нет записей." : "По вашему запросу ничего не найдено."));
            var button = empty ? Small("Добавить запись", () => Insert(false)) : Small("Очистить поиск", Filter.Clear);
            button.HorizontalAlignment = HorizontalAlignment.Left;
            Fields.Children.Add(button.Gap(0,12));
        }
        else read = BuildForm(page.Rows[selected]);
        MarkSelected();
    }

    private bool Commit()
    {
        if (read == null) return true;
        try
        {
            var before = page.Rows[selected];
            var after = read();
            var property = page.Entity.GetProperty("Id");
            if (page.Entity != typeof(Scenario) && property?.GetValue(before) is string oldId &&
                property.GetValue(after) is string newId && oldId != newId)
            {
                if (string.IsNullOrWhiteSpace(newId) || page.Rows.Any(r => Equals(property.GetValue(r), newId)))
                    throw new ArgumentException("Введите уникальное название в этом разделе.");
                UpdateLinks(oldId, newId);
            }
            if (before is Formation f && after is Formation g &&
                (f with { Units = g.Units } != g || !f.Units.SequenceEqual(g.Units)))
                rebuildGroups = true;
            page.Rows[selected] = after;
            Feedback.Visibility = Visibility.Collapsed;
            return true;
        }
        catch (Exception ex) { Error(ex); return false; }
    }

    // Имена образцов и точек служат внешними ключами. Меняем только ссылки
    // соответствующего типа и всегда создаём новые массивы для исходного сценария.
    private void UpdateLinks(string oldId, string newId)
    {
        string Rename(string id) => id == oldId ? newId : id;
        string? Maybe(string? id) => id == null ? null : Rename(id);
        void Change<T>(Func<T,T> change) where T : class
        {
            var rows = pages.Single(p => p.Entity == typeof(T)).Rows;
            for (int i = 0; i < rows.Count; i++) rows[i] = change((T)rows[i]);
        }
        switch (page.Key)
        {
            case "groups":
                Change<Order>(x => x with { Target = Rename(x.Target) });
                Change<Objective>(x => x with { Group = Maybe(x.Group) });
                Change<Transfer>(x => x with { ToGroup = Rename(x.ToGroup) });
                Change<Flight>(x => x with { Crew = Rename(x.Crew), Passengers = Maybe(x.Passengers) });
                break;
            case "models":
                Change<Formation>(x => x with { Units = x.Units.Select(b => b with { Model = Rename(b.Model) }).ToArray() });
                Change<Model>(x => x with { CrewModel = Maybe(x.CrewModel) });
                break;
            case "field":
                Change<Link>(x => x with { From = Rename(x.From), To = Rename(x.To) });
                Change<Formation>(x => x with { Point = Rename(x.Point) });
                Change<Barrage>(x => x with { Point = Rename(x.Point) });
                Change<Flight>(x => x with { Point = Rename(x.Point) });
                Change<Depot>(x => x with { Point = Rename(x.Point) });
                Change<Objective>(x => x with { Points = x.Points?.Select(Rename).ToArray() });
                Change<Order>(x => x with { Route = x.Route?.Select(Rename).ToArray(), Fallback = x.Fallback?.Select(Rename).ToArray() });
                break;
            case "goals": Change<Decision>(x => x with { Objective = Rename(x.Objective) }); break;
            case "districts": Change<Point>(x => x with { District = Maybe(x.District) }); break;
            case "gear":
                Change<Model>(x => x with { Equipment = Maybe(x.Equipment) });
                Change<PersonalSettings>(x => x with { Equipment = Maybe(x.Equipment) });
                break;
            case "profiles":
                Change<Barrage>(x => x with { Profile = Rename(x.Profile) });
                Change<Flight>(x => x with { Profile = Maybe(x.Profile) });
                break;
            case "work":
                Change<Link>(x => x with { Requires = Maybe(x.Requires) });
                goto case "support";
            case "support":
            case "air":
                Change<Order>(x => x with { After = Maybe(x.After) });
                break;
        }
    }

    private void Error(Exception ex)
    {
        SetInspector(true);
        Feedback.Text = ex.GetBaseException().Message;
        Feedback.Visibility = Visibility.Visible;
    }

    private void SectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (switching || Sections.SelectedItem is not Section next) return;
        if (Commit())
        {
            OpenPage(next);
            SectionNavigated?.Invoke(page.Key);
        }
        else { switching = true; Sections.SelectedItem = page; switching = false; }
    }

    private void EntryChanged(object sender, SelectionChangedEventArgs e)
    {
        if (switching || Entries.SelectedItem is not Row row) return;
        var old = Entries.Items.Cast<Row>().FirstOrDefault(x => x.Index == selected);
        if (Commit())
        {
            if (old == null || Describe(old.Index, page.Rows[old.Index]) == old && !rebuildGroups) ShowRow();
            else RefreshRows(row.Index);
            if (page.Key is "models" or "groups") RecordSelected?.Invoke();
        }
        else
        {
            switching = true;
            Entries.SelectedItem = Entries.Items.Cast<Row>().FirstOrDefault(x => x.Index == selected);
            MarkSelected();
            switching = false;
        }
    }

    private void SearchChanged(object sender, TextChangedEventArgs e)
    {
        if (!switching && Commit()) RefreshRows(selected);
    }

    private void AddClicked(object sender, RoutedEventArgs e) => AddRecord();

    private string Prefix()
    {
        var used = Rows<Formation>().SelectMany(g => g.Units).Select(x => x.Prefix).ToHashSet();
        int n = 1;
        while (used.Contains($"U{n}") || formPrefixes.Any(p => p.Text == $"U{n}")) n++;
        return $"U{n}";
    }

    internal bool AddRecord(bool copy = false, string? side = null) => Insert(copy, side);

    private bool Insert(bool copy, string? side = null, Model? template = null)
    {
        if (page.Single || copy && selected < 0 || !Commit()) return false;
        var type = page.Entity;
        var ctor = type.GetConstructors().Single();
        var args = ctor.GetParameters().Select(p =>
        {
            if (copy) return type.GetProperty(p.Name!)!.GetValue(page.Rows[selected]);
            if (p.HasDefaultValue) return p.DefaultValue;
            if (p.ParameterType == typeof(int)) return (object)(p.Name is "AtSeconds" or "Meter" ? 0 : 1);
            if (p.ParameterType.IsArray) return Array.CreateInstance(p.ParameterType.GetElementType()!, 0);
            if (p.ParameterType.IsEnum) return Activator.CreateInstance(p.ParameterType);
            return Suggestions(p.Name!).FirstOrDefault() ?? "";
        }).ToArray();
        if (type.GetProperty("Id") != null)
        {
            var names = page.Rows.Select(x => type.GetProperty("Id")!.GetValue(x) as string).ToHashSet();
            string stem = copy ? $"{args[0]} · копия" : page.Key switch
            {
                "groups" => "Группа", "models" => "Шаблон", "gear" => "Комплект", "field" => "Точка",
                "districts" => "Застройка", "goals" => "Задача", "support" => "Серия", "air" => "Вылет",
                "profiles" => "Профиль", "supply" => "Склад", "work" => "Работа", _ => "Запись"
            };
            int n = 1;
            while (names.Contains($"{stem} {n}")) n++;
            args[0] = $"{stem} {n}";
        }
        object added = ctor.Invoke(args);
        if (!copy)
        {
            added = added switch
            {
                Objective o => o with { Side = side ?? o.Side, Points = Rows<Point>().Take(1).Select(p => p.Id).ToArray() },
                Order o => o with { Target = side ?? o.Target },
                Barrage b => b with { Side = side ?? b.Side },
                Flight f => f with { Side = side ?? f.Side, Crew = "" },
                Depot d => d with { Side = side ?? d.Side },
                _ => added
            };
        }
        if (added is Order order)
        {
            var taken = Rows<Order>().Where(x => x.Target == order.Target).Select(x => x.AtSeconds).ToHashSet();
            int time = order.AtSeconds;
            while (taken.Contains(time)) time = time == int.MaxValue ? 0 : time + 1;
            added = order with { AtSeconds = time };
        }
        if (!copy && added is Formation fresh)
        {
            var sibling = selected >= 0 ? (Formation)page.Rows[selected] : null;
            if (side != null && sibling?.Side != side) sibling = Rows<Formation>().FirstOrDefault(f => f.Side == side);
            added = fresh with
            {
                Side = side ?? sibling?.Side ?? fresh.Side, Point = sibling?.Point ?? fresh.Point,
                Player = sibling?.Player, Detachment = sibling?.Detachment, Meter = sibling?.Meter ?? 0,
                Units = template == null ? [] : [new Batch(Prefix(), template.Id, 1)]
            };
        }
        if (copy && added is Formation g)
        {
            string root = Prefix();
            var existing = Rows<Formation>().SelectMany(x => x.Units).Select(x => x.Prefix).ToHashSet();
            var batches = g.Units.Select((b, i) =>
            {
                string prefix = $"{root}.{i + 1}";
                while (!existing.Add(prefix)) prefix += "a";
                return b with { Prefix = prefix };
            }).ToArray();
            added = g with { Units = batches };
            var source = (Formation)page.Rows[selected];
            var initial = Rows<Order>().FirstOrDefault(o => o.Target == source.Id && o.AtSeconds == 0);
            if (initial != null)
                pages.Single(p => p.Entity == typeof(Order)).Rows.Add(initial with { Target = g.Id });
        }
        page.Rows.Add(added);
        switching = true;
        Filter.Clear();
        switching = false;
        SetInspector(true);
        RefreshRows(page.Rows.Count - 1);
        BeginEdit();
        return true;
    }

    private void DeleteRecord()
    {
        if (selected < 0 || MessageBox.Show(Window.GetWindow(this), $"Удалить «{FormTitle.Text}» из черновика?", "Удаление записи",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        page.Rows.RemoveAt(selected);
        RefreshRows(Math.Min(selected, page.Rows.Count - 1));
    }

    // Проходим те же вкладки и записи, что и при переключении в интерфейсе.
    internal void VerifyForms()
    {
        var current = page;
        if (!NavigateTo("scenario")) throw new InvalidOperationException("Не открылись параметры боя.");
        var minutes = (TextBox)Fields.FindName("Minutes")!;
        var seconds = (TextBox)Fields.FindName("Seconds")!;
        seconds.Text = "60";
        if (NavigateTo("field") || page.Key != "scenario" || Feedback.Visibility != Visibility.Visible || seconds.Text != "60")
            throw new InvalidOperationException("Проверка времени пропустила неверный ввод или потеряла значение.");
        minutes.Text = "12";
        seconds.Text = "34";
        if (!TryRead(out var adjusted) || adjusted.LimitSeconds != 754)
            throw new InvalidOperationException("Ошибка перевода длительности в секунды.");
        minutes.Text = (initial.LimitSeconds / 60).ToString();
        seconds.Text = (initial.LimitSeconds % 60).ToString();
        foreach (var target in pages)
        {
            if (!NavigateTo(target.Key) || !ReferenceEquals(Sections.SelectedItem,target) ||
                Sections.Items.Count != steps.Single(s => s.Contains(target.Key)).Length)
                throw new InvalidOperationException($"Не открылась вкладка «{target.Title}».");
            for (int i = 0; i < target.Rows.Count; i++)
            {
                if (i != selected) Entries.SelectedIndex = i;
                string before = Files.Write(target.Rows[i]);
                if (!Commit() || before != Files.Write(target.Rows[i]))
                    throw new InvalidOperationException($"Форма «{target.Title}», строка {i + 1} изменила исходные данные.");
            }
        }
        VerifyGroupViews();
        if (Files.Write(initial) != Files.Write(Draft()))
            throw new InvalidOperationException("Сценарий изменился при переходе между формами.");
        OpenPage(current);
    }
}
