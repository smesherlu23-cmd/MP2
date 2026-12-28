using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Condition = MP.Domain.Condition;

namespace MP.Desktop;

internal sealed partial class MainWindow
{
    private int reportTab, lastReportTable;
    private string reportSearch = "", journalSearch = "";
    private string? reportGroup;
    private ReportItem? reportSelection, journalScope;

    private void ResetReportFilters()
    {
        LeaveReplayView("archive");
        if (data.Active!=null && current=="report")
        {
            // Сохраняем выбранный раздел и фильтры при одном или нескольких шагах.
            inspectorSelection=null;
            return;
        }
        boardPoint = null;
        reportTab = data.Active == null ? -1 : InitialView;
        lastReportTable = 0;
        ResetInspectorFilters();
        reportSearch = journalSearch = "";
        reportGroup = null;
        reportSelection = journalScope = null;
    }

    private void SelectReportView(int index, string query = "", bool groupOnly=false)
    {
        reportTab = index;
        reportSearch = query;
        reportGroup = groupOnly ? query : null;
        reportSelection = journalScope = null;
        journalSearch = "";
        ShowPage("report");
    }

    private void ViewEvents(ReportItem? item = null)
    {
        journalScope = item;
        journalSearch = item?.Key ?? "";
        ShowPage("journal");
    }

    private static string ResultText(Outcome outcome) => outcome switch
    {
        Outcome.Success => "Выполнена", Outcome.Partial => "Частично",
        Outcome.Failure => "Не выполнена", _ => "Решает ГМ"
    };

    private static string VehicleState(Machine? state) => state switch
    {
        Machine.Disabled => "Недоступна", Machine.Lost => "Потеряна",
        Machine.Damaged => "Повреждена", Machine.Intact => "Исправна", _ => "—"
    };

    private static string State(UnitResult u) => u.Kind == Kind.Person ? u.Wound switch
    {
        Condition.Light => "Лёгкое ранение", Condition.Medium => "Среднее ранение", Condition.Heavy => "Погиб",
        _ => "В норме"
    } : VehicleState(u.Machine);

    private static string LocationText(Position? p) => p == null ? "—" :
        $"{p.Point} · {p.Meter:0.###} м" + (p.House == null ? "" : $" · {p.House}");

    private static string ProgressText(GoalResult g) => g.Goal switch
    {
        Goal.Hold => $"{Time(g.Actual * 1000L)} из {Time(g.Required * 1000L)}",
        Goal.Control => $"Точки   {g.Actual} из {g.Required}",
        Goal.Narrative => "Оценка ведущего",
        _ => $"Участники   {g.Actual} из {g.Required}"
    };

    private static TextBlock ReportLabel(string text, int size = 13, string color = Muted, bool bold = false)
    {
        var label = Label(text, size, color, bold);
        label.ToolTip = text;
        return label;
    }

    private static string EndText(BattleReport report) => string.Join(", ",report.Reasons.Select(r => r switch {
        EndReason.SideOut => "Выбытие стороны", EndReason.ObjectivesFinal => "Задачи определены",
        EndReason.GameMaster => "Остановлен ведущим", _ => "Лимит времени" }));

    private void CopyReport(BattleReport report)
    {
        var lines = new List<string> { $"{report.Battle} · {Time(report.TimeMs)} · {(IsReplay ? "Повтор" : data.Active != null ? "Пауза" : EndText(report))}" };
        foreach (var side in report.Sides)
        {
            lines.Add("");
            lines.Add(side.Side);
            foreach (var (title,read) in Metrics) lines.Add($"{title} — {read(side):N0}");
            foreach (var goal in report.Objectives.Where(g=>g.Side==side.Side))
                lines.Add($"{goal.Id} — {ProgressText(goal)} · {(IsRunningReport ? "В процессе" : ResultText(goal.Outcome))}");
        }
        lines.Add("");
        lines.Add("Положение к моменту отчёта");
        foreach (var point in report.Points)
            lines.Add($"{point.Point} — {Translate(point.Control.ToString())}" + (point.Owner == null ? "" : $" · {point.Owner}"));
        Clipboard.SetText(string.Join(Environment.NewLine,lines));
        notice.Text = "Сводка для ГМа скопирована. Она содержит данные обеих сторон.";
    }

