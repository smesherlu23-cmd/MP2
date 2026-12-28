using System.Windows.Input;
using System.Windows.Controls.Primitives;

namespace MP.Desktop;

internal sealed partial class MainWindow
{
    private static readonly Dictionary<string,string> pauses = new()
    {
        ["Без паузы"] = "", ["Первый контакт"] = "stage-start", ["Смена контроля"] = "control",
        ["Ранение"] = "aid-request", ["Залп"] = "volley", ["Подкрепление"] = "arrival",
        ["Отход"] = "retreat", ["Пленение"] = "captured", ["Разрушение"] = "collapse"
    };

    private bool startReady;
    private ComboBox PauseChoice()
    {
        var c=Choices(pauses.Keys,Array.IndexOf(pauses.Values.ToArray(), data.PauseEvent ?? ""),165);
        c.SelectionChanged += (_,_) => data.PauseEvent = c.SelectedIndex > 0 ? pauses[(string)c.SelectedItem] : null;
        return c;
    }

    private sealed class ReviewPage : DockPanel
    {
        internal required Func<bool> Commit { get; init; }
    }

    private bool CommitReview() => page.Child is not ReviewPage view || view.Commit();

    private FrameworkElement Review()
    {
        var s = data.Draft;
        // На первом шаге движок проверяет в том числе маршруты начальных приказов.
        string? warning = null;
        try { new Battle(s).Step(); }
        catch (Exception ex) { warning = ex.GetBaseException().Message; }

        var name = Input(s.Id, double.NaN);
        name.Background = name.BorderBrush = Brushes.Transparent;
        name.FontSize = 23;
        name.FontWeight = FontWeights.SemiBold;
        name.Padding = new Thickness(5,1,5,1);
        name.ToolTip = "Изменить название. Варианты с одинаковым названием объединяются в статистике.";
        var minutes = Input((s.LimitSeconds / 60).ToString(), 65);
        var seconds = Input((s.LimitSeconds % 60).ToString("00"), 45);
        var weather = Input(s.Rules.Weather.ToString(), double.NaN);
        var light = Input(s.Rules.Light.ToString(), double.NaN);
        weather.ToolTip = light.ToolTip = "Поправка к вероятности обнаружения в процентных пунктах. Допустимо от −100 до +100.";
        var radio = Choices(["У всех","У офицеров"], (int)s.Rules.Radio, double.NaN);
        var pause = PauseChoice();
        pause.Width = double.NaN;
        pause.ToolTip = "При первом таком событии расчёт остановится для решения ведущего.";
        var start = Btn("Начать бой", () => Run(), true, "\uE768");
        start.ToolTip = "Рассчитать бой до события или до конца  ·  Ctrl+Enter";
        var step = Btn("Один шаг", () => Run(true));
        step.ToolTip = "Остановиться после первой отметки времени";
        var save = LinkButton("Сохранить", () => CommitReview());
        var changes = Row();
        var status = Label("",13,Muted);
        status.TextWrapping = TextWrapping.Wrap;
        var hint = s.Orders.Length == 0 ? "Приказы не заданы." :
            s.Objectives.Length == 0 ? "Задачи не заданы. Итог оценит ведущий." : null;

        changes.Children.Add(LinkButton("Отменить", Reset));
        changes.Children.Add(save);
        var layout = new ReviewPage { Commit = Commit };
        NameScope.SetNameScope(layout, new NameScope());
        void Register(FrameworkElement field, string id, string label)
        {
            layout.RegisterName("Review" + id, field);
            System.Windows.Automation.AutomationProperties.SetName(field, label);
        }
        Register(name, "Title", "Название сценария");
        Register(minutes, "Minutes", "Минуты");
        Register(seconds, "Seconds", "Секунды");
        Register(weather, "Weather", "Поправка за погоду");
        Register(light, "Light", "Поправка за свет");
        Register(radio, "Radio", "Рации");
        Register(pause, "Pause", "Автопауза");
        var presets = new ContextMenu { Placement = PlacementMode.Bottom };
        var duration = ReviewLink("Длительность боя  ▾", () => presets.IsOpen = true);
        duration.HorizontalAlignment = HorizontalAlignment.Left;
        duration.Padding = new Thickness(0);
        duration.FontSize = 12;
        duration.ContextMenu = presets;
        duration.ToolTip = "Выбрать готовую длительность";
        presets.PlacementTarget = duration;
        Register(duration, "Duration", "Выбрать готовую длительность");
        foreach (int value in new[] { 15, 30, 60, 120 })
        {
            var item = new MenuItem { Header = Duration(value * 60) };
            item.Click += (_,_) =>
            {
                minutes.Text = value.ToString();
                seconds.Text = "00";
            };
            presets.Items.Add(item);
        }

        Scenario? Read(out string? error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(name.Text))
                error = "Введите название сценария.";
            else if (!int.TryParse(minutes.Text,out int m) || m < 0 || m > int.MaxValue / 60)
                error = "Введите целое число минут от 0 до 35 791 394.";
            else if (!int.TryParse(seconds.Text,out int t) || t is < 0 or > 59)
                error = "Секунды должны быть целым числом от 0 до 59.";
            else if (m * 60L + t is 0 or > int.MaxValue)
                error = "Длительность должна составлять от 1 до 2 147 483 647 секунд.";
            else if (!int.TryParse(weather.Text,out int w) || w is < -100 or > 100)
                error = "Поправка за погоду должна быть целым числом от −100 до +100.";
            else if (!int.TryParse(light.Text,out int l) || l is < -100 or > 100)
                error = "Поправка за свет должна быть целым числом от −100 до +100.";
            else
                return s with
                {
                    Id = name.Text == s.Id ? s.Id : name.Text.Trim(), LimitSeconds = m*60+t,
                    Rules = s.Rules with { Weather = w, Light = l, Radio = (Radio)radio.SelectedIndex }
                };
            return null;
        }

