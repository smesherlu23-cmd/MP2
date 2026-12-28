using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Data;

namespace MP.Desktop;

internal sealed partial class MainWindow
{
    private void SaveGroupRow(Scenario before, Scenario after)
    {
        data.Change(after, undoBase: before);
        saveState.Text = "Сохранено";
        saveState.Foreground = ColorOf(Muted);
        notice.Text = "Строка изменена. Ctrl+Z отменяет правку.";
    }

    private sealed class GroupChoice(Formation group, HashSet<string> picked, Action refresh)
    {
        public bool _Picked
        {
            get => picked.Contains(group.Id);
            set
            {
                if (value ? picked.Add(group.Id) : picked.Remove(group.Id)) refresh();
            }
        }
        public string Группа => group.Id;
        public string Сторона => group.Side;
        public string Позиция => $"{group.Point} · {group.Meter} м";
        public string Прибытие => Time(group.ArrivalSeconds * 1000L);
        public string Игрок => group.Player ?? "—";
        public string Отряд => group.Detachment ?? "—";
    }

    private void EditGroups()
    {
        // Читаем все вкладки, включая текущую форму, без промежуточной записи в проект.
        if (editor?.SectionKey != "groups" || !editor.TryRead(out var source)) return;
        // История отмены должна содержать только корректные состояния, которые можно открыть снова.
        new Battle(source).Step();
        int selected = editor.SelectedIndex;
        var win = Dialog("Изменить группы");
        win.SizeToContent = SizeToContent.Manual;
        win.ResizeMode = ResizeMode.CanResize;
        win.Width = Math.Min(1060, SystemParameters.WorkArea.Width - 32);
        win.Height = Math.Min(680, SystemParameters.WorkArea.Height - 32);
        win.MinWidth = Math.Min(win.Width, 790);
        win.MinHeight = Math.Min(win.Height, 475);

        var picked = new HashSet<string>(editor.SelectedGroupIds, StringComparer.Ordinal);
        var count = Label("", 14, Ink, true);
        var message = ProjectNote("");
        message.Foreground = ColorOf(Danger);
        AutomationProperties.SetLiveSetting(message, AutomationLiveSetting.Assertive);
        var content = new Border();
        var title = Label("Выберите группы", 20, Ink, true);
        var help = ProjectNote("");
        var cancel = Btn("Отмена", () => win.DialogResult = false);
        cancel.IsCancel = true;
        var edit = new DockPanel();
        var point = Choices(["Оставить как есть", .. source.Points.Select(p => $"{p.Id} · {p.Length} м")], width: double.NaN);
        var meter = Input("", double.NaN);
        var arrival = Input("", double.NaN);
        var player = Input("", double.NaN);
        var detachment = Input("", double.NaN);
        Scenario? candidate = null;
        int changed = 0;
        var apply = Btn("Применить", Apply, true);
        Button next = null!;
        Button back = null!;
        next = Btn("Предпросмотр", Preview, true);
        back = Btn("Назад", SelectGroups);

        void UpdateCount()
        {
            count.Text = $"Выбрано   {picked.Count} из {source.Groups.Length}";
            next.IsEnabled = picked.Count > 0;
            message.Text = "";
        }
        var rows = source.Groups.Select(g => new GroupChoice(g, picked, UpdateCount)).ToArray();
        var list = Table(rows);
        var check = new FrameworkElementFactory(typeof(CheckBox));
        check.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        check.SetBinding(ToggleButton.IsCheckedProperty, new Binding(nameof(GroupChoice._Picked))
            { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        check.SetBinding(AutomationProperties.NameProperty,
            new Binding(nameof(GroupChoice.Группа)) { StringFormat = "Выбрать группу {0}" });
        list.Columns.Add(new DataGridTemplateColumn { Header = "Выбор", Width = 70,
            CellTemplate = new DataTemplate { VisualTree = check } });
        list.FrozenColumnCount = 1;
        var side = Choices(["Все стороны", .. source.Groups.Select(g => g.Side).Distinct()], width: 145);
        var search = Input("", double.NaN);
        AutomationProperties.SetName(search, "Найти группу, игрока, отряд или точку");
        AutomationProperties.SetName(side, "Сторона");
        void Filter()
        {
            string query = search.Text.Trim();
            list.ItemsSource = rows.Where(r => (side.SelectedIndex == 0 || r.Сторона == (string)side.SelectedItem) &&
                $"{r.Группа} {r.Игрок} {r.Отряд} {r.Позиция}".Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        }
        search.TextChanged += (_, _) => Filter();
        side.SelectionChanged += (_, _) => Filter();
        var choose = Btn("Выбрать видимые", () =>
        {
            foreach (GroupChoice row in list.Items) picked.Add(row.Группа);
            list.Items.Refresh();
            UpdateCount();
        });
        var clear = Btn("Снять все", () => { picked.Clear(); list.Items.Refresh(); UpdateCount(); });
        var selection = new DockPanel();
        var top = Stack(Split(Field("Поиск по названию, игроку, отряду или точке", search),
            Field("Сторона", side).Gap(10)), Split(count, Row(choose, Space(6), clear)).Gap(0,10,0,10));
        DockPanel.SetDock(top, Dock.Top);
        selection.Children.Add(top);
        selection.Children.Add(list);

        FrameworkElement Optional(string caption, TextBox input)
        {
            var toggle = new CheckBox { Content = caption };
            input.SetBinding(IsEnabledProperty, new Binding(nameof(CheckBox.IsChecked)) { Source = toggle });
            toggle.Checked += (_, _) => input.Focus();
            AutomationProperties.SetName(input, caption);
            return Stack(toggle, input.Gap(0,6)).Gap(0,13);
        }
        var properties = Stack(Label("Общие изменения", 16, Ink, true),
            Field("Начальная точка", point).Gap(0,12), Optional("Отметка, м", meter),
            Optional("Прибытие, с от начала", arrival), Optional("Игрок", player), Optional("Отряд", detachment),
            ProjectNote("Чтобы убрать игрока или отряд, отметьте поле и оставьте его пустым.").Gap(0,12));
        var settings = PanelOf(Scroll(properties), 14);
        settings.Width = 275;
        DockPanel.SetDock(settings, Dock.Right);
        edit.Children.Add(settings.Gap(16));
        edit.Children.Add(selection);

        void SelectGroups()
        {
            content.Child = edit;
            title.Text = "Выберите группы";
            help.Text = "Неотмеченные поля останутся как есть. Поиск сохраняет выбор скрытых групп.";
            next.Visibility = Visibility.Visible;
            apply.Visibility = back.Visibility = Visibility.Collapsed;
            UpdateCount();
        }

        static int? Number(TextBox input, string name)
        {
            if (!input.IsEnabled) return null;
            if (int.TryParse(input.Text, out int n) && n >= 0) return n;
            input.Focus();
            throw new ArgumentException($"«{name}» должно быть целым числом от нуля.");
        }

        void Preview()
        {
            try
            {
                var changes = new GroupEdit(point.SelectedIndex > 0 ? source.Points[point.SelectedIndex-1].Id : null,
                    Number(meter, "Отметка"), Number(arrival, "Прибытие"),
                    player.IsEnabled ? player.Text : null, detachment.IsEnabled ? detachment.Text : null);
                candidate = changes.Preview(source, picked);
                static string Diff(string? a, string? b) => a == b ? "—" : $"{a ?? "нет"} → {b ?? "нет"}";
                var differences = source.Groups.Zip(candidate.Groups).Where(x => x.First != x.Second).Select(x => new
                {
                    Группа = x.First.Id, Сторона = x.First.Side, Точка = Diff(x.First.Point, x.Second.Point),
                    Отметка_м = Diff(x.First.Meter.ToString(), x.Second.Meter.ToString()),
                    Прибытие_с = Diff(x.First.ArrivalSeconds.ToString(), x.Second.ArrivalSeconds.ToString()),
                    Игрок = Diff(x.First.Player, x.Second.Player), Отряд = Diff(x.First.Detachment, x.Second.Detachment)
                }).ToArray();
                changed = differences.Length;
                title.Text = $"Изменится групп   {changed} из {picked.Count} выбранных";
                help.Text = "Показаны только изменения. Прочерк означает, что значение останется прежним. Отменить сохранённую операцию можно через Ctrl+Z.";
                message.Text = "";
                content.Child = Table(differences);
                next.Visibility = Visibility.Collapsed;
                apply.Visibility = back.Visibility = Visibility.Visible;
            }
            catch (Exception ex) { message.Text = ex.GetBaseException().Message; }
        }

        void Apply()
        {
            if (candidate == null) return;
            try
            {
                data.Change(candidate, undoBase: source);
                win.DialogResult = true;
            }
            catch (Exception ex) { message.Text = ex.GetBaseException().Message; }
        }

        var heading = Stack(title, help.Gap(0,5,0,12));
        var footer = Split(message.Gap(0,0,12), Row(cancel, back.Gap(8), next.Gap(8), apply.Gap(8))).Gap(0,12);
        var panel = new DockPanel();
        DockPanel.SetDock(heading, Dock.Top);
        DockPanel.SetDock(footer, Dock.Bottom);
        panel.Children.Add(heading);
        panel.Children.Add(footer);
        panel.Children.Add(content);
        win.Content = panel.Gap(20,18,20,18);
        SelectGroups();
        if (win.ShowDialog() != true) return;
        ReleaseEditor();
        ShowPage("groups", index: selected);
        notice.Text = $"Изменено групп   {changed}   ·   Ctrl+Z отменяет операцию";
    }
}
