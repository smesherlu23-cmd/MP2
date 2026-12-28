using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace MP.Desktop;

public sealed partial class Editor
{
    private DataGrid? table;
    private GroupGallery? gallery;
    private bool syncingTable;

    // Только индексы исходных строк связывают разные виды. Порядок в таблице
    // зависит от сортировки, список Entries может быть отфильтрован.
    private sealed record GroupLine(string Группа, string Точка, int Метры, int Прибытие_с,
        string Сторона, long Люди, long Машины, string Игрок, string Отряд, string Состав,
        int _index, Model? _portrait, Gear? _gear, string _tint);

    internal string[] SelectedGroupIds => TableMode && table != null
        ? table.SelectedItems.Cast<GroupLine>().Select(x => ((Formation)page.Rows[x._index]).Id).ToArray()
        : [];

    private void OpenDesigner(object sender, RoutedEventArgs e) => Guard(ChooseModel);

    private void ChooseModel()
    {
        if (page.Key == "rules") { RuleStudioRequested?.Invoke(); return; }
        if (selected < 0 || !TryRead(out var draft)) return;
        if (page.Key == "models")
        {
            ModelDesignerRequested?.Invoke(selected);
            return;
        }
        var batches = draft.Groups[selected].Units.Select(b => b.Model).ToHashSet();
        var choices = draft.Rules.Models.Select((model, index) => (model, index))
            .Where(item => batches.Contains(item.model.Id)).ToList();
        if (choices.Count == 0)
        {
            Error(new ArgumentException("Сначала добавьте в состав группы хотя бы один шаблон из каталога."));
            return;
        }
        if (choices.Count == 1) { ModelDesignerRequested?.Invoke(choices[0].index); return; }
        var menu = new ContextMenu { PlacementTarget = DesignerButton.IsVisible ? DesignerButton : Actions, Placement = PlacementMode.Bottom };
        foreach (var (model, index) in choices)
        {
            var entry = new MenuItem { Header = model.Id, InputGestureText = Translate(model.Kind) };
            entry.Click += (_, _) => Guard(() => ModelDesignerRequested?.Invoke(index));
            menu.Items.Add(entry);
        }
        menu.IsOpen = true;
    }

    private void BuildFlatGroups((int Index, Formation Group)[] groups, Dictionary<string, Model> models)
    {
        var gear = Rows<Gear>().ToDictionary(g => g.Id);
        string first = page.Rows.Cast<Formation>().Select(g => g.Side).Min()!;
        var lines = groups.Select(row =>
        {
            var group = row.Group;
            var units = group.Units.Select(batch => (batch.Count, Model: models.GetValueOrDefault(batch.Model))).ToArray();
            long people = units.Sum(u => (long)u.Count * (u.Model is { Kind: Kind.Vehicle } m ? m.CrewCount : 1));
            long vehicles = units.Where(u => u.Model?.Kind == Kind.Vehicle).Sum(u => (long)u.Count);
            // Выбираем самое распространённое изображение, затем наиболее многочисленный шаблон.
            var portrait = units.Where(u => u.Model != null).OrderByDescending(u => u.Model!.Picture != null ||
                u.Model.Equipment is {} id && gear.GetValueOrDefault(id)?.Picture != null)
                .ThenByDescending(u => u.Count).FirstOrDefault().Model;
            var kit = portrait?.Equipment is {} name ? gear.GetValueOrDefault(name) : null;
            return new GroupLine(group.Id, group.Point, group.Meter, group.ArrivalSeconds, group.Side, people, vehicles,
                group.Player ?? "—", group.Detachment ?? "—",
                string.Join(", ",group.Units.Select(b => $"{b.Model} × {b.Count}")),
                row.Index, portrait, kit, group.Side == first ? Blue : Coral);
        }).ToArray();
        if (TableMode)
        {
            if (table == null)
            {
                table = Table(lines);
                table.SelectionMode = DataGridSelectionMode.Extended;
                table.FrozenColumnCount = 1;
                table.ToolTip = "Двойной щелчок или Enter открывает правку строки. Ctrl или Shift выделяют группы для общей правки. Численность включает экипажи.";
                AutomationProperties.SetName(table,"Подразделения по группам");
                table.SelectionChanged += TableSelection;
                table.MouseDoubleClick += (_,e) =>
                {
                    if (e.OriginalSource is DependencyObject origin &&
                        ItemsControl.ContainerFromElement(table,origin) is DataGridRow { Item: GroupLine line } && selected == line._index)
                    {
                        e.Handled = true;
                        Guard(EditGroupRow);
                    }
                };
                table.PreviewMouseRightButtonDown += (_,e) =>
                {
                    if (e.OriginalSource is not DependencyObject origin ||
                        ItemsControl.ContainerFromElement(table,origin) is not DataGridRow { Item: GroupLine line }) return;
                    if (!table.SelectedItems.Contains(line)) table.SelectedItem = line;
                    else SelectSource(line._index);
                    if (selected != line._index) e.Handled = true;
                };
                ForceTableHost.Child = table;
            }
            else
            {
                var sort = table.Items.SortDescriptions.ToArray();
                table.ItemsSource = lines;
                foreach (var descriptor in sort) table.Items.SortDescriptions.Add(descriptor);
            }
        }
        else
        {
            if (gallery == null) ForceCardsHost.Child = gallery = new GroupGallery(this);
            gallery.Reset(lines);
        }
        RowCount.Text = $"Группы  {lines.Length} из {page.Rows.Count}    ·    Участники  {lines.Sum(r => r.Люди+r.Машины):N0}";
        RowCount.ToolTip = RowCount.Text;
    }

