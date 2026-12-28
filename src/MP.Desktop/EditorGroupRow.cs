using System.Windows.Automation;
using System.Windows.Data;

namespace MP.Desktop;

public sealed partial class Editor
{
    internal event Action<Scenario, Scenario>? GroupRowChanged;

    private void EditGroupRowClicked(object sender, RoutedEventArgs e) => Guard(EditGroupRow);

    // Связанные ячейки меняются одновременно. Так можно перенести группу на
    // более короткий участок, сразу указав допустимую для него отметку.
    private void EditGroupRow()
    {
        if (!TableMode || table == null || selected < 0 || !TryRead(out var before)) return;
        new Battle(before).Step(); // предыдущий снимок должен быть пригоден для отмены
        int index = selected;
        var group = before.Groups[index];
        var column = table.CurrentColumn;
        string? field = (column as DataGridTextColumn)?.Binding is Binding path ? path.Path?.Path : null;
        var owner = Window.GetWindow(this);
        var win = new Window
        {
            Owner = owner, Title = "Изменить строку", WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Width = 394, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            FontFamily = FontFamily, FontSize = FontSize, Background = ColorOf(Paper), Foreground = ColorOf(Ink),
            ShowInTaskbar = false
        };
        var location = Choices(before.Points.Select(p => $"{p.Id}   ·   {p.Length} м"),
            Array.FindIndex(before.Points, p => p.Id == group.Point), double.NaN);
        var meter = Input(group.Meter.ToString(),double.NaN);
        var arrival = Input(group.ArrivalSeconds.ToString(),double.NaN);
        var player = Input(group.Player ?? "",double.NaN);
        var squad = Input(group.Detachment ?? "",double.NaN);
        var error = Label("");
        error.Foreground = ColorOf(Danger);
        AutomationProperties.SetLiveSetting(error, AutomationLiveSetting.Assertive);
        var cancel = Btn("Отмена", () => win.DialogResult = false);
        cancel.IsCancel = true;
        Scenario? result = null;
        var apply = Btn("Сохранить", () =>
        {
            try
            {
                var point = before.Points[location.SelectedIndex];
                if (!int.TryParse(meter.Text,out int offset) || offset < 0 || offset > point.Length)
                {
                    meter.Focus();
                    throw new ArgumentException($"Отметка на участке «{point.Id}» от 0 до {point.Length} м.");
                }
                if (!int.TryParse(arrival.Text,out int time) || time < 0)
                {
                    arrival.Focus();
                    throw new ArgumentException("Введите целое число секунд от нуля.");
                }
                var edit = new GroupEdit(point.Id,offset,time,player.Text,squad.Text);
                var after = edit.Preview(before,[group.Id]);
                GroupRowChanged?.Invoke(before,after);
                result = after;
                win.DialogResult = true;
            }
            catch (Exception ex) { error.Text = ex.GetBaseException().Message; }
        }, true);
        apply.IsDefault = true;
        win.Content = Stack(Widgets.Label(group.Id,18,Ink,true).Gap(0,0,0,10),
            Pair("Участок",location,null), Pair("Отметка, м",meter,null),
            Pair("Прибытие, с",arrival,"От начала боя. 0 — со старта."),
            Pair("Игрок",player,null), Pair("Отряд",squad,null),error.Gap(0,6),
            Split(Label(""),Widgets.Row(cancel,Space(8),apply)).Gap(0,8)).Gap(18,16,18,16);
        win.Loaded += (_,_) =>
        {
            // Относительное смещение от центра окна учитывает масштаб монитора.
            if (table.CurrentItem is GroupLine current && current._index == index &&
                column?.GetCellContent(current) is { IsVisible:true } cell && owner != null)
            {
                var at = cell.TranslatePoint(new System.Windows.Point(0,cell.ActualHeight),owner);
                double dx = Math.Max(0,owner.ActualWidth-win.ActualWidth);
                double dy = Math.Max(0,owner.ActualHeight-win.ActualHeight);
                win.Left += Math.Clamp(at.X,0,dx) - dx/2;
                win.Top += Math.Clamp(at.Y,0,dy) - dy/2;
            }
            FrameworkElement input = field switch
            {
                nameof(GroupLine.Метры) => meter,
                nameof(GroupLine.Прибытие_с) => arrival,
                nameof(GroupLine.Игрок) => player,
                nameof(GroupLine.Отряд) => squad,
                _ => location
            };
            input.Focus();
            if (input is TextBox text) text.SelectAll();
        };
        if (win.ShowDialog() != true || result == null) return;
        RefreshEditedGroup(table,index,result.Groups[index],field);
        RecordSelected?.Invoke();
    }

    private void RefreshEditedGroup(DataGrid grid, int index, Formation edited, string? field)
    {
        var picked = grid.SelectedItems.Cast<GroupLine>().Select(x => x._index).ToHashSet();
        page.Rows[index] = edited;
        RefreshRows(index);
        // Правка могла вывести строку из текущего поиска. В этом случае
        // показываем весь список и возвращаем фокус к изменённой записи.
        if (selected != index)
        {
            switching = true;
            Filter.Clear();
            switching = false;
            RefreshRows(index);
        }
        syncingTable = true;
        try
        {
            var line = grid.Items.Cast<GroupLine>().First(x => x._index == index);
            var col = grid.Columns.FirstOrDefault(c => c.SortMemberPath == field) ?? grid.Columns.FirstOrDefault();
            if (col != null)
            {
                grid.CurrentCell = new DataGridCellInfo(line,col);
                grid.ScrollIntoView(line,col);
            }
            foreach (var other in grid.Items.Cast<GroupLine>())
                if (picked.Contains(other._index) && !grid.SelectedItems.Contains(other)) grid.SelectedItems.Add(other);
            UpdateSelectionCount(grid);
        }
        finally { syncingTable = false; }
    }
}
