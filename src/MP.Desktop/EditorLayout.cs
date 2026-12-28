using System.Windows.Automation;
using Point = MP.Domain.Point;

namespace MP.Desktop;

public sealed partial class Editor
{
    private static void FocusOn(TextBox edit)
    {
        for (DependencyObject? parent = edit; parent != null; parent = LogicalTreeHelper.GetParent(parent))
            if (parent is Expander section) section.IsExpanded = true;
        edit.BringIntoView();
        edit.Focus();
        edit.SelectAll();
    }

    private Func<object> ScenarioForm(Scenario scenario)
    {
        var name = new TextBox { Text = scenario.Id, MaxWidth = 490, HorizontalAlignment = HorizontalAlignment.Stretch };
        var minutes = Widgets.Input((scenario.LimitSeconds / 60).ToString(), 92);
        var seconds = Widgets.Input((scenario.LimitSeconds % 60).ToString("00"), 66);
        var seed = Widgets.Input(scenario.Seed.ToString(), 150);
        Fields.RegisterName("Minutes", minutes);
        Fields.RegisterName("Seconds", seconds);
        AutomationProperties.SetName(name, "Название боя");
        AutomationProperties.SetName(minutes, "Минуты");
        AutomationProperties.SetName(seconds, "Секунды");
        AutomationProperties.SetName(seed, "Число для повтора расчёта");

        var duration = Widgets.Row(minutes, Label("мин").Gap(8,0,20), seconds, Label("с").Gap(8));
        var presets = new WrapPanel { Margin = new Thickness(0,10,0,0) };
        foreach (int value in new[] { 15, 30, 60, 120 })
        {
            var preset = Small(value < 60 ? $"{value} мин" : $"{value / 60} ч", () =>
            {
                minutes.Text = value.ToString();
                seconds.Text = "00";
            });
            presets.Children.Add(preset.Gap(0,0,7,5));
        }
        var stop = Widgets.Label("Когда время истечёт, движок зафиксирует текущий результат.", 13, Muted);
        stop.TextWrapping = TextWrapping.Wrap;
        var stack = Widgets.Stack(name, Widgets.Label("Длительность", 14, Ink, true).Gap(0,20,0,9), duration, presets, stop.Gap(0,5));
        stack.Width = 490;
        stack.HorizontalAlignment = HorizontalAlignment.Left;
        Fields.Children.Add(Widgets.Label("Название боя", 14, Ink, true).Gap(0,5,0,9));
        Fields.Children.Add(stack);
        var newSeed = Small("Другое число", () => seed.Text = Random.Shared.Next(1, int.MaxValue).ToString());
        var note = Widgets.Label("При одинаковых условиях и числе расчёт повторится. Смените число для другого варианта событий.", 13, Muted);
        note.TextWrapping = TextWrapping.Wrap;
        Fields.Children.Add(new Expander
        {
            Header = "Повторяемость расчёта",
            Margin = new Thickness(0,20,0,3),
            Content = Widgets.Stack(note.Gap(0,3,0,8), Pair("Начальное число", Widgets.Row(seed, newSeed.Gap(9)), Explain("Seed")))
        });
        return () =>
        {
            if (string.IsNullOrWhiteSpace(name.Text))
            {
                FocusOn(name);
                throw new ArgumentException("Введите название боя.");
            }
            if (!int.TryParse(minutes.Text, out int m) || m < 0 || m > int.MaxValue / 60)
            {
                FocusOn(minutes);
                throw new ArgumentException("Укажите минуты целым неотрицательным числом.");
            }
            if (!int.TryParse(seconds.Text, out int s) || s is < 0 or > 59)
            {
                FocusOn(seconds);
                throw new ArgumentException("Укажите от 0 до 59 секунд. Полные минуты введите в соседнее поле.");
            }
            if (m * 60L + s is 0 or > int.MaxValue)
            {
                FocusOn(minutes);
                throw new ArgumentException("Длительность боя должна составлять от 1 до 2 147 483 647 секунд.");
            }
            if (!int.TryParse(seed.Text, out int number))
            {
                FocusOn(seed);
                throw new ArgumentException("Для повтора расчёта нужно целое число.");
            }
            return scenario with { Id = name.Text.Trim(), LimitSeconds = m * 60 + s, Seed = number };
        };
    }