    private FrameworkElement ReportHeading(BattleReport report, Button journal)
    {
        var actions = Row();
        Button Add(string name, Action action, string tip, bool primary=false, string? icon=null)
        {
            var button = Btn(name, action, primary, icon);
            button.ToolTip = tip;
            button.Padding = new Thickness(10,5,10,5);
            actions.Children.Add(button.Gap(5));
            return button;
        }
        var options = new ContextMenu { Placement = PlacementMode.Bottom, MinWidth = 210 };
        void Option(string name, Action action, bool enabled=true)
        {
            var item = new MenuItem { Header=name, IsEnabled=enabled, Padding=new Thickness(10,6,12,6) };
            item.Click += (_,_)=>Guard(action);
            options.Items.Add(item);
        }

        string status;
        FrameworkElement? optional = null;
        Button? compactCopy = null;
        if (IsReplay)
        {
            status=$"Повтор   ·   Вариант №{data.RunId}   ·   Только просмотр";
            Add("К итогам",FinishReplay,"Выйти из просмотра и открыть сохранённый результат",false,"\uE72B");
            Option("Скопировать сводку этого момента",()=>CopyReport(CurrentReport!));
        }
        else if (data.Active != null)
        {
            status = $"На паузе   ·   {Time(report.TimeMs)} из {Time(data.Draft.LimitSeconds * 1000L)}";
            var auto = PauseChoice();
            auto.ToolTip = "На каком событии остановить расчёт";
            auto.Width = 151;
            auto.Height = auto.MinHeight = 29;
            Add("Шаг",()=>Run(true),"Перейти к следующей отметке игрового времени",true,"\uE768");
            var until = Add("До события",()=>Run(),"Продолжить до выбранного события или конца боя");
            until.IsEnabled = data.PauseEvent!=null;
            ToolTipService.SetShowOnDisabled(until,true);
            until.ToolTip="Выберите событие в списке автопаузы, чтобы перейти к нему";
            auto.SelectionChanged += (_,_) => until.IsEnabled = auto.SelectedIndex > 0;
            Add("5 шагов",()=>Run(steps:5),"Рассчитать пять шагов",false,"\uE101");
            Add("До конца",()=>{ auto.SelectedIndex=0; Run(); },"Отключить автопаузу и продолжить расчёт");
            Add("Приказ ГМа",ChangeOrder,"Передать новый приказ");
            Option("Сохранить проект с паузой…",()=>{ data.KeepPause(); Backup(); });
            Option("Отменить расчёт…",()=>
            {
                if (!Confirm("Удалить паузу и вернуться к сценарию? Черновик останется. Результат в архив не попадёт.")) return;
                data.CancelBattle();
                ResetReportFilters();
                ShowPage("review");
            });
            Option("Завершить бой сейчас…",()=>
            {
                if (Confirm($"Завершить бой на отметке {Time(report.TimeMs)} и сохранить результат в архив?"))
                    Run(stop:true);
            });
            optional = Row(Label("Автопауза",13,Muted),auto.Gap(8));
        }
        else
        {
            long id = data.RunId!.Value;
            using var db = data.Store.OpenArchive();
            bool chosen = db.List().Any(x=>x.Id==id && x.Selected);
            status = $"Вариант №{id}   ·   {Time(report.TimeMs)}   ·   {EndText(report)}" + (chosen ? "   ·   В статистике" : "");
            Add("Повтор",()=>OpenReplay(),"Просмотреть сохранённый бой с перемоткой",false,"\uE768");
            Option("Сравнить варианты…",()=>CompareVariants(id));
            Option("Переиграть с новыми бросками",()=>
            {
                if (!ReplaceDraft(data.Source with { Seed = Random.Shared.Next(), Decisions = null })) return;
                ResetReportFilters();
                reportTab=0;
                Run();
            });
            compactCopy=Add("Скопировать отчёт",()=>CopyReport(report),"Скопировать сводку ГМа по обеим сторонам");
            Option("Скопировать отчёт",()=>CopyReport(report));
            var copyMenu=(MenuItem)options.Items[options.Items.Count-1];
            options.Opened+=(_,_)=>copyMenu.Visibility=compactCopy.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;
            if (!chosen) Add("Только статистика",()=>ChooseVariant(id,false),"Выбрать вариант без изменения карточек");
            Add("Статистика и карточки",()=>ChooseVariant(id,true),"Учесть в статистике и перенести в карточки после подтверждения",true);
            Option("Изменить оценку задачи…",DecisionDialog,report.Objectives.Length>0);
            Option("Сохранить отчёт с журналом…",Export);
            Option("Варианты боя",()=>ShowPage("archive"));
        }
        if (data.Active!=null) Option("Скопировать отчёт",()=>CopyReport(report));
        Option("Вид экрана боя…",BoardOptions);
        Option("Открыть полный журнал",()=>ViewEvents());
        var more = Add("⋯",()=>options.IsOpen=true,"Другие действия");
        options.PlacementTarget = more;
        more.ContextMenu = options;
        actions.Children.Add(journal.Gap(6));
        var title = ReportLabel(report.Battle,21,Ink,true);
        title.MinWidth=0;
        if (data.Active!=null)
        {
            var reason=report.Journal.LastOrDefault(e=>e.TimeMs==report.TimeMs && e.Event==data.PauseEvent);
            if (reason!=null) status+=$"   ·   {Translate(reason.Event)}  {reason.Point}";
            status+="   ·   Пауза сохранена";
        }
        var meta = ReportLabel(status);
        var top = Split(title,actions);
        if (compactCopy!=null)
            top.SizeChanged+=(_,e)=>compactCopy.Visibility=e.NewSize.Width<900?Visibility.Collapsed:Visibility.Visible;
        return Stack(top,optional==null ? meta.Gap(0,4) : Split(meta,optional).Gap(0,4));
    }

