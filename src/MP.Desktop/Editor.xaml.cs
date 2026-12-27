using System.Windows.Input;
using Point = MP.Domain.Point;

namespace MP.Desktop;

public sealed partial class Editor : Window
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
    public Scenario Result { get; private set; }

    public Editor(Scenario scenario, string section)
    {
        Result = scenario;
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width - 32);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height - 32);
        ScenarioName.Text = scenario.Id;
        var rules = scenario.Rules;
        static Section List<T>(string key, string name, string help, T[]? data) where T : class =>
            new(key, name, help, typeof(T), (data ?? []).Cast<object>().ToList());
        pages =
        [
            List<Scenario>("scenario", "Сценарий", "Измените название, чтобы создать отдельный бой в статистике.", [scenario]),
            List("groups", "Группы", "Выберите образцы и количество. Копия получит новые номера и начальный приказ группы. Для временной группы оставьте состав пустым.", scenario.Groups),
            List("models", "Бойцы и машины", "Для машины укажите вид экипажа, число мест и минимальный состав. Боевые свойства предмета берутся из каталога, если выбран комплект.", rules.Models),
            List("gear", "Оснащение", "Свойства комплекта действуют у всех его носителей. Тип боеприпасов должен совпадать с запасами склада.", rules.Catalogue),
            List("personal", "Личные карточки", "Укажите номер участника и индивидуальные отличия от образца. Пустое поле боезапаса сохраняет стандартный запас.", scenario.Overrides),
            List("transfer", "Переводы", "Для выделения бойца или машины укажите номер и группу назначения. Экипаж следует за машиной.", scenario.Transfers),
            List("field", "Точки", "Длина задаёт путь внутри точки. Для автоматической застройки выберите шаблон. Оставьте лимит видимости пустым для полного обзора.", scenario.Points),
            List("links", "Связи", "Конец первой точки соединён с началом второй. Пустой обратный режим повторяет прямой. Можно привязать открытие к завершению работы.", scenario.Links),
            List("districts", "Застройка", "По этому шаблону движок сам расположит дома. Время входа учитывается и на выходе.", rules.Districts),
            List("orders", "Приказы", "Укажите сторону, группу или номер участника. Для движения и занятия перечислите точки по порядку, без начальной. Время отсчитывается от старта боя.", scenario.Orders),
            List("goals", "Задачи", "Для захвата выберите ключевые точки. Для удержания нужна одна точка, для прибытия также укажите группу. Сюжетные задачи оценивает ГМ.", scenario.Objectives),
            List("support", "Артиллерия", "Серия завершается после последнего залпа. В приказе можно задать ожидание серии по её названию.", scenario.Barrages),
            List("air", "Авиация", "Выберите отдельные группы для экипажа и пассажиров. ПВО учитывается по моделям и личному оснащению.", scenario.Flights),
            List("profiles", "Поддержка", "Условные игровые параметры события. Шаблон можно назначить серии залпов или воздушному заданию.", rules.Support),
            List("supply", "Склады", "Выдача доступна в указанном месте с момента доставки. Оставьте время равным нулю для начальных запасов.", scenario.Depots),
            List("work", "Работы", "Выберите участника с инженерной службой. Название работы можно использовать в связи и приказе.", scenario.Works),
            List("decisions", "Решения ГМа", "Замените оценку задачи и укажите причину. Изменение отразится в журнале нового расчёта.", scenario.Decisions),
            List<RuleSet>("rules", "Правила", "Влияние кубика меняется с шагом 5%. Поправки к наблюдению задаются в процентных пунктах от −100 до 100.", [rules])
        ];
        page = pages.FirstOrDefault(p => p.Key == section) ?? pages[1];
        switching = true;
        Sections.ItemsSource = pages;
        Sections.SelectedItem = page;
        Sections.ScrollIntoView(page);
        switching = false;
        OpenPage(page);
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
        page = next;
        RecordsColumn.Width = new GridLength(page.Single ? 0 : 277);
        ListTitle.Text = page.Title;
        Filter.Clear();
        Hint.Text = page.Hint;
        switching = false;
        RefreshRows(0);
    }

    private void RefreshRows(int preferred)
    {
        switching = true;
        var matches = page.Rows.Select((v, i) => Describe(i, v))
            .Where(x => (x.Title + " " + x.Subtitle).Contains(Filter.Text.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
        Entries.ItemsSource = matches;
        Entries.SelectedItem = matches.FirstOrDefault(x => x.Index == preferred) ?? matches.FirstOrDefault();
        if (Entries.SelectedItem != null) Entries.ScrollIntoView(Entries.SelectedItem);
        RowCount.Text = $"{matches.Length} / {page.Rows.Count}";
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
        Scroll.ScrollToTop();
        var row = Entries.SelectedItem as Row;
        selected = row?.Index ?? -1;
        DeleteButton.IsEnabled = CopyButton.IsEnabled = selected >= 0;
        FormTitle.Text = page.Single ? page.Title : row?.Title ?? page.Title;
        if (row == null)
        {
            read = null;
            Fields.Children.Add(Label(page.Rows.Count == 0 ? "Нажмите «Добавить», чтобы создать первую запись." : "Подходящих записей нет."));
        }
        else read = BuildForm(page.Rows[selected]);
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
            page.Rows[selected] = after;
            Feedback.Text = "Изменения сохранятся после нажатия «Применить».";
            Feedback.Foreground = Brushes.SlateGray;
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
        Feedback.Text = ex.GetBaseException().Message;
        Feedback.Foreground = Brushes.Firebrick;
    }

    private void SectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (switching || Sections.SelectedItem is not Section next) return;
        if (Commit()) OpenPage(next);
        else { switching = true; Sections.SelectedItem = page; switching = false; }
    }

    private void EntryChanged(object sender, SelectionChangedEventArgs e)
    {
        if (switching || Entries.SelectedItem is not Row row) return;
        if (Commit()) RefreshRows(row.Index);
        else
        {
            switching = true;
            Entries.SelectedItem = Entries.Items.Cast<Row>().FirstOrDefault(x => x.Index == selected);
            switching = false;
        }
    }

    private void SearchChanged(object sender, TextChangedEventArgs e)
    {
        if (!switching && Commit()) RefreshRows(selected);
    }

    private void AddClicked(object sender, RoutedEventArgs e) => Insert(false);
    private void CopyClicked(object sender, RoutedEventArgs e) => Insert(true);

    private string Prefix()
    {
        var used = Rows<Formation>().SelectMany(g => g.Units).Select(x => x.Prefix).ToHashSet();
        int n = 1;
        while (used.Contains($"U{n}") || formPrefixes.Any(p => p.Text == $"U{n}")) n++;
        return $"U{n}";
    }

    private void Insert(bool copy)
    {
        if (!Commit()) return;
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
            string stem = copy ? $"{args[0]} · копия" : "Запись";
            int n = 1;
            while (names.Contains($"{stem} {n}")) n++;
            args[0] = $"{stem} {n}";
        }
        object added = ctor.Invoke(args);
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
        RefreshRows(page.Rows.Count - 1);
    }

    private void DeleteClicked(object sender, RoutedEventArgs e)
    {
        if (selected < 0 || MessageBox.Show(this, $"Удалить «{FormTitle.Text}» из черновика?", "Удаление записи",
            MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        page.Rows.RemoveAt(selected);
        RefreshRows(Math.Min(selected, page.Rows.Count - 1));
    }

    private void SaveClicked(object sender, RoutedEventArgs e)
    {
        if (!Commit()) return;
        try
        {
            var draft = Draft();
            var battle = new Battle(draft);
            battle.Step();
            Result = draft;
            DialogResult = true;
        }
        catch (Exception ex) { Error(ex); }
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.S || Keyboard.Modifiers != ModifierKeys.Control) return;
        SaveClicked(sender, e);
        e.Handled = true;
    }

    // Проверка без показа модального окна. Проходит тот же путь, что и смена
    // раздела мышью. Контролы не должны менять данные без ввода пользователя.
    internal void VerifyForms()
    {
        var current = page;
        foreach (var target in pages)
        {
            OpenPage(target);
            for (int i = 0; i < target.Rows.Count; i++)
            {
                if (i != selected) Entries.SelectedIndex = i;
                string before = Files.Write(target.Rows[i]);
                if (!Commit() || before != Files.Write(target.Rows[i]))
                    throw new InvalidOperationException($"Форма «{target.Title}», строка {i + 1} изменила исходные данные.");
            }
        }
        if (Files.Write(Result) != Files.Write(Draft()))
            throw new InvalidOperationException("Сценарий изменился при переходе между формами.");
        OpenPage(current);
    }
}
