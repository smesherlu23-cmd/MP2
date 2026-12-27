using System.Windows.Controls.Primitives;
using System.Windows.Data;

namespace MP.Desktop;

internal static class Widgets
{
    public const string Ink = "#18283B", Muted = "#61738C", Blue = "#285AD6", Navy = "#13233A",
        Line = "#DEE6F0", Paper = "#F3F6FA", Teal = "#087967", Clay = "#B8552E";

    public static SolidColorBrush ColorOf(string value)
    {
        var b = (SolidColorBrush)new BrushConverter().ConvertFromString(value)!;
        b.Freeze();
        return b;
    }

    public static TextBlock Label(string text, double size = 14, string color = Ink, bool bold = false) => new()
    {
        Text = text, Foreground = ColorOf(color), FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis
    };

    public static TextBlock Icon(string glyph, string color = Muted, int size = 16) =>
        new() { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = size,
            Foreground = ColorOf(color), VerticalAlignment = VerticalAlignment.Center };

    public static StackPanel Stack(params UIElement[] elements)
    {
        var stack = new StackPanel();
        foreach (var e in elements) stack.Children.Add(e);
        return stack;
    }

    public static StackPanel Row(params UIElement[] elements)
    {
        var row = Stack(elements);
        row.Orientation = Orientation.Horizontal;
        row.VerticalAlignment = VerticalAlignment.Center;
        return row;
    }

    public static FrameworkElement Space(double x = 0, double y = 0) => new Border { Width = x, Height = y };

    public static T Gap<T>(this T element, double left = 0, double top = 0, double right = 0, double bottom = 0)
        where T : FrameworkElement
    {
        element.Margin = new Thickness(left, top, right, bottom);
        return element;
    }

    public static Border PanelOf(UIElement child, double padding = 18, string color = "White",
        double radius = 11, string border = Line) => new()
    {
        Background = ColorOf(color), BorderBrush = ColorOf(border), BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(radius), Padding = new Thickness(padding), Child = child
    };

    public static DockPanel Split(UIElement first, UIElement last)
    {
        var p = new DockPanel();
        DockPanel.SetDock(last, Dock.Right);
        p.Children.Add(last);
        p.Children.Add(first);
        return p;
    }

    public static UniformGrid Pair(UIElement first, UIElement second)
    {
        var p = new UniformGrid { Columns = 2 };
        p.Children.Add(first);
        p.Children.Add(second);
        return p;
    }

    public static Button Btn(string title, Action run, bool primary = false, string? glyph = null)
    {
        var color = primary ? "White" : Ink;
        var b = new Button { Content = glyph == null ? title : Row(Icon(glyph, color, 14), Space(9), Label(title, 13, color, true)) };
        if (primary)
        {
            b.Background = b.BorderBrush = ColorOf(Blue);
            b.Foreground = Brushes.White;
        }
        b.Click += (_, _) => Guard(run);
        return b;
    }

    public static void Guard(Action run)
    {
        try { run(); }
        catch (Exception ex) { MessageBox.Show(ex.GetBaseException().Message, "MP · Проверьте данные", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    public static bool Confirm(string text) => MessageBox.Show(text, "MP · Подтверждение",
        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    public static ComboBox Choices(IEnumerable<string> items, int selected = 0, double width = 195)
    {
        var c = new ComboBox { Width = width, Height = 34, VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(9,4,9,4), ItemsSource = items.ToArray(), FontSize = 13 };
        c.SelectedIndex = selected;
        return c;
    }

    public static TextBox Input(string value, double width = 135) => new()
    {
        Text = value, MinHeight = 34, BorderBrush = ColorOf("#CBD7E6"), Width = width,
        Padding = new Thickness(9,5,9,5), VerticalContentAlignment = VerticalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center
    };

    public static StackPanel Field(string title, FrameworkElement element) =>
        Stack(Label(title,12,Muted,true), Space(0,6), element);

    public static DataGrid Table(System.Collections.IEnumerable rows, double height = double.NaN)
    {
        var t = new DataGrid { AutoGenerateColumns = true, IsReadOnly = true, SelectionMode = DataGridSelectionMode.Single,
            SelectionUnit = DataGridSelectionUnit.FullRow, EnableRowVirtualization = true, Height = height,
            CanUserAddRows = false, CanUserDeleteRows = false, ColumnWidth = DataGridLength.SizeToHeader };
        t.AutoGeneratingColumn += (_, a) =>
        {
            if (a.PropertyName.StartsWith('_')) { a.Cancel = true; return; }
            a.Column.Header = a.PropertyName.Replace('_',' ');
            a.Column.Width = DataGridLength.Auto;
            a.Column.MinWidth = 75;
            a.Column.MaxWidth = 370;
            if (a.Column is DataGridTextColumn col)
            {
                var style = new Style(typeof(TextBlock));
                style.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(12,0,12,0)));
                style.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center));
                style.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
                style.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(a.PropertyName)));
                col.ElementStyle = style;
            }
        };
        t.ItemsSource = rows;
        return t;
    }

    public static string Time(long ms) => $"{ms/3600000:00}:{ms/60000%60:00}:{ms/1000%60:00}" +
        (ms % 1000 == 0 ? "" : $".{ms%1000:000}");
}