    private void SelectSource(int index)
    {
        if (selected != index) Entries.SelectedIndex = IndexOf(index);
    }

    private void TableSelection(object sender, SelectionChangedEventArgs e)
    {
        if (switching || syncingTable || !TableMode || table == null) return;
        var line = e.AddedItems.OfType<GroupLine>().LastOrDefault() ?? table.SelectedItem as GroupLine;
        if (line != null) SelectSource(line._index);
        UpdateSelectionCount(table);
    }

    private void UpdateSelectionCount(DataGrid grid)
    {
        RowCount.Text = grid.SelectedItems.Count > 1 ? $"Выбрано  {grid.SelectedItems.Count}   ·   Изменить группы…" :
            RowCount.ToolTip?.ToString() ?? "";
    }

    private void MarkTableRow()
    {
        if (selected < 0 || table == null) return;
        var line = table.Items.Cast<GroupLine>().FirstOrDefault(x => x._index == selected);
        if (line == null) return;
        syncingTable = true;
        try
        {
            if (!table.SelectedItems.Contains(line)) table.SelectedItem = line;
            table.ScrollIntoView(line);
        }
        finally { syncingTable = false; }
    }

    // Виртуализируем целые ряды. Создание фотографий только у видимых строк
    // удерживает затраты памяти в пределах размера окна и при большом составе.
    private sealed class GroupGallery : ListBox
    {
        private readonly Editor editor;
        private GroupLine[] lines = [];
        private int columns;
        private readonly Dictionary<int, Button> visible = [];
        private int marked = -1;

        internal GroupGallery(Editor editor)
        {
            this.editor = editor;
            AutomationProperties.SetName(this, "Карточки групп");
            ScrollViewer.SetHorizontalScrollBarVisibility(this, ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(this, ScrollBarVisibility.Auto);
            VirtualizingPanel.SetIsVirtualizing(this,true);
            VirtualizingPanel.SetVirtualizationMode(this,VirtualizationMode.Recycling);
            KeyboardNavigation.SetDirectionalNavigation(this,KeyboardNavigationMode.Contained);
            SizeChanged += (_,_) => ArrangeRows();
        }

        internal void Reset(GroupLine[] items)
        {
            lines = items;
            columns = 0;
            ArrangeRows();
        }

        private void ArrangeRows()
        {
            int fit = Math.Max(1, (int)((ActualWidth - SystemParameters.VerticalScrollBarWidth)/182));
            if (fit == columns) return;
            columns = fit;
            ItemsSource = lines.Chunk(columns).ToArray();
            Reveal(editor.selected);
        }

        protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
        {
            base.PrepareContainerForItemOverride(element,item);
            var container = (ListBoxItem)element;
            container.Focusable = false;
            container.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            container.Padding = container.BorderThickness = new Thickness(0);
            container.IsTabStop = false;
            var row = new UniformGrid { Columns = columns };
            foreach (var line in (GroupLine[])item)
            {
                int id = line._index;
                var card = Btn(line.Группа, () => editor.SelectSource(id));
                FrameworkElement artwork = line._portrait is {} model ? UnitArt(model,line._gear,82) :
                    Widgets.Label("Группа без шаблона",12,Muted);
                var frame = new Border { Child = artwork, Height = 86, Background = ColorOf(Paper), CornerRadius = new(7), ClipToBounds = true };
                var arrival = line.Прибытие_с==0 ? "Со старта" : Time(line.Прибытие_с*1000L);
                card.Content = Stack(
                    Split(Widgets.Label(line.Сторона,12,line._tint,true),Widgets.Label(arrival,11,Muted)),
                    frame.Gap(0,7,0,7),
                    Widgets.Label(line.Группа,15,Ink,true),
                    Widgets.Label($"{line.Точка}  ·  {line.Метры:N0} м",12,Muted).Gap(0,2),
                    Widgets.Label($"Люди  {line.Люди:N0}   ·   Машины  {line.Машины:N0}",12).Gap(0,7));
                card.Padding = new Thickness(10);
                card.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                card.ToolTip = $"{line.Группа}   ·   {line.Сторона}\n{line.Состав}\n{line.Игрок}   ·   {line.Отряд}";
                card.Tag = id;
                card.GotKeyboardFocus += (_,_) => editor.SelectSource(id);
                card.PreviewMouseRightButtonDown += (_,e) =>
                {
                    editor.SelectSource(id);
                    if (id!=editor.selected) e.Handled=true;
                };
                card.MouseDoubleClick += (_,_) => { if (id==editor.selected) editor.BeginEdit(); };
                card.PreviewKeyDown += (_,e) =>
                {
                    if (e.Key != Key.Enter) return;
                    editor.SelectSource(id);
                    if (id==editor.selected) editor.BeginEdit();
                    e.Handled=true;
                };
                visible[id] = card;
                Mark(card,id==editor.selected);
                row.Children.Add(card.Gap(3,3,3,3));
            }
            container.Content = row;
        }

        protected override void ClearContainerForItemOverride(DependencyObject element, object item)
        {
            var container=(ListBoxItem)element;
            if (container.Content is UniformGrid row)
                foreach (Button card in row.Children)
                    if (card.Tag is int id && visible.GetValueOrDefault(id)==card) visible.Remove(id);
            container.Content=null;
            base.ClearContainerForItemOverride(element,item);
        }

        private static void Mark(Button card,bool active)
        {
            card.Background = ColorOf(active ? Selected : Surface2);
            card.BorderBrush = ColorOf(active ? Accent : Outline);
            AutomationProperties.SetItemStatus(card,active ? "Выбрано" : "");
        }

        internal void Reveal(int id,bool focus=false)
        {
            if (visible.TryGetValue(marked,out var previous)) Mark(previous,false);
            marked=id;
            int index=Array.FindIndex(lines,x=>x._index==id);
            if (index<0 || columns<1) return;
            ScrollIntoView(Items[index/columns]);
            if (focus) UpdateLayout();
            if (!visible.TryGetValue(id,out var card)) return;
            Mark(card,true);
            if (focus) card.Focus();
        }
    }