    // Необязательные поля остаются в форме. Сворачивание раздела не меняет значения.
    private void OrganizeFields(object item, Dictionary<string, FrameworkElement> form)
    {
        void Disclosure(string title, bool opened, params string[] keys)
        {
            var body = new StackPanel();
            foreach (var key in keys)
            {
                var field = form[key];
                Fields.Children.Remove(field);
                body.Children.Add(field);
            }
            Fields.Children.Add(new Expander { Header = title, Content = body, IsExpanded = opened });
        }
        switch (item)
        {
            case RuleSet:
                Disclosure("Погода и наблюдение", false, "Weather", "Light", "Conditions", "Observation", "MovingBonus",
                    "LargeGroup", "VisibleBonus", "WatchBonus", "WatchSeconds");
                Disclosure("Воздушные задания", false, "OnBoardInjuryChance");
                Disclosure("Время действий и работа служб", false, "IntervalSeconds", "ActionSeconds", "ReportSeconds", "ServiceSeconds", "WoundPenalty");
                break;
            case Flight:
                Hint.Text = "Выберите экипаж и при необходимости пассажиров своей стороны. На борту могут быть лишь группы людей, доступные с начала боя.";
                break;
            case Formation group:
                Disclosure("Игрок, отряд и время прибытия", group.ArrivalSeconds != 0, "Player", "Detachment", "ArrivalSeconds", "Meter");
                break;
            case Point point:
                Disclosure("Видимость и контроль тыла", point.RearOf != null || point.VisibleLimit != null, "Visibility", "VisibleLimit", "RearOf");
                break;
            case Model model:
                Disclosure("Дополнительные свойства", model.Service != Service.None || model.Officer || model.AirDefense != 0, "Service", "Officer", "AirDefense");
                break;
            case PersonalSettings settings:
                Disclosure("Состояние и связь", settings.Wound != MP.Domain.Condition.Fit || settings.Offline, "Wound", "Treated", "Offline", "Captor", "Surrendered");
                Disclosure("Состояние машины", settings.Machine != null || settings.Immobilized || settings.Broken, "Machine", "Immobilized", "Broken");
                break;
            case Objective task:
                var kind = (ComboBox)((Grid)form["Goal"]).Children[1];
                var strict = (CheckBox)form["Strict"];
                void GoalFields()
                {
                    if (kind.SelectedItem is not Choice { Value: Goal goal }) return;
                    Hint.Text = goal switch
                    {
                        Goal.Control => "Выберите точки, которые сторона должна контролировать к концу боя.",
                        Goal.Hold => "Выберите одну точку. Удержание считается с начала боя до первой потери контроля.",
                        Goal.Arrive => "Выберите группу и одну точку назначения. Без указанного количества должна прибыть вся группа.",
                        Goal.Preserve => "Выберите группу или оставьте поле пустым для всей стороны. Укажите, сколько участников должны сохранить боеспособность.",
                        _ => "Результат задачи оценит ведущий при разборе итогов."
                    };
                    void Show(string key, bool visible) => form[key].Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                    Show("Points", goal is Goal.Control or Goal.Hold or Goal.Arrive || task.Points?.Length > 0);
                    Show("Group", goal is Goal.Arrive or Goal.Preserve || task.Group != null);
                    Show("Required", goal == Goal.Arrive ? strict.IsChecked != true : goal == Goal.Preserve || task.Required != null);
                    Show("UntilSeconds", goal == Goal.Hold || task.UntilSeconds != null);
                    Show("Strict", goal == Goal.Arrive);
                }
                kind.SelectionChanged += (_, _) => GoalFields();
                strict.Click += (_, _) => GoalFields();
                GoalFields();
                break;
            case Order order:
                Disclosure("Условия начала и прибытия", order.After != null || !order.Delivered || order.Together || order.WaitSeconds != null,
                    "After", "Delivered", "Together", "WaitSeconds");
                Disclosure("Условия отхода", order.Fallback?.Length > 0 || order.BreakBelow != null, "Fallback", "BreakBelow");
                var mission = (ComboBox)((Grid)form["Mission"]).Children[1];
                void Route()
                {
                    bool moves = mission.SelectedItem is Choice { Value: Mission.Move or Mission.Occupy or Mission.Withdraw };
                    form["Route"].Visibility = form["Meter"].Visibility = moves ? Visibility.Visible : Visibility.Collapsed;
                }
                mission.SelectionChanged += (_, _) => Route();
                Route();
                break;
        }
    }
}
