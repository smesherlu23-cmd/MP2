using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace MP.Desktop;

public sealed partial class Editor
{
    private bool inspectorShown = true;
    private double? inspectorShare;
    private TextBox? editorName;
    private bool ChartMode => page.Key == "groups" && Views.SelectedIndex == 0;
    private bool TableMode => page.Key == "groups" && Views.SelectedIndex == 1;
    private bool CardMode => page.Key == "groups" && Views.SelectedIndex == 2;
    private readonly Dictionary<int, Button> blocks = [];
    private readonly HashSet<(string Side, string? Player, string? Squad)> closedBranches = [];
    private bool rebuildGroups;

    private void ConfigurePanes()
    {
        bool solo = page.Single;
        bool inspector = solo || inspectorShown;
        bool forces = page.Key == "groups";
        Records.Visibility = Properties.Visibility = solo ? Visibility.Collapsed : Visibility.Visible;
        Divider.Visibility = !solo && inspector ? Visibility.Visible : Visibility.Collapsed;
        ViewModes.Visibility = forces ? Visibility.Visible : Visibility.Collapsed;
        FormCard.Visibility = inspector ? Visibility.Visible : Visibility.Collapsed;
        FormCard.VerticalAlignment = solo ? VerticalAlignment.Top : VerticalAlignment.Stretch;
        Properties.Background = ColorOf(inspector ? Selected : Surface2);
        Properties.BorderBrush = ColorOf(inspector ? Outline : Line);
        AutomationProperties.SetItemStatus(Properties, inspector ? "Открыты" : "Скрыты");

        // Ширина задаётся долей рабочей области, чтобы не потерять свойства при уменьшении окна.
        double share = inspectorShare ?? (forces ? .48 : .62);
        RecordsColumn.MinWidth = solo ? 0 : forces ? 310 : 222;
        PropertiesColumn.MinWidth = !solo && inspector ? 378 : 0;
        RecordsColumn.Width = new GridLength(solo ? 0 : 1 - share, GridUnitType.Star);
        PropertiesColumn.Width = new GridLength(inspector ? share : 0, GridUnitType.Star);
        Divider.DragCompleted -= RememberSize;
        Divider.DragCompleted += RememberSize;
    }

    private void RememberSize(object sender, DragCompletedEventArgs args)
    {
        double width = RecordsColumn.ActualWidth + PropertiesColumn.ActualWidth;
        if (width > 0) inspectorShare = PropertiesColumn.ActualWidth / width;
    }

    private void ToggleProperties(object sender, RoutedEventArgs e) => SetInspector(!inspectorShown);

    private void SetInspector(bool visible)
    {
        if (page.Single || inspectorShown == visible) return;
        inspectorShown = visible;
        ConfigurePanes();
        if (!visible) FocusSelected();
    }

    internal void BeginEdit()
    {
        SetInspector(true);
        if (editorName != null) FocusOn(editorName);
        else if (selected >= 0)
        {
            Scroll.ScrollToTop();
            Fields.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }
    }

    private void FocusSelected()
    {
        if (ChartMode && blocks.TryGetValue(selected, out var block))
        {
            block.Focus();
            block.BringIntoView();
        }
        else if (TableMode && table?.SelectedItem is {} itemToFocus)
        {
            table.ScrollIntoView(itemToFocus);
            table.Focus();
            if (table.Columns.Count > 0) table.CurrentCell = new DataGridCellInfo(itemToFocus, table.Columns[0]);
        }
        else if (CardMode) gallery?.Reveal(selected, true);
        else if (Entries.SelectedItem != null)
        {
            Entries.ScrollIntoView(Entries.SelectedItem);
            if (Entries.ItemContainerGenerator.ContainerFromItem(Entries.SelectedItem) is ListBoxItem item) item.Focus();
            else Entries.Focus();
        }
    }