    private void VerifyGroupViews()
    {
        if (!NavigateTo("groups") || page.Rows.Count==0) throw new InvalidOperationException("Состав недоступен.");
        int index=page.Rows.Count-1;
        SelectRecord(index);
        Views.SelectedIndex=1;
        if (table?.SelectedItem is not GroupLine line || line._index!=index)
            throw new InvalidOperationException("Не выделена группа в таблице.");
        table.Items.SortDescriptions.Add(new(nameof(GroupLine.Группа),System.ComponentModel.ListSortDirection.Descending));
        if (index>0)
        {
            var second=table.Items.Cast<GroupLine>().First(r=>r._index!=index);
            table.SelectedItems.Add(second);
            if (SelectedGroupIds.Length!=2 || selected!=second._index)
                throw new InvalidOperationException("Сортировка помешала выбору групп.");
            index=second._index;
        }
        var savedSelection=SelectedGroupIds.ToHashSet();
        var original=(Formation)page.Rows[index];
        var adjusted=original with { Player="Тест правки строки" };
        RefreshEditedGroup(table,index,adjusted,nameof(GroupLine.Игрок));
        if (selected!=index || !savedSelection.SetEquals(SelectedGroupIds) || !TryRead(out var draft) ||
            draft.Groups[index].Player!=adjusted.Player || table.Items.SortDescriptions.Count==0)
            throw new InvalidOperationException("Правка строки потеряла значение, сортировку или выделение.");
        RefreshEditedGroup(table,index,original,nameof(GroupLine.Игрок));
        Filter.Text=((Formation)page.Rows[index]).Id;
        Views.SelectedIndex=2;
        if (!CardMode || selected!=index || gallery?.Items.Count<1)
            throw new InvalidOperationException("Выбор потерян на карточках.");
        Views.SelectedIndex=0;
        if (!ChartMode || !blocks.ContainsKey(index) || selected!=index)
            throw new InvalidOperationException("Выбор потерян в дереве.");
        Filter.Clear();
        if (!NavigateTo("models") || !SelectRecord(0)) throw new InvalidOperationException("Шаблоны недоступны.");
        int opened=-1;
        void VerifyDesigner(int model) => opened=model;
        ModelDesignerRequested+=VerifyDesigner;
        try { ChooseModel(); } finally { ModelDesignerRequested-=VerifyDesigner; }
        if (opened!=0) throw new InvalidOperationException("Конструктор не получил выбранный шаблон.");
    }
}
