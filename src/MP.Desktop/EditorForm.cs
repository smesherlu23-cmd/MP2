using System.Reflection;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace MP.Desktop;

public sealed partial class Editor
{
    private readonly List<TextBox> formPrefixes = [];
    private sealed record Choice(string Name, object? Value)
    {
        public override string ToString() => Name;
    }

    private static TextBlock Label(string value) => new()
    {
        Text = value, Foreground = ColorOf("#C9C9CF"),
        FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center
    };

    private static Button Small(string text, Action action)
    {
        var button = new Button { Content = text, Padding = new Thickness(10, 5, 10, 5), MinHeight = 32, Foreground = ColorOf(Blue) };
        button.Click += (_, _) => Guard(action);
        return button;
    }

    private static ComboBox Picker(IEnumerable<string> options, string? value = null)
    {
        var box = new ComboBox
        {
            IsEditable = true, IsTextSearchEnabled = true, MaxDropDownHeight = 275,
            ItemsSource = options.Take(10025).ToArray(), Text = value ?? ""
        };
        return box;
    }

    private static FrameworkElement Pair(string title, FrameworkElement control, string? help)
    {
        var container = new Grid { Margin = new Thickness(0, 4, 0, 4) };
        container.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(132) });
        container.ColumnDefinitions.Add(new ColumnDefinition());
        var caption = Label(title);
        caption.Margin = new Thickness(0, 0, 12, 0);
        if (help != null) caption.ToolTip = control.ToolTip = help;
        container.Children.Add(caption);
        Grid.SetColumn(control, 1);
        container.Children.Add(control);
        System.Windows.Automation.AutomationProperties.SetName(control, title);
        return container;
    }

    private Func<object> BuildForm(object value)
    {
        formPrefixes.Clear();
        if (value is Scenario scenario) return ScenarioForm(scenario);
        Type type = value.GetType();
        var ctor = type.GetConstructors().Single();
        var getters = new Func<object?>[ctor.GetParameters().Length];
        Dictionary<string, FrameworkElement> form = [];
        foreach (var p in ctor.GetParameters().OrderBy(x => x.ParameterType == typeof(Batch[]) ? 3 :
                     x.Name == "Id" ? 0 : x.Name is "Picture" or "Kind" or "Equipment" ? 1 : 2))
        {
            string key = p.Name!;
            object? original = type.GetProperty(key)!.GetValue(value);
            int position = Fields.Children.Count;
            if (key == "Format" || p.ParameterType == typeof(RuleSet) ||
                p.ParameterType.IsArray && p.ParameterType != typeof(string[]) && p.ParameterType != typeof(Batch[]))
                getters[p.Position] = () => original;
            else if (p.ParameterType == typeof(Batch[]))
                getters[p.Position] = BatchRows((Batch[])original!);
            else if (key == "Picture") getters[p.Position] = Picture(original as string);
            else if (p.ParameterType == typeof(string[]))
                getters[p.Position] = ListField(p, original as string[]);
            else getters[p.Position] = Scalar(p, original);
            if (Fields.Children.Count > position)
            {
                var field = (FrameworkElement)Fields.Children[position];
                form[key] = field;
                // Скрытые поля сменившегося действия не должны блокировать переход.
                if (value is Order or Objective or Model)
                {
                    var readVisible = getters[p.Position];
                    getters[p.Position] = () => field.Visibility == Visibility.Collapsed ? original : readVisible();
                }
            }
        }
        if (value is Model)
        {
            var kind = (ComboBox)((Grid)form["Kind"]).Children[1];
            void ShowCrew()
            {
                var mode = kind.SelectedItem is Choice { Value: Kind.Vehicle }
                    ? Visibility.Visible : Visibility.Collapsed;
                foreach (string key in new[] { "CrewModel", "CrewCount", "MinimumCrew" })
                    form[key].Visibility = mode;
            }
            kind.SelectionChanged += (_, _) => ShowCrew();
            ShowCrew();
            if (((Grid)form["Equipment"]).Children[1] is ComboBox gear)
            {
                var summary = Label("");
                Fields.Children.Insert(Fields.Children.IndexOf(form["Equipment"]) + 1, summary);
                void ShowGear()
                {
                    var item = Rows<Gear>().FirstOrDefault(g => g.Id == gear.Text);
                    foreach (string key in new[] { "Chance", "Power", "Spread" })
                        form[key].Visibility = item != null ? Visibility.Collapsed : Visibility.Visible;
                    summary.Visibility = item == null ? Visibility.Collapsed : Visibility.Visible;
                    if (item != null)
                        summary.Text = $"Комплект «{item.Id}»   ·   шанс {item.Chance}%   ·   сила {item.Power}   ·   разброс {item.Spread}";
                }
                gear.AddHandler(TextBox.TextChangedEvent, new TextChangedEventHandler((_, _) => ShowGear()));
                ShowGear();
            }
        }
        OrganizeFields(value, form);
        return () =>
        {
            object row = ctor.Invoke(getters.Select(get => get()).ToArray());
            return row switch
            {
                Model { Kind: Kind.Person } person => person with { CrewModel = null, CrewCount = 0, MinimumCrew = 0 },
                Order { Mission: Mission.Hold or Mission.Reserve } order when order.Route?.Length > 0 || order.Meter != null =>
                    order with { Route = null, Meter = null },
                _ => row
            };
        };
    }

    private Func<object?> Scalar(ParameterInfo parameter, object? original)
    {
        string key = parameter.Name!;
        string title = FieldName(key);
        string? hint = Explain(key);
        Type type = Nullable.GetUnderlyingType(parameter.ParameterType) ?? parameter.ParameterType;
        bool nullable = Nullable.GetUnderlyingType(parameter.ParameterType) != null;
        if (type.IsEnum || nullable && type == typeof(bool) || key is "Dice" or "Influence")
        {
            IEnumerable<object> values = key switch
            {
                "Dice" => [4, 6, 8, 10, 12, 20],
                "Influence" => Enumerable.Range(0, 21).Select(x => (object)(x * 5)),
                _ => type.IsEnum ? Enum.GetValues(type).Cast<object>() : [true, false]
            };
            var choices = values.Select(x => new Choice(key == "Dice" ? $"D{x}" : Translate(x), x)).ToList();
            if (nullable) choices.Insert(0, new Choice(key switch
            {
                "Reverse" => "Как прямой",
                "Officer" => "Как в образце",
                _ => "Не задано"
            }, null));
            var selection = new ComboBox
            {
                ItemsSource = choices, DisplayMemberPath = nameof(Choice.Name),
                SelectedIndex = Math.Max(0, choices.FindIndex(o => Equals(o.Value, original)))
            };
            Fields.Children.Add(Pair(title, selection, hint));
            return () => ((Choice)selection.SelectedItem).Value;
        }
        if (type == typeof(bool))
        {
            var toggle = new CheckBox
            {
                Content = new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap },
                IsChecked = original is true, ToolTip = hint,
                Margin = new Thickness(132, 9, 0, 9), VerticalContentAlignment = VerticalAlignment.Center
            };
            System.Windows.Automation.AutomationProperties.SetName(toggle, title);
            Fields.Children.Add(toggle);
            return () => toggle.IsChecked == true;
        }

        string[] suggestions = type == typeof(string) ? Suggestions(key).Take(10025).ToArray() : [];
        if (suggestions.Length > 0)
        {
            var combo = Picker(suggestions, original as string);
            Fields.Children.Add(Pair(title, combo, hint));
            if (key == "Equipment")
            {
                var preview = new Image { Height = 96, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left };
                var frame = Pair("Фото комплекта", preview, null);
                void Update()
                {
                    var gear = Rows<Gear>().FirstOrDefault(g => g.Id == combo.Text);
                    preview.Source = Decode(gear?.Picture);
                    frame.Visibility = preview.Source == null ? Visibility.Collapsed : Visibility.Visible;
                }
                combo.AddHandler(TextBox.TextChangedEvent, new TextChangedEventHandler((_, _) => Update()));
                Update();
                Fields.Children.Add(frame);
            }
            return () => string.IsNullOrWhiteSpace(combo.Text) && parameter.HasDefaultValue && original is not "" ? null : combo.Text.Trim();
        }

        var edit = new TextBox { Text = original?.ToString() ?? "" };
        if (key is "Id" or "Name") editorName = edit;
        if (key is "Text" or "Reason")
        {
            edit.TextWrapping = TextWrapping.Wrap;
            edit.AcceptsReturn = true;
            edit.MinHeight = 70;
            edit.VerticalContentAlignment = VerticalAlignment.Top;
        }
        Fields.Children.Add(Pair(title, edit, hint));
        return () =>
        {
            var text = edit.Text.Trim();
            if (text.Length == 0 && (nullable || type == typeof(string) && parameter.HasDefaultValue && original is not "")) return null;
            if (type != typeof(int)) return text;
            if (int.TryParse(text, out int number)) return number;
            FocusOn(edit);
            throw new ArgumentException($"Поле «{title}» должно содержать целое число.");
        };
    }

    private Func<object?> ListField(ParameterInfo p, string[]? values)
    {
        string key = p.Name!;
        var panel = new StackPanel();
        var edit = new TextBox
        {
            Text = string.Join(Environment.NewLine, values ?? []), AcceptsReturn = true,
            MinHeight = 58, MaxHeight = 132, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalContentAlignment = VerticalAlignment.Top
        };
        var helper = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
        var picker = Picker(Suggestions(key));
        System.Windows.Automation.AutomationProperties.SetName(picker, FieldName(key) + " · добавить");
        System.Windows.Automation.AutomationProperties.SetName(edit, FieldName(key));
        var button = Small("＋", () =>
        {
            if (string.IsNullOrWhiteSpace(picker.Text)) return;
            edit.Text = (edit.Text.TrimEnd() + Environment.NewLine + picker.Text.Trim()).TrimStart();
            edit.ScrollToEnd();
            picker.Text = "";
        });
        button.Margin = new Thickness(6, 0, 0, 0);
        button.ToolTip = "Добавить в конец списка";
        System.Windows.Automation.AutomationProperties.SetName(button, "Добавить в конец списка");
        DockPanel.SetDock(button, Dock.Right);
        helper.Children.Add(button);
        helper.Children.Add(picker);
        panel.Children.Add(helper);
        panel.Children.Add(edit);
        var note = Label(key == "Route" ? "По одной точке в строке. Пропустите исходную точку." : "По одному значению в строке.");
        note.FontSize = 12;
        note.Margin = new Thickness(0, 4, 0, 0);
        panel.Children.Add(note);
        Fields.Children.Add(Pair(FieldName(key), panel, Explain(key)));
        return () =>
        {
            var items = edit.Text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return items.Length == 0 && values == null && p.HasDefaultValue ? null : items;
        };
    }

    private Func<object?> BatchRows(Batch[] rows)
    {
        var cards = new StackPanel();
        var getters = new List<Func<Batch>>();
        var models = Rows<Model>();
        var total = Widgets.Label("", 12, Muted);
        var title = Split(Widgets.Label("Собственный состав", 14, Ink, true), total).Gap(0,14,0,9);
        Fields.Children.Add(title);

        static Grid LineOf(params FrameworkElement[] controls)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(65) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(87) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(35) });
            for (int i = 0; i < controls.Length; i++)
            {
                var cell = controls[i];
                Grid.SetColumn(cell, i);
                row.Children.Add(cell.Gap(i == 0 ? 0 : 6));
            }
            return row;
        }
        var header = LineOf(Widgets.Label("Шаблон", 12, Muted), Widgets.Label("Кол-во", 12, Muted),
            Widgets.Label("Префикс", 12, Muted));
        header.ToolTip = Explain("Prefix");
        Fields.Children.Add(header);
        Fields.Children.Add(cards);

        void Refresh()
        {
            header.Visibility = getters.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            try
            {
                var batches = getters.Select(g => g()).ToArray();
                var count = batches.Sum(b => (long)b.Count);
                var crew = batches.Sum(b => (long)b.Count * (models.FirstOrDefault(x => x.Id == b.Model)?.CrewCount ?? 0));
                total.Text = crew == 0 ? $"Всего {count:N0}" : $"Всего {count + crew:N0}  ·  экипажи {crew:N0}";
            }
            catch (Exception ex) when (ex is ArgumentException or OverflowException) { total.Text = "Проверьте состав"; }
        }

        void Add(Batch batch)
        {
            var model = Picker(models.Select(x => x.Id), batch.Model);
            var count = new TextBox { Text = batch.Count.ToString(), Padding = new Thickness(6,4,6,4) };
            var prefix = new TextBox { Text = batch.Prefix, Padding = new Thickness(6,4,6,4), ToolTip = Explain("Prefix") };
            formPrefixes.Add(prefix);
            var preview = new Image { Height = 28, Width = 45, Stretch = Stretch.Uniform };
            System.Windows.Automation.AutomationProperties.SetName(model, "Шаблон");
            System.Windows.Automation.AutomationProperties.SetName(count, "Количество");
            System.Windows.Automation.AutomationProperties.SetName(prefix, "Префикс личных номеров");
            Batch Get()
            {
                if (!int.TryParse(count.Text, out int size) || size is < 1 or > 10000)
                    throw new ArgumentException("Укажите количество участников от 1 до 10 000.");
                return new(prefix.Text.Trim(), model.Text.Trim(), size);
            }
            getters.Add(Get);
            var remove = new Button { Content = "×", Padding = new Thickness(0), FontSize = 17,
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), ToolTip = "Убрать из состава" };
            System.Windows.Automation.AutomationProperties.SetName(remove, "Убрать из состава");
            var row = LineOf(model, count, prefix, remove);
            var description = Widgets.Label("", 12, Muted);
            var body = Stack(row, Widgets.Row(preview, description).Gap(2,2));
            remove.Click += (_, _) =>
            {
                cards.Children.Remove(body);
                getters.Remove(Get);
                formPrefixes.Remove(prefix);
                Refresh();
            };
            void NumbersLine()
            {
                string number = prefix.Text.Trim();
                description.Text = int.TryParse(count.Text, out int n) && n > 1
                    ? $"{number}-0001 … {number}-{n:D4}" : $"{number}-0001";
            }
            void DescribeBatch()
            {
                var m = models.FirstOrDefault(x => x.Id == model.Text);
                preview.Source = Decode(m?.Picture);
                preview.Visibility = preview.Source == null ? Visibility.Collapsed : Visibility.Visible;
                preview.Margin = new Thickness(0,0,7,0);
                model.ToolTip = m == null ? "Выберите шаблон из каталога." : $"{m.Id}  ·  {Translate(m.Kind)}";
                NumbersLine();
                Refresh();
            }
            model.AddHandler(TextBox.TextChangedEvent, new TextChangedEventHandler((_, _) => DescribeBatch()));
            count.TextChanged += (_, _) => { NumbersLine(); Refresh(); };
            prefix.TextChanged += (_, _) => NumbersLine();
            cards.Children.Add(body.Gap(0,5,0,1));
            DescribeBatch();
        }
        foreach (var b in rows) Add(b);
        Refresh();
        var more = new Button { Content = "＋  Добавить из каталога…", HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(6,4,6,4), BorderThickness = new Thickness(0), Background = Brushes.Transparent,
            Foreground = ColorOf(Blue), IsEnabled = models.Length != 0 };
        more.Click += (_, _) =>
        {
            var menu = new ContextMenu { PlacementTarget = more,
                Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            foreach (var template in models)
            {
                var item = new MenuItem { Header = template.Id, InputGestureText = Translate(template.Kind) };
                item.Click += (_, _) =>
                {
                    Add(new Batch(Prefix(), template.Id, 1));
                    more.BringIntoView();
                };
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        };
        Fields.Children.Add(more.Gap(0,6));
        if (models.Length == 0) Fields.Children.Add(Label("Сначала создайте шаблон бойца или машины."));
        return () => getters.Select(g => g()).ToArray();
    }

    private Func<object?> Picture(string? value)
    {
        var image = new Image
        {
            Height = 145, Stretch = Stretch.Uniform, Source = Decode(value),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        var note = Label("");
        void State()
        {
            image.Visibility = image.Source == null ? Visibility.Collapsed : Visibility.Visible;
            note.Text = image.Source != null ? "Изображение встроено в сценарий." :
                value == null ? "Поддерживаются PNG и JPEG." : "Нет предпросмотра сохранённого изображения.";
        }
        State();
        var line = new WrapPanel { Margin = new Thickness(0, 8, 0, 8) };
        line.Children.Add(Small("Выбрать фото…", () =>
        {
            var dialog = new OpenFileDialog { Filter = "Изображение|*.png;*.jpg;*.jpeg", Title = "Фото образца" };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
            try
            {
                if (new FileInfo(dialog.FileName).Length > 16 * 1024 * 1024)
                    throw new ArgumentException("Размер исходного фото не должен превышать 16 МБ.");
                using var source = File.OpenRead(dialog.FileName);
                var decoder = BitmapDecoder.Create(source, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                var frame = decoder.Frames[0];
                if ((long)frame.PixelWidth * frame.PixelHeight > 40_000_000)
                    throw new ArgumentException("Выберите изображение до 40 мегапикселей.");
                double scale = Math.Min(1, 960d / Math.Max(frame.PixelWidth, frame.PixelHeight));
                BitmapSource normalized = scale == 1 ? frame : new TransformedBitmap(frame, new ScaleTransform(scale, scale));
                using var buffer = new MemoryStream();
                BitmapEncoder encoder = decoder is PngBitmapDecoder ? new PngBitmapEncoder() : new JpegBitmapEncoder { QualityLevel = 88 };
                encoder.Frames.Add(BitmapFrame.Create(normalized));
                encoder.Save(buffer);
                string mime = encoder is PngBitmapEncoder ? "png" : "jpeg";
                value = $"data:image/{mime};base64,{Convert.ToBase64String(buffer.ToArray())}";
                image.Source = Decode(value);
                State();
            }
            catch (Exception ex) { Error(ex); }
        }));
        var clear = Small("Снять фото", () =>
        {
            image.Source = null;
            value = null;
            State();
        });
        clear.Margin = new Thickness(6, 0, 0, 0);
        line.Children.Add(clear);
        var panel = new StackPanel();
        panel.Children.Add(image);
        panel.Children.Add(line);
        panel.Children.Add(note);
        Fields.Children.Add(Pair("Фотография", panel, null));
        return () => value;
    }

    private static BitmapImage? Decode(string? data)
    {
        if (string.IsNullOrWhiteSpace(data) || data.Length > 24_000_000) return null;
        try
        {
            using var stream = new MemoryStream(Convert.FromBase64String(data[(data.IndexOf(',') + 1)..]));
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.DecodePixelWidth = 280;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is FormatException or IOException or ArgumentException or
            InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }
}
