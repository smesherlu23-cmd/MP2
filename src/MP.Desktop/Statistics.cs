using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace MP.Desktop;

internal sealed partial class MainWindow
{
    private FrameworkElement StatisticsPanel(Window win, RunInfo[] runs, BattleStatistics all)
    {
        if (runs.Length == 0)
            return ProjectEmpty("\uE9D2", "Пока нет выбранных боёв",
                "В архиве выберите один вариант каждого боя и нажмите «Только статистика».",
                "К архиву", () => { win.Close(); ShowPage("archive"); });

        var runIds = runs.ToDictionary(r => r.Battle, r => r.Id);
        var teams = all.Entries.Select(e => e.Team).Distinct().ToArray();
        var filters = new UniformGrid { Columns = 4 };
        ComboBox Filter(string title, string any, IEnumerable<string> values)
        {
            var box = Choices([any, .. values.Distinct().Order()], width: double.NaN);
            System.Windows.Automation.AutomationProperties.SetName(box, title);
            filters.Children.Add(Field(title, box).Gap(0,0,10));
            return box;
        }
        var side = Filter("Сторона", "Все стороны", teams.Select(t => t.Side));
        var player = Filter("Игрок", "Все игроки", teams.Select(t => t.Player));
        var detachment = Filter("Отряд", "Все отряды", teams.Select(t => t.Detachment));
        var battle = Filter("Бой", "Все бои", runIds.Keys);
        var boxes = new[] { side, player, detachment, battle };
        static string? Value(ComboBox box) => box.SelectedIndex > 0 ? (string)box.SelectedItem : null;

        var table = new Border();
        var title = Label("", 19, Ink, true);
        var description = ProjectNote("");
        var count = Label("", 13, Muted);
        long? selected = null;
        int tab = 0;
        var view = all;
        var totals = new ParticipationTotals(view.Entries);
        void OpenReport()
        {
            if (selected is not long id) return;
            win.Close();
            OpenVariant(id);
        }
        var open = Btn("Открыть отчёт", OpenReport, true, "\uE8A5");
        DataGrid Reports<T>(T[] items, Func<T, string> getBattle)
        {
            var grid = Table(items);
            void Select()
            {
                selected = grid.SelectedItem is T item ? runIds[getBattle(item)] : null;
                open.IsEnabled = selected != null;
            }
            grid.SelectionChanged += (_, _) => Select();
            grid.MouseDoubleClick += (_, e) =>
            {
                if (e.OriginalSource is DependencyObject origin &&
                    ItemsControl.ContainerFromElement(grid, origin) is DataGridRow) Guard(OpenReport);
            };
            grid.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                Guard(OpenReport);
            };
            if (items.Length > 0) grid.SelectedIndex = 0;
            Select();
            return grid;
        }

        bool resetting = false;
        void Reset()
        {
            resetting = true;
            foreach (var box in boxes) box.SelectedIndex = 0;
            resetting = false;
            Refresh();
        }

        void Refresh()
        {
            if (resetting) return;
            view = all.Filter(Value(side), Value(player), Value(detachment), Value(battle));
            totals = new ParticipationTotals(view.Entries);
            ShowTab();
        }

        static string PositionState(PointResult p) =>
            Translate(p.Control.ToString()) + (p.Owner == null ? "" : $" · {p.Owner}");