    private static readonly (string Title, Func<Summary,int> Read)[] Metrics =
    [
        ("Личный состав", s=>s.People), ("Ранены",s=>s.Wounded), ("Погибли",s=>s.Dead),
        ("В плену",s=>s.Captured), ("Сдались",s=>s.Surrendered), ("Эвакуированы",s=>s.Evacuated),
        ("Отошли",s=>s.Withdrawn), ("Техника",s=>s.Vehicles), ("Потеряно машин",s=>s.VehiclesLost),
        ("Расход боезапаса",s=>s.Spent), ("Ожидают прибытия",s=>s.Pending)
    ];

    private const string FirstTeam = Blue, SecondTeam = Coral;

    private FrameworkElement ReportOverview(BattleReport report)
    {
        var body = Stack();
        var summary = Stack();
        FrameworkElement RowOf(string label, string first, string second, bool heading=false)
        {
            TextBlock Number(string text, string tint)
            {
                var value = ReportLabel(text,13,heading ? tint : Ink,heading);
                value.TextAlignment = TextAlignment.Right;
                return value;
            }
            var row = Pair(ReportLabel(label,13,heading ? Ink : Muted,heading),
                Pair(Number(first,FirstTeam),Number(second,SecondTeam))).Gap(13,5,13,5);
            return new Border { Child=row, Background=ColorOf(heading ? Surface2 : Surface),
                BorderBrush=ColorOf(Line),BorderThickness=new Thickness(0,heading?0:1,0,0) };
        }
        var teams = report.Sides;
        summary.Children.Add(RowOf("Сравнение сторон",teams[0].Side,teams[1].Side,true));
        foreach (var (title,read) in Metrics)
            summary.Children.Add(RowOf(title,$"{read(teams[0]):N0}",$"{read(teams[1]):N0}"));
        body.Children.Add(PanelOf(summary,0,radius:6));
        var objectives = Stack(Split(Label("Задачи сторон",16,Ink,true),Btn("Все задачи",()=>SelectReportView(2))));
        if (report.Objectives.Length == 0) objectives.Children.Add(Label("Задачи не заданы",13,Muted).Gap(0,6));
        foreach (var goal in report.Objectives)
        {
            var status = IsRunningReport ? "В процессе" : ResultText(goal.Outcome);
            string color = IsRunningReport ? Muted : goal.Outcome switch
            {
                Outcome.Success => Teal, Outcome.Partial => Accent, Outcome.Failure => Danger, _ => Blue
            };
            var title = ReportLabel($"{goal.Side}   ·   {goal.Id}",14,Ink,true);
            var outcome = Label(status,13,color,true);
            var note = ReportLabel(GoalNote(goal,report),13);
            note.TextWrapping = TextWrapping.Wrap;
            objectives.Children.Add(PanelOf(Stack(Split(title,outcome), ReportLabel(ProgressText(goal),13).Gap(0,4),
                note.Gap(0,3)),12,radius:8).Gap(0,7));
        }
        body.Children.Add(objectives.Gap(0,12));
        return Scroll(body.Gap(0,0,6));
    }