        void Refresh()
        {
            var candidate = Read(out var error);
            startReady = start.IsEnabled = step.IsEnabled = error == null && warning == null;
            changes.Visibility = candidate == s ? Visibility.Collapsed : Visibility.Visible;
            save.IsEnabled = error == null;
            status.Text = error ?? warning ?? (candidate != s ? "Изменения сохранятся при переходе или запуске." : hint ?? "Сценарий проверен");
            status.Foreground = ColorOf(error != null || warning != null || hint != null && candidate == s ? Clay :
                candidate != s ? Muted : Teal);
        }

        bool Commit()
        {
            // Другое действие уже могло открыть новый черновик. Старой форме нельзя его перезаписывать.
            if (!ReferenceEquals(s, data.Draft)) return true;
            var next = Read(out _);
            if (next == null) return false;
            if (next == s) return true;
            try
            {
                new Battle(next).Step();
                data.Change(next);
                s = next;
                warning = null;
                name.Text = s.Id;
                UpdateRail();
                Refresh();
                return true;
            }
            catch (Exception ex)
            {
                status.Text = ex.GetBaseException().Message;
                status.Foreground = ColorOf(Clay);
                return false;
            }
        }

        void Reset()
        {
            name.Text = s.Id;
            minutes.Text = (s.LimitSeconds / 60).ToString();
            seconds.Text = (s.LimitSeconds % 60).ToString("00");
            weather.Text = s.Rules.Weather.ToString();
            light.Text = s.Rules.Light.ToString();
            radio.SelectedIndex = (int)s.Rules.Radio;
            Refresh();
        }