        void ShowTab()
        {
            selected = null;
            title.Text = $"Боёв   {totals.Battles:N0}     Участников   {totals.Participants.Unique:N0}     Выбыло   {totals.Unavailable.Cases:N0}";
            count.Text = $"Расход боеприпасов   {totals.Spent:N0}";
            open.Visibility = tab >= 2 ? Visibility.Visible : Visibility.Collapsed;
            open.IsEnabled = false;
            if (view.Entries.Length == 0)
            {
                description.Text = "";
                table.Child = ProjectEmpty("\uE721", "Нет совпадений", "Никто из участников не подходит под эти условия.",
                    "Сбросить фильтры", Reset);
                return;
            }
            switch (tab)
            {
                case 0:
                    description.Text = "Уникальные номера учитываются один раз за все бои. Случаи считаются по боям. Раненый пленный выбыл один раз.";
                    (string Name, Occurrences Value)[] rows = [
                        ("Участие", totals.Participants), ("Выбытие", totals.Unavailable), ("Ранение", totals.Wounded),
                        ("Гибель", totals.Dead), ("Потеря машины", totals.LostVehicles), ("Пленение", totals.Captured),
                        ("Сдача", totals.Surrendered), ("Эвакуация", totals.Evacuated), ("Отход", totals.Withdrawn)
                    ];
                    var summary = Table(rows.Select(r => new
                    {
                        Показатель = r.Name, Уникальных_номеров = r.Value.Unique, Случаев = r.Value.Cases
                    }).ToArray());
                    summary.AutoGeneratedColumns += (_, _) =>
                    {
                        foreach (var col in summary.Columns) col.Width = new DataGridLength(1, DataGridLengthUnitType.Star);
                    };
                    table.Child = summary;
                    break;
                case 1:
                    description.Text = "Участники сгруппированы по отрядам на начало каждого боя. Потери и расход суммируются по выбранным боям.";
                    table.Child = Table(view.Entries.GroupBy(e => e.Team).Select(g =>
                    {
                        var t = new ParticipationTotals(g);
                        return new
                        {
                            Сторона = g.Key.Side, Игрок = g.Key.Player, Отряд = g.Key.Detachment,
                            Боёв = t.Battles, Уникальных = t.Participants.Unique, Участий = t.Participants.Cases,
                            Выбыло = t.Unavailable.Cases, Ранены = t.Wounded.Cases, Погибли = t.Dead.Cases,
                            Плен = t.Captured.Cases, Сдались = t.Surrendered.Cases, Отошли = t.Withdrawn.Cases,
                            Эвакуированы = t.Evacuated.Cases, Потеряно_машин = t.LostVehicles.Cases, Расход = t.Spent
                        };
                    }).ToArray());
                    break;
                case 2:
                    description.Text = "В таблице учтены выбранные участники. Откройте полный отчёт двойным щелчком или клавишей Enter.";
                    table.Child = Reports(view.Entries.GroupBy(e => e.Battle).Select(g =>
                    {
                        var t = new ParticipationTotals(g);
                        return new
                        {
                            Бой = g.Key, Вариант = runIds[g.Key], Участников = t.Participants.Cases,
                            Выбыло = t.Unavailable.Cases, Ранены = t.Wounded.Cases, Погибли = t.Dead.Cases,
                            Плен = t.Captured.Cases, Сдались = t.Surrendered.Cases, Отошли = t.Withdrawn.Cases,
                            Потеряно_машин = t.LostVehicles.Cases, Расход = t.Spent
                        };
                    }).ToArray(), r => r.Бой);
                    break;
                case 3:
                    description.Text = "Общие задачи показаны один раз для всей стороны. Для групповых задач указан исполнитель.";
                    count.Text = $"Задач   {view.Goals.Length:N0}     Выполнено   {view.Goals.Count(g => g.Result.Outcome == Outcome.Success):N0}     Частично   {view.Goals.Count(g => g.Result.Outcome == Outcome.Partial):N0}";
                    table.Child = view.Goals.Length == 0 ? ProjectNote("В выбранных боях нет подходящих задач.") :
                        Reports(view.Goals.Select(g => new
                        {
                            Бой = g.Battle, Сторона = g.Result.Side, Группа = g.Group ?? "Вся сторона",
                            Задача = g.Result.Id, Исход = ResultText(g.Result.Outcome), Прогресс = ProgressText(g.Result)
                        }).ToArray(), r => r.Бой);
                    break;
                case 4:
                    description.Text = "Смена контроля точек из задач захвата и удержания выбранных сторон. Начальная расстановка в число смен не входит.";
                    count.Text = $"Смен контроля   {view.Changes.Length:N0}";
                    table.Child = view.Changes.Length == 0 ? ProjectNote("Контроль ключевых точек не менялся или такие задачи не заданы.") :
                        Reports(view.Changes.Select(c => new
                        {
                            Бой = c.Battle, Время = Time(c.TimeMs), Точка = c.After.Point,
                            Было = PositionState(c.Before), Стало = PositionState(c.After)
                        }).ToArray(), r => r.Бой);
                    break;
            }
        }

        var tabs = Segments(["Сводка", "Отряды", "Бои", "Задачи", "Контроль"], tab, i => { tab = i; ShowTab(); });
        var header = Stack(Split(title, Btn("Сбросить фильтры", Reset)), filters.Gap(0,14,0,16), tabs, description.Gap(0,10,0,10));
        var footer = Split(count, open).Gap(0,12);
        var body = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(footer, Dock.Bottom);
        body.Children.Add(header);
        body.Children.Add(footer);
        body.Children.Add(table);
        foreach (var box in boxes) box.SelectionChanged += (_, _) => Refresh();
        ShowTab();
        return body;
    }
}
