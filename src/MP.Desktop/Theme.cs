using System.ComponentModel;
using System.Windows.Data;

namespace MP.Desktop;

internal static partial class Widgets
{
    public const string Ink = nameof(Ink);
    public const string Muted = nameof(Muted);
    public const string Blue = nameof(Blue);
    public const string Line = nameof(Line);
    public const string Paper = nameof(Paper);
    public const string Teal = nameof(Teal);
    public const string Clay = nameof(Clay);
    public const string Surface = nameof(Surface);
    public const string Surface2 = nameof(Surface2);
    public const string Accent = nameof(Accent);
    public const string AccentInk = nameof(AccentInk);
    public const string Selected = nameof(Selected);
    public const string Steel = nameof(Steel);
    public const string Outline = nameof(Outline);
    public const string Focus = nameof(Focus);
    public const string TrackColor = nameof(TrackColor);
    public const string Highlight = nameof(Highlight);
    public const string Hover = nameof(Hover);
    public const string Coral = nameof(Coral);
    public const string Danger = nameof(Danger);
    public const string Violet = nameof(Violet);
    public const string VioletWash = nameof(VioletWash);
    public const string GreenWash = nameof(GreenWash);
}

// Общие кисти для XAML и элементов, собранных из кода. Привязка не даёт WPF
// заморозить кисти при применении стиля. Смена темы не пересоздаёт редактор.
internal static class Theme
{
    private sealed class Swatch(string night, string day) : INotifyPropertyChanged
    {
        private readonly Color dark = (Color)ColorConverter.ConvertFromString(night);
        private readonly Color light = (Color)ColorConverter.ConvertFromString(day);
        public Color Value => Light ? light : dark;
        public event PropertyChangedEventHandler? PropertyChanged;
        internal void Refresh() => PropertyChanged?.Invoke(this,new(nameof(Value)));
    }

    private static readonly Dictionary<string, Swatch> palette = new()
    {
        [Ink] = new("#F3F4F7", "#1D2026"),
        [Muted] = new("#B1B6C2", "#565D6C"),
        [Blue] = new("#8AC5FF", "#045CBF"),
        [Line] = new("#373A43", "#DCDDE4"),
        [Paper] = new("#17181D", "#F6F6F8"),
        [Teal] = new("#5EDBB3", "#007759"),
        [Clay] = new("#FFC673", "#995300"),
        [Surface] = new("#22242B", "#FFFFFF"),
        [Surface2] = new("#292C34", "#EDEEF2"),
        [Accent] = new("#83C2FF", "#0063D9"),
        [AccentInk] = new("#071F3D", "#FFFFFF"),
        [Selected] = new("#193D64", "#D7E8FC"),
        [Steel] = new("#A1B5D2", "#506582"),
        [Outline] = new("#526077", "#A5ADBA"),
        [Focus] = new("#60BAFF", "#0058BA"),
        [TrackColor] = new("#607893", "#7E95AE"),
        [Highlight] = new("#1865AA", "#06569F"),
        [Hover] = new("#16FFFFFF", "#10005EAD"),
        [Coral] = new("#FFA093", "#B63E31"),
        [Danger] = new("#FF9BA6", "#AB2541"),
        [Violet] = new("#D5B6FF", "#6F3C9C"),
        [VioletWash] = new("#352947", "#F1E9FF"),
        [GreenWash] = new("#163C3A", "#D8F6EF"),
    };
    private static readonly Dictionary<string, SolidColorBrush> brushes = [];
    internal static bool Light { get; private set; }

    internal static void Initialize(ResourceDictionary resources)
    {
        foreach (var (name, swatch) in palette)
        {
            var brush = new SolidColorBrush(swatch.Value);
            BindingOperations.SetBinding(brush, SolidColorBrush.ColorProperty,
                new Binding(nameof(Swatch.Value)) { Source = swatch, Mode = BindingMode.OneWay });
            resources["MP." + name] = brushes[name] = brush;
        }
        resources[SystemColors.ControlTextBrushKey] = Brush(Ink);
        resources[SystemColors.HighlightBrushKey] = Brush(Selected);
        resources[SystemColors.HighlightTextBrushKey] = Brush(Ink);
        resources[SystemColors.InactiveSelectionHighlightBrushKey] = Brush(Selected);
        resources[SystemColors.InactiveSelectionHighlightTextBrushKey] = Brush(Ink);
    }

    internal static SolidColorBrush Brush(string name) => brushes[name];

    internal static void SetLight(bool value)
    {
        Light = value;
        foreach (var swatch in palette.Values) swatch.Refresh();
    }
}