    private FrameworkElement Report(BattleReport report)
    {
        var root = new DockPanel();
        var journal = Btn("Журнал",()=>toggleBattleJournal?.Invoke(),false,"\uE8A5");
        journal.Padding = new Thickness(9,5,9,5);
        var header = ReportHeading(report,journal).Gap(0,0,0,13);
        DockPanel.SetDock(header,Dock.Top);
        root.Children.Add(header);
        if (IsReplay && playback is {} active)
        {
            var body = new Border();
            body.PreviewMouseDown+=(_,_)=>active.Pause?.Invoke();
            header.PreviewMouseDown+=(_,_)=>active.Pause?.Invoke();
            body.PreviewKeyDown+=(_,_)=>active.Pause?.Invoke();
            header.PreviewKeyDown+=(_,_)=>active.Pause?.Invoke();
            void Display(BattleReport frame) => body.Child=ReportContent(frame,journal);
            var strip=ReplayControls(active,Display).Gap(0,0,0,10);
            DockPanel.SetDock(strip,Dock.Top);
            root.Children.Add(strip);
            root.Children.Add(body);
            Display(report);
        }
        else root.Children.Add(ReportContent(report,journal));
        return root;
    }

    private FrameworkElement ReportContent(BattleReport report, Button journal)
    {
        var main = new DockPanel();
        var views=new[] { -3, -1, 0, -2 };
        var tabs = Segments(["Схема", IsRunningReport ? "Задачи" : "Итоги", "Таблицы", "Графики"],
            Array.IndexOf(views,reportTab>=0?0:reportTab), index=>
            {
                int next=views[index]==0 ? lastReportTable : views[index];
                if (reportTab==next) return;
                reportTab=next;
                ShowPage("report");
            });
        var locate=Btn("Участник",()=>LocateParticipant(report),false,"\uE721");
        locate.ToolTip="Найти участника по имени или номеру  ·  Ctrl+G";
        var switcher=Split(tabs,locate).Gap(0,0,0,10);
        DockPanel.SetDock(switcher,Dock.Top);
        main.Children.Add(switcher);
        main.Children.Add(reportTab switch
        {
            -3 => BattleBoard(report),
            -1 => ReportOverview(report),
            -2 => ReportCharts(report),
            _ => ReportTables(report)
        });
        return WithJournal(main,report,journal);
    }

    private FrameworkElement ReportTables(BattleReport report)
    {
        lastReportTable=reportTab;
        var dock = new DockPanel();
        var hints = new[] { "Группа или точка", "Номер или имя", "Задача или сторона", "Точка или сторона",
            "Дом или точка", "Событие", "Склад", "Предмет, владелец", "Номер или участок" };
        var tabs = Choices(["Группы","Участники","Задачи","Позиции","Здания","Поддержка","Запасы","Имущество","Наблюдения"],
            reportTab,153);
        tabs.SelectionChanged += (_,_) => { if (tabs.SelectedIndex>=0 && tabs.SelectedIndex!=reportTab) SelectReportView(tabs.SelectedIndex); };
        var search = Input(reportSearch,double.NaN);
        var filters = new DockPanel();
        filters.Children.Add(tabs.Gap(0,0,10));
        filters.Children.Add(ReportSearchBox(dock,search,hints[reportTab]));
        DockPanel.SetDock(filters,Dock.Top);
        dock.Children.Add(filters.Gap(0,0,0,10));
        var rows = new ContentControl();
        void Fill()
        {
            reportSearch = search.Text;
            rows.Content = ReportRows(report,search);
        }
        search.TextChanged += (_,_) => { reportSelection = null; reportGroup = null; Fill(); };
        Fill();
        dock.Children.Add(rows);
        return dock;
    }