    private void EditorShortcuts(object sender, KeyEventArgs e)
    {
        if (page.Single) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mod = Keyboard.Modifiers;
        if (mod == (ModifierKeys.Control | ModifierKeys.Alt) && key == Key.I)
            SetInspector(!inspectorShown);
        else if (mod == ModifierKeys.Control && key == Key.F)
        {
            Filter.Focus();
            Filter.SelectAll();
        }
        else if (Filter.IsFocused && key == Key.Escape && Filter.Text.Length > 0) Filter.Clear();
        else if (Filter.IsFocused && key is Key.Down or Key.Enter) FocusSelected();
        else if (e.OriginalSource is TextBoxBase or ComboBox || mod.HasFlag(ModifierKeys.Alt)) return;
        else if (mod == ModifierKeys.None && key == Key.Insert) AddRecord();
        else if (selected < 0) return;
        else if (mod == ModifierKeys.Control && key == Key.D) AddRecord(true);
        else if (mod != ModifierKeys.None) return;
        else if (key == Key.Enter && ForceTableHost.IsKeyboardFocusWithin) Guard(EditGroupRow);
        else if (key == Key.F2 || key == Key.Enter && Entries.IsKeyboardFocusWithin) BeginEdit();
        else if (key == Key.Delete && (Entries.IsKeyboardFocusWithin || ChartScroll.IsKeyboardFocusWithin || ForceTableHost.IsKeyboardFocusWithin || ForceCardsHost.IsKeyboardFocusWithin)) DeleteRecord();
        else return;
        e.Handled = true;
    }