        foreach (var box in new[] { name, minutes, seconds, weather, light })
        {
            box.TextChanged += (_,_) => Refresh();
            box.KeyDown += (_,e) =>
            {
                if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None) { Commit(); e.Handled = true; }
                if (e.Key == Key.Escape) { Reset(); e.Handled = true; }
            };
        }
        radio.SelectionChanged += (_,_) => Refresh();
        Refresh();

        var title = Split(name, Row(Btn("Схема",OpenMapEditor,false,"\uE707"),Space(8),Btn("Сохранить копию",SaveCopy,false,"\uE74E"),Space(8),step,Space(8),start)).Gap(0,0,4,10);
        DockPanel.SetDock(title,Dock.Top);
        layout.Children.Add(title);
        var line = Split(status,changes).Gap(0,6,6,0);
        DockPanel.SetDock(line,Dock.Bottom);
        layout.Children.Add(line);

        var fields = new Grid();
        void AddField(double weight, FrameworkElement part)
        {
            if (fields.Children.Count > 0) part.Margin = new Thickness(14,0,0,0);
            Grid.SetColumn(part,fields.ColumnDefinitions.Count);
            fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(weight,GridUnitType.Star) });
            fields.Children.Add(part);
        }
        AddField(1.48,Stack(duration,Space(0,6),Row(minutes,Label("мин",13,Muted).Gap(5,0,8),seconds,Label("с",13,Muted).Gap(5))));
        AddField(1,Field("Погода, п. п.",weather));
        AddField(1,Field("Свет, п. п.",light));
        AddField(1.28,Field("Рации",radio));
        AddField(1.58,Field("Автопауза",pause));
        var rules = $"Правила   ·   D{s.Rules.Dice}  ±{s.Rules.Influence}%";
        var settings = PanelOf(Stack(
            Split(Split(Label("Обстановка",15,Ink,true), Label(SizeText(s),13,Muted).Gap(0,0,14)),
                Row(ReviewLink("Параметры",() => ShowPage("scenario")),Space(12),ReviewLink(rules,() => ShowPage("rules")))),
            fields.Gap(0,7)),14);
        var sides = s.Groups.Select(g => g.Side).Distinct().Order().ToArray();
        var body = Stack(settings,Space(0,12),ReviewField(s),Space(0,12),
            Pair(ReviewTeam(s,sides[0],Blue).Gap(0,0,6), ReviewTeam(s,sides[1],Coral).Gap(6)),
            Space(0,12),ReviewPlan(s),Space(0,12),ReviewRatio(s,sides));
        layout.Children.Add(Scroll(body.Gap(0,0,6,4)));
        return layout;
    }

    private static string MissionText(Mission m) => m switch
    {
        Mission.Move => "Перейти", Mission.Hold => "Удерживать", Mission.Occupy => "Занять",
        Mission.Withdraw => "Отойти", _ => "Резерв"
    };

    private void ChangeOrder()
    {
        var before = data.Active!;
        int second = (int)(before.TimeMs/1000) + 1;
        if (second > data.Draft.LimitSeconds) throw new InvalidOperationException("Срок истекает до доставки приказа.");
        var ids = data.Draft.Groups.Select(x => x.Side).Distinct().Concat(data.Draft.Groups.Select(g=>g.Id))
            .Concat(before.Inspect().Units.Where(u=>u.Vehicle == null).Select(u=>u.Id));
        var recipient = Choices(ids,0,350);
        recipient.IsEditable = true;
        recipient.IsTextSearchEnabled = true;
        var missions = Enum.GetValues<Mission>();
        var mission = Choices(missions.Select(MissionText),0,350);
        var path = Input("",350);
        var text = Input("",350);
        var win = Dialog("Новый приказ ГМа");
        var save = Btn("Передать приказ",()=>
        {
            var n = new Order(recipient.Text,(Mission)mission.SelectedIndex,
                path.Text.Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries),
                AtSeconds:second,Text:text.Text);
            data.ChangeOrders(data.Draft with { Orders = [..data.Draft.Orders,n] });
            win.DialogResult = true;
        },true);
        win.Content = Stack(Label($"Время доставки   {Time(second*1000L)}",16,Ink,true),
            Field("Сторона, группа или личный номер",recipient).Gap(0,16),
            Field("Задача",mission).Gap(0,12),Field("Следующие точки через запятую",path).Gap(0,12),
            Field("Текст приказа",text).Gap(0,12),save.Gap(0,19)).Gap(22,22,22,22);
        if (win.ShowDialog() == true) ShowPage("report");
    }

    private Window Dialog(string title) => new()
    {
        Title = title, Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner,
        SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize,
        Background = ColorOf(Paper), Foreground = ColorOf(Ink), FontFamily = FontFamily, FontSize = 14
    };
}