    private static FrameworkElement ReportSearchBox(FrameworkElement page, TextBox input, string hint, double width = double.NaN)
    {
        var panel = new Grid { Width = width };
        input.Padding = new Thickness(31,4,30,4);
        input.ToolTip = hint + "   ·   Ctrl+F";
        System.Windows.Automation.AutomationProperties.SetName(input,hint);
        var icon = Icon("\uE721",Muted,14);
        icon.IsHitTestVisible = false;
        icon.HorizontalAlignment = HorizontalAlignment.Left;
        var placeholder = Label(hint,13,Muted);
        placeholder.IsHitTestVisible = false;
        var clear = Btn("", () => { input.Clear(); input.Focus(); });
        clear.ToolTip = "Очистить поиск";
        clear.Content = Icon("\uE711",Muted,11);
        clear.BorderThickness = new Thickness(0);
        clear.Background = Brushes.Transparent;
        clear.Padding = new Thickness(6);
        clear.VerticalAlignment = VerticalAlignment.Center;
        clear.HorizontalAlignment = HorizontalAlignment.Right;
        panel.Children.Add(input);
        panel.Children.Add(icon.Gap(10));
        panel.Children.Add(placeholder.Gap(32,0,24));
        panel.Children.Add(clear.Gap(0,0,4));
        void Reflect()
        {
            bool empty = input.Text.Length == 0;
            placeholder.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            clear.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        }
        input.TextChanged += (_,_) => Reflect();
        Reflect();
        page.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                input.Focus();
                input.SelectAll();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && input.IsKeyboardFocusWithin && input.Text.Length > 0)
            {
                input.Clear();
                e.Handled = true;
            }
        };
        return panel;
    }

    private void DecisionDialog()
    {
        var goals = data.Result!.Report.Objectives;
        if (goals.Length == 0) throw new ArgumentException("В сценарии нет задач.");
        var win = Dialog("Изменить оценку задачи");
        var goal = Choices(goals.Select(g=>g.Id),0,370);
        var outcome = Choices(Enum.GetValues<Outcome>().Select(ResultText),(int)goals[0].Outcome,370);
        var reason = Input("",370);
        var before = Label("",13,Muted);
        void SelectGoal()
        {
            var task = goals[goal.SelectedIndex];
            before.Text = $"Сейчас — {ResultText(task.Outcome)}   ·   {ProgressText(task)}";
            outcome.SelectedIndex = (int)task.Outcome;
            reason.Clear();
        }
        goal.SelectionChanged += (_,_) => SelectGoal();
        SelectGoal();
        var save = Btn("Сохранить новый вариант", () =>
        {
            data.Decide(new((string)goal.SelectedItem,(Outcome)outcome.SelectedIndex,reason.Text.Trim()));
            win.DialogResult = true;
        },true);
        save.IsEnabled = false;
        reason.TextChanged += (_,_) => save.IsEnabled = !string.IsNullOrWhiteSpace(reason.Text);
        var cancel = Btn("Отмена", () => win.DialogResult=false);
        cancel.IsCancel = true;
        win.Content = Stack(Field("Задача",goal),before.Gap(0,8),
            Field("Новая оценка",outcome).Gap(0,18),Field("Причина изменения",reason).Gap(0,12),
            Label("Исходный отчёт останется в архиве.",13,Muted).Gap(0,14),
            Split(Space(),Row(cancel,Space(8),save)).Gap(0,18)).Gap(24,22,24,22);
        if (win.ShowDialog() == true)
        {
            ResetReportFilters();
            SelectReportView(2);
        }
    }

    private void Export()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Отчёт MP|*.json", FileName = $"MP-{data.RunId}.json" };
        if (dlg.ShowDialog(this) != true) return;
        File.WriteAllText(dlg.FileName,Files.Write(data.Result!));
        notice.Text = $"Отчёт сохранён в {dlg.FileName}";
    }
}
