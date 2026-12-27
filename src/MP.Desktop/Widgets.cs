using System.Windows.Controls.Primitives;
using System.Windows.Data;

namespace MP.Desktop;

internal static class Widgets
{
    public const string Ink = "#ECECEE", Muted = "#A8A8AD", Blue = "#85C4FF",
        Line = "#404043", Paper = "#1E1E1F", Teal = "#5BD17C", Clay = "#FFA524",
        Surface = "#2A2A2C", Surface2 = "#313133", Accent = "#E0A94B", AccentInk = "#1C1406",
        Selected = "#394554", Steel = "#8FB8D8";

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

    public static Border PanelOf(UIElement child, double padding = 18, string color = Surface,
        double radius = 10, string border = Line) => new()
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
        var color = primary ? AccentInk : Ink;
        var b = new Button { VerticalAlignment=VerticalAlignment.Center, Content = glyph == null ? title : Row(Icon(glyph, color, 14), Space(9), Label(title, 13, color, true)) };
        System.Windows.Automation.AutomationProperties.SetName(b,title);
        if (primary)
        {
            b.Background = b.BorderBrush = ColorOf(Accent);
            b.Foreground = ColorOf(AccentInk);
        }
        b.Click += (_, _) => Guard(run);
        return b;
    }

    // Сегменты одинаковой высоты. Фокус остаётся на выбранной вкладке при смене данных.
    public static FrameworkElement Segments(string[] items, int selected, Action<int> change)
    {
        var row = Row();
        var buttons = new List<Button>();
        void Mark(int index)
        {
            for (int i = 0; i < buttons.Count; i++)
            {
                var b = buttons[i];
                bool chosen = i == index;
                b.Background = chosen ? ColorOf("#5C5C60") : Brushes.Transparent;
                b.Foreground = ColorOf(chosen ? Ink : Muted);
                b.FontWeight = chosen ? FontWeights.SemiBold : FontWeights.Normal;
                b.Effect = chosen ? Shadow() : null;
                System.Windows.Automation.AutomationProperties.SetItemStatus(b,chosen ? "Выбрано" : "");
            }
        }
        foreach (var (title, i) in items.Select((text,n)=>(text,n)))
        {
            var b = Btn(title, () => { Mark(i); change(i); });
            b.Padding = new Thickness(12,5,12,5);
            b.MinHeight = 28;
            b.BorderThickness = new Thickness(0);
            buttons.Add(b);
            row.Children.Add(b);
        }
        Mark(selected);
        var control = PanelOf(row,3,"#343437",10,"#343437");
        control.BorderThickness = new Thickness(0);
        control.HorizontalAlignment = HorizontalAlignment.Left;
        return control;
    }

    public static System.Windows.Media.Effects.DropShadowEffect Shadow() => new()
    {
        ShadowDepth=1, Direction=270, Opacity=.12, BlurRadius=5, Color=Colors.Black
    };

    public static void Guard(Action run)
    {
        try { run(); }
        catch (Exception ex) { MessageBox.Show(ex.GetBaseException().Message, "MP · Проверьте данные", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    public static bool Confirm(string text) => MessageBox.Show(text, "MP · Подтверждение",
        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    public static ComboBox Choices(IEnumerable<string> items, int selected = 0, double width = 195)
    {
        var c = new ComboBox { Width = width, Height = 30, VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(9,4,9,4), ItemsSource = items.ToArray(), FontSize = 13 };
        c.SelectedIndex = selected;
        return c;
    }

    public static TextBox Input(string value, double width = 135) => new()
    {
        Text = value, MinHeight = 30, Width = width,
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
