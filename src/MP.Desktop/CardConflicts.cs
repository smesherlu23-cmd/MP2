using System.Windows.Data;
using System.Windows.Controls.Primitives;

namespace MP.Desktop;

internal sealed partial class MainWindow
{
    private sealed class ConflictRow(CardConflict card, Action<int> update)
    {
        private bool apply;
        public bool _Apply
        {
            get => apply;
            set
            {
                if (apply == value) return;
                apply = value;
                update(value ? 1 : -1);
            }
        }
        public string Номер => card.Unit;
        public string В_проекте => Describe(card.Existing);
        public string После_замены => Describe(card.Incoming);
        public string Причина => card.Reason;
        public string _Draft => card.Draft is {} d ? $"Личные настройки черновика   ·   {d.Name ?? card.Unit}   ·   " +
            $"боезапас {d.Ammo?.ToString() ?? "по шаблону"}   ·   подготовка {d.Training}" : "";

        private static string Describe(UnitResult? u) => u == null ? "Нет карточки" :
            $"{u.Name ?? u.Model}   ·   {State(u)}   ·   боезапас {u.Ammo}";
    }

    private string[]? ResolveConflicts(ChangePreview preview)
    {
        var win = Dialog("Выбор карточек для переноса");
        win.SizeToContent = SizeToContent.Manual;
        win.ResizeMode = ResizeMode.CanResize;
        win.Width = Math.Min(1040, SystemParameters.WorkArea.Width - 16);
        win.Height = Math.Min(650, SystemParameters.WorkArea.Height - 16);
        win.MinWidth = Math.Min(win.Width, 680);
        win.MinHeight = Math.Min(win.Height, 475);

        var count = Label("", 13, Ink, true);
        var details = ProjectNote("");
        var search = Input("", 190);
        int checkedCount = 0;
        void Update(int delta)
        {
            checkedCount += delta;
            count.Text = $"Заменить   {checkedCount} из {preview.Cards.Length}";
        }
        var rows = preview.Cards.Select(card => new ConflictRow(card, Update)).ToArray();
        Update(0);

        var grid = Table(rows);
        var check = new FrameworkElementFactory(typeof(CheckBox));
        check.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        check.SetBinding(ToggleButton.IsCheckedProperty, new Binding(nameof(ConflictRow._Apply))
            { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        check.SetBinding(System.Windows.Automation.AutomationProperties.NameProperty,
            new Binding(nameof(ConflictRow.Номер)) { StringFormat = "Заменить карточку {0}" });
        grid.Columns.Add(new DataGridTemplateColumn { Header = "Заменить", Width = 94,
            CellTemplate = new DataTemplate { VisualTree = check } });
        grid.FrozenColumnCount = 1;
        grid.SelectionChanged += (_, _) => details.Text = grid.SelectedItem is ConflictRow c
            ? $"{c.Номер}   ·   {c.Причина}\n{c._Draft}" : "";
        grid.SelectedIndex = 0;
        search.TextChanged += (_, _) =>
        {
            string query = search.Text.Trim();
            grid.ItemsSource = rows.Where(c => new[] { c.Номер, c.В_проекте, c.После_замены, c.Причина }
                .Any(value => value.Contains(query, StringComparison.OrdinalIgnoreCase))).ToArray();
            if (grid.Items.Count > 0) grid.SelectedIndex = 0;
        };
        void MarkFiltered(bool value)
        {
            foreach (ConflictRow row in grid.Items) row._Apply = value;
            grid.Items.Refresh();
        }
        var cancel = Btn("Отмена", () => win.DialogResult = false);
        cancel.IsCancel = true;
        var top = Stack(Label($"«{preview.Battle}»   ·   Вариант №{preview.RunId}", 19, Ink, true),
            ProjectNote("Отметьте карточки, которые нужно заменить, даже если участник уже сыграл следующий бой. " +
                "Остальные строки сохранят текущее состояние. Карточки без конфликтов обновятся автоматически. " +
                "Черновик и история боёв сохранятся.").Gap(0, 8),
            Split(Row(Label("Поиск", 13, Muted), Space(9), search, Space(12),
                Btn("Выбрать найденные", () => MarkFiltered(true)), Space(6),
                Btn("Снять отметки", () => MarkFiltered(false))), count).Gap(0, 14, 0, 12));
        var bottom = Stack(details.Gap(0, 10, 0, 12),
            Split(ProjectNote("Перед записью будет создана резервная копия."),
                Row(cancel, Space(8), Btn("К подтверждению", () => win.DialogResult = true, true))));
        var body = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        body.Children.Add(top);
        body.Children.Add(bottom);
        body.Children.Add(grid);
        win.Content = body.Gap(22, 18, 22, 18);
        return win.ShowDialog() == true ? rows.Where(c => c._Apply).Select(c => c.Номер).ToArray() : null;
    }
}