    private void EditSelected(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(Entries, source) is ListBoxItem { IsSelected: true })
            BeginEdit();
    }

    private void ChooseForMenu(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source ||
            ItemsControl.ContainerFromElement(Entries, source) is not ListBoxItem { Content: Row row }) return;
        Entries.SelectedItem = row;
        if (row.Index != selected) e.Handled = true;
    }

    private void OpenActions(object sender, RoutedEventArgs e)
    {
        var menu = ActionMenu();
        menu.PlacementTarget = Actions;
        menu.Placement = PlacementMode.Top;
        menu.IsOpen = true;
    }

    private ContextMenu ActionMenu()
    {
        var menu = new ContextMenu();
        void Item(string title, string keys, Action run, bool danger = false)
        {
            var item = new MenuItem { Header = title, InputGestureText = keys };
            if (danger) item.Foreground = ColorOf(Danger);
            item.Click += (_, _) => Guard(run);
            menu.Items.Add(item);
        }

        if (selected >= 0)
        {
            if (TableMode) Item("Изменить строку…", "Enter", EditGroupRow);
            Item(editorName == null ? "Изменить" : "Переименовать", "F2", BeginEdit);
            Item("Дублировать", "Ctrl+D", () => AddRecord(true));
            if (page.Key == "models") Item("Создать силы по шаблону", "", CreateGroup);
            if (page.Key is "models" or "groups") Item("Конструктор шаблона…", "", ChooseModel);
            menu.Items.Add(new Separator());
        }
        Item("Добавить запись", "Insert", () => AddRecord());
        if (selected >= 0) Item("Удалить…", "Del", DeleteRecord, true);
        return menu;
    }

    private void CreateFromTemplate(object sender, RoutedEventArgs e) => Guard(CreateGroup);

    private void CreateGroup()
    {
        if (selected < 0 || !Commit()) return;
        var template = (Model)page.Rows[selected];
        OpenPage(pages.Single(p => p.Key == "groups"));
        SectionNavigated?.Invoke(page.Key);
        Insert(false, template: template);
    }

    private void ViewChanged(object sender, SelectionChangedEventArgs e)
    {
        if (switching || page == null || page.Key != "groups") return;
        if (Commit()) RefreshRows(selected);
        else
        {
            switching = true;
            Views.SelectedItem = e.RemovedItems[0];
            switching = false;
        }
    }

    private void RebuildChart()
    {
        Chart.Children.Clear();
        blocks.Clear();
        rebuildGroups = false;
        ChartScroll.Visibility = ChartMode ? Visibility.Visible : Visibility.Collapsed;
        ForceTableHost.Visibility = TableMode ? Visibility.Visible : Visibility.Collapsed;
        ForceCardsHost.Visibility = CardMode ? Visibility.Visible : Visibility.Collapsed;
        Entries.Visibility = page.Key == "groups" ? Visibility.Collapsed : Visibility.Visible;
        NoGroups.Visibility = Visibility.Collapsed;
        if (!CardMode) gallery?.Reset([]);
        if (!TableMode && table != null) table.ItemsSource = null;
        if (page.Key != "groups") return;

        var groups = Entries.Items.Cast<Row>().Select(row => (row.Index, Group: (Formation)page.Rows[row.Index])).ToArray();
        if (groups.Length == 0)
        {
            if (table != null) table.ItemsSource = null;
            gallery?.Reset([]);
            NoGroups.Text = page.Rows.Count == 0 ? "Сил пока нет" : "Совпадений нет";
            NoGroups.Visibility = Visibility.Visible;
            return;
        }
        var models = Rows<Model>().ToDictionary(m => m.Id);
        if (!ChartMode)
        {
            BuildFlatGroups(groups, models);
            return;
        }
        long Count(Formation group) => group.Units.Sum(b => (long)b.Count * (1L + (models.GetValueOrDefault(b.Model)?.CrewCount ?? 0)));
        var teams = groups.GroupBy(x => x.Group.Side).OrderBy(t => t.Key).ToArray();
        string first = page.Rows.Cast<Formation>().Select(g => g.Side).Min()!;
        Chart.Columns = Math.Min(2, teams.Length);
        int target = (Entries.SelectedItem as Row)?.Index ?? -1;
        foreach (var team in teams)
        {
            string teamColor = team.Key == first ? Blue : Coral;
            var side = new StackPanel().Gap(3,0,3,7);
            Chart.Children.Add(side);
            var teamPanel = Branch(side, (team.Key,null,null), team.Key, team.Sum(x => Count(x.Group)),
                team.Any(x => x.Index == target), teamColor);
            foreach (var player in team.GroupBy(x => x.Group.Player))
            {
                var playerPanel = string.IsNullOrEmpty(player.Key) ? teamPanel :
                    Branch(teamPanel, (team.Key,player.Key,null), player.Key, player.Sum(x => Count(x.Group)),
                        player.Any(x => x.Index == target));
                foreach (var squad in player.GroupBy(x => x.Group.Detachment))
                {
                    var children = string.IsNullOrEmpty(squad.Key) ? playerPanel :
                        Branch(playerPanel, (team.Key,player.Key,squad.Key), squad.Key, squad.Sum(x => Count(x.Group)),
                            squad.Any(x => x.Index == target));
                    foreach (var (index, group) in squad)
                        children.Children.Add(ForceBlock(index, group, Count(group)));
                }
            }
        }
        RowCount.Text = $"Группы  {groups.Length} из {page.Rows.Count}     ·     Участники  {groups.Sum(x => Count(x.Group))}";
        RowCount.ToolTip = RowCount.Text;
    }

    // В движке игрок и отряд — необязательные свойства группы. В дереве пустые уровни пропускаются.
    private StackPanel Branch(StackPanel parent, (string Side, string? Player, string? Squad) key, string name,
        long total, bool reveal, string? color = null)
    {
        if (reveal || Filter.Text.Trim().Length != 0) closedBranches.Remove(key);
        var body = new StackPanel();
        var tree = new Border
        {
            BorderBrush = ColorOf(Outline), BorderThickness = new Thickness(1,0,0,0),
            Margin = new Thickness(6,0,0,0), Padding = new Thickness(5,0,0,0), Child = body
        };
        var arrow = Icon("", Muted, 10);
        var title = Widgets.Label(name, 13, color ?? Ink, true).Gap(5);
        var amount = Widgets.Label(total.ToString("N0"), 12, Muted).Gap(5);
        var line = Split(Split(title, amount), arrow.Gap(8));
        void State()
        {
            bool collapsed = closedBranches.Contains(key);
            arrow.Text = collapsed ? "\uE76C" : "\uE70D";
            tree.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
        }
        var button = Btn(name, () =>
        {
            if (!closedBranches.Add(key)) closedBranches.Remove(key);
            State();
        });
        button.Padding = new Thickness(3,4,7,4);
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.BorderThickness = new Thickness(0);
        button.Background = ColorOf(color == null ? Surface : Surface2);
        button.Content = line;
        button.ToolTip = $"{name} · {total:N0} участников с экипажами";
        State();
        parent.Children.Add(button.Gap(0,0,0,3));
        parent.Children.Add(tree);
        return body;
    }

    private Button ForceBlock(int index, Formation group, long count)
    {
        var block = Btn(group.Id, () => Entries.SelectedIndex = IndexOf(index));
        string stats = $"{count:N0}  ·  {group.Point}";
        var heading = Widgets.Label(group.Id, 13, Ink, true);
        var detail = Widgets.Label(stats, 12, Muted);
        block.Content = Stack(heading, detail.Gap(0,2));
        block.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        block.Padding = new Thickness(8,5,6,5);
        block.ToolTip = $"{group.Id} · {group.Point}\n{string.Join("\n", group.Units.Select(b => $"{b.Model} × {b.Count}"))}";
        block.PreviewMouseRightButtonDown += (_, e) =>
        {
            Entries.SelectedIndex = IndexOf(index);
            if (index != selected) e.Handled = true;
        };
        block.MouseDoubleClick += (_, _) =>
        {
            if (index == selected) BeginEdit();
        };
        block.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter or Key.F2)
            {
                Entries.SelectedIndex = IndexOf(index);
                if (index == selected) BeginEdit();
                e.Handled = true;
            }
        };
        block.GotKeyboardFocus += (_, _) =>
        {
            if (index != selected) Entries.SelectedIndex = IndexOf(index);
        };
        block.Loaded += (_, _) => { if (index == selected) block.BringIntoView(); };
        blocks.Add(index, block);
        return block.Gap(0,0,0,5);
    }

    private int IndexOf(int source) => Entries.Items.IndexOf(Entries.Items.Cast<Row>().First(r => r.Index == source));

    private void MarkSelected()
    {
        FromTemplate.Visibility = page.Key == "models" && selected >= 0 ? Visibility.Visible : Visibility.Collapsed;
        DesignerButton.Visibility = selected >= 0 && (page.Key is "groups" or "models" or "rules") ? Visibility.Visible : Visibility.Collapsed;
        DesignerButton.Content = page.Key switch { "groups" => "Шаблоны группы…", "rules" => "Сравнить и настроить правила…", _ => "Конструктор шаблона" };
        DesignerButton.ToolTip = page.Key=="rules" ? "Сравнить параметры и влияние граней кубика" : "Редактировать шаблон и его оснащение в конструкторе";
        if (page.Single) return;
        var menu = ActionMenu();
        Entries.ContextMenu = menu;
        ChartScroll.ContextMenu = menu;
        ForceTableHost.ContextMenu = ForceCardsHost.ContextMenu = menu;
        if (TableMode) { MarkTableRow(); return; }
        if (CardMode) { gallery?.Reveal(selected); return; }
        if (!ChartMode)
        {
            if (Entries.SelectedItem != null) Entries.ScrollIntoView(Entries.SelectedItem);
            return;
        }
        foreach (var (index, block) in blocks)
        {
            bool active = index == selected;
            block.Background = ColorOf(active ? Selected : Surface2);
            block.BorderBrush = ColorOf(active ? Accent : Outline);
            AutomationProperties.SetItemStatus(block, active ? "Выбрано" : "");
            if (active) block.BringIntoView();
        }
    }
}
