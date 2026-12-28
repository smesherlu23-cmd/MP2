namespace MP.Desktop;

internal sealed partial class MainWindow
{
    private static string Translate(string value) => value switch
    {
        "start"=>"Начало действия","attempt"=>"Попытка","impact"=>"Воздействие","control"=>"Контроль",
        "accepted"=>"Приказ получен","order"=>"Приказ","roll"=>"Бросок","vehicle"=>"Повреждение машины",
        "stopped"=>"Остановка","stage-start"=>"Начало этапа","stage-end"=>"Конец этапа","cross"=>"Переход",
        "observation"=>"Наблюдение","report"=>"Донесение","service-start"=>"Начало работ","service-end"=>"Помощь",
        "arrival"=>"Прибытие","volley"=>"Залп","cancel"=>"Прерывание","flight"=>"Воздушное задание",
        "transfer"=>"Перевод","captured"=>"Плен","withdrawn"=>"Отход","retreat"=>"Решение отойти",
        "trophy"=>"Трофей","supply"=>"Выдача","delivery"=>"Доставка","aid-request"=>"Запрос помощи",
        "complete"=>"Завершено","pending"=>"Ожидается","active"=>"Идёт","aborted"=>"Прервано","lost"=>"Потеря",
        "delayed"=>"Задержка","cancelled"=>"Отмена","enter"=>"Вход","leave"=>"Выход","collapse"=>"Обрушение",
        "air-defence"=>"ПВО","land"=>"Высадка","decision"=>"Решение ГМа","dropped"=>"Оставлено","reached"=>"На месте",
        "onboard-check"=>"Проверка на борту","flight-crew"=>"Состояние экипажа",
        "service-stop"=>"Работа прервана","house-damaged"=>"Повреждение дома","undelivered"=>"Приказ не доставлен",
        "no-radio"=>"Нет связи","supply-request"=>"Запрос снабжения","supply-start"=>"Выдача начата","supply-cancel"=>"Выдача прервана",
        "repair-request"=>"Запрос ремонта","crew-evacuated"=>"Эвакуация экипажа","pickup-start"=>"Подбор",
        "pickup-cancel"=>"Подбор прерван","pressure"=>"Давление",
        "surrender"=>"Сдача","together-failed"=>"Состав изменился","withdraw-blocked"=>"Путь закрыт",
        "Disputed"=>"Спорная","Held"=>"Удерживается","Grey"=>"Серая зона",
        "Protected"=>"Тыл","Free"=>"Свободна","Hold"=>"Удерживать","Move"=>"Перейти",
        "Occupy"=>"Занять","Reserve"=>"Резерв","Withdraw"=>"Отойти","personal"=>"Личное наблюдение",
        "Medic"=>"Медицинская помощь","Evacuation"=>"Эвакуация","Repair"=>"Ремонт","Recovery"=>"Вывоз техники",
        "Engineer"=>"Инженерные работы","Supply"=>"Снабжение","movement"=>"Ходовая часть",
        "equipment"=>"Оборудование","movement+equipment"=>"Ходовая часть и оборудование",
        "end"=>"Конец боя","conditions"=>"Изменились условия", "crew"=>"Экипаж","obvious"=>"Обнаружено без проверки","check"=>"Проверка",_=>value
    };

    private static string EventNote(Entry e) => e.Detail switch
    {
        null or "" => "—",
        _ when e.Event is "accepted" or "control" or "stopped" or "retreat" or "vehicle" or "flight"
            or "service-start" or "service-end" or "service-stop" or "observation" or "cancel" => Translate(e.Detail),
        _ => e.Detail
    };

    private static bool Important(Entry e) => e.Event is "control" or "roll" or "stage-start" or "stage-end"
        or "volley" or "arrival" or "flight" or "collapse" or "decision" or "cancelled" or "retreat"
        or "air-defence" or "surrender" or "order";

    // Не смешиваем соседние личные номера и имена похожих групп при переходе из отчёта.
    private IEnumerable<Entry> RelatedEvents(BattleReport report, ReportItem item)
    {
        if (item.View == 0)
        {
            var members = report.Units.Where(u=>u.InitialGroup == item.Key).Select(u=>u.Id).ToHashSet();
            foreach (var e in report.Journal)
            {
                if (e.Subject == item.Key || e.Target == item.Key || members.Contains(e.Subject) ||
                    e.Target != null && members.Contains(e.Target)) yield return e;
                if (e.Event == "transfer")
                {
                    if (e.Target == item.Key) members.Add(e.Subject);
                    else members.Remove(e.Subject);
                }
            }
            yield break;
        }
        var task = item.View == 2 ? data.Source.Objectives.Single(x=>x.Id==item.Key) : null;
        foreach (var e in report.Journal)
        {
            bool match = item.View switch
            {
                2 => e.Event == "decision" && e.Subject == item.Key ||
                    e.Event == "control" && e.Point != null && task?.Points?.Contains(e.Point) == true ||
                    task?.Group != null && (e.Subject == task.Group || e.Target == task.Group),
                3 => e.Point == item.Key || e.Subject == item.Key || e.Target == item.Key,
                8 => e.Point == item.Key && e.TimeMs == item.At && e.Event == "observation",
                _ => e.Subject == item.Key || e.Target == item.Key
            };
            if (match) yield return e;
        }
    }

    private sealed record JournalLine(string Время, string Событие, string Участник, string Точка,
        string Получатель, string Результат, string Значение, Entry _entry);

    private static bool MatchesEvent(Entry e,int level,string? type,string search,Dictionary<string,UnitResult> members)
    {
        if (type!=null && type!=e.Event) return false;
        if (level==0 && !Important(e)) return false;
        if (level==1 && e.Event is "observation" or "start" or "attempt" or "accepted" or "cancel" or "reached") return false;
        if (search.Length==0) return true;
        bool Contains(string? t)=>t?.Contains(search,StringComparison.OrdinalIgnoreCase)==true;
        bool Member(string? id)=>id!=null && members.TryGetValue(id,out var u) &&
            (Contains(u.Group)||Contains(u.Name)||Contains(u.Side));
        return Contains(e.Subject)||Contains(e.Target)||Contains(e.Point)||Contains(EventNote(e))||
            Contains(Translate(e.Event))||Member(e.Subject)||Member(e.Target);
    }

    private static string EventTarget(Entry e) => e.Event=="decision" && Enum.TryParse<Outcome>(e.Target,out var outcome)
        ? ResultText(outcome) : e.Target??"—";

    private static string EventDescription(Entry e) => string.Join("  ·  ", new[]{ e.Subject,EventTarget(e),e.Point,EventNote(e) }
        .Where(x=>!string.IsNullOrEmpty(x)&&x!="—").Distinct());

    private static StackPanel EventDetails(Entry e)
    {
        static TextBlock Wrap(string text)
        {
            var line=ReportLabel(text);
            line.TextWrapping=TextWrapping.Wrap;
            return line.Gap(0,4);
        }
        var measured=e.Value==null ? "" : $"   ·   {e.Value}";
        var info=Stack(ReportLabel($"{Time(e.TimeMs)}   ·   {Translate(e.Event)}{measured}",13,Ink,true),Wrap(EventDescription(e)));
        if (e.Check is Check c)
        {
            string face=c.Face==null?"":$"   ·   Грань {c.Face}   ·   Влияние {c.Influence:+0.##;-0.##;0}%";
            info.Children.Add(Wrap($"База {c.Base}%   ·   Поправки {c.Adjustment:+0;-0;0} п. п.{face}"));
            string result = e.Event == "onboard-check" ? (c.Success ? "Ранение" : "Без ранения")
                : c.Success ? "Успех" : "Неудача";
            info.Children.Add(Wrap($"Шанс {c.Chance:0.####}%   ·   Выпало {c.Sample:0.####}   ·   {result}"));
        }
        return info;
    }

    private FrameworkElement Journal(BattleReport report)
    {
        var dock = new DockPanel();
        var search = Input(journalSearch, double.NaN);
        if (journalSearch.Length==0) journalScope = null;
        var scoped = journalScope != null ? RelatedEvents(report,journalScope).ToArray() : null;
        string[] types = report.Journal.Select(e => e.Event).Distinct().OrderBy(Translate).ToArray();
        int initialType = expandJournal ? Array.IndexOf(types,inspectorType)+1 : 0;
        var type = Choices(new[]{"Любой тип"}.Concat(types.Select(Translate)),initialType,186);
        var participants = report.Units.ToDictionary(u=>u.Id);
        var list = new ContentControl();
        var counter = Label("",13,Muted);
        var details = new ContentControl();
        int level = expandJournal ? inspectorLevel : journalSearch.Length > 0 ? 2 : 0;
        var focus = expandJournal ? inspectorSelection : null;
        expandJournal = false;
        var modes = new ContentControl();
        void RenderModes()
        {
            modes.Content = Segments(["Главное","Обычно","Всё"],level,i =>
            {
                level=i;
                if (type.SelectedIndex != 0) type.SelectedIndex = 0;
                else Fill();
            });
        }
        void Fill()
        {
            journalSearch=search.Text.Trim();
            string? typeName=type.SelectedIndex>0?types[type.SelectedIndex-1]:null;
            var rows = (scoped ?? report.Journal)
                .Where(e=>MatchesEvent(e,level,typeName,scoped==null ? journalSearch : "",participants))
                .Select(e=>new JournalLine(Time(e.TimeMs), Translate(e.Event), e.Subject, e.Point??"—",EventTarget(e),
                    e.Check?.Success switch {true=>"Успех",false=>"Неудача",_=>EventNote(e)},
                    e.Value?.ToString()??"—",e)).ToArray();
            counter.Text = $"{rows.Length:N0} из {report.Journal.Length:N0}";
            details.Content = null;
            if (rows.Length == 0)
            {
                list.Content = ReportEmpty("Событий нет",search,"Смените тип события или откройте все события.");
                return;
            }
            var grid = Table(rows);
            grid.SelectionChanged += (_,_) =>
            {
                if (grid.SelectedItem is not JournalLine row) { details.Content=null; return; }
                var info = Scroll(EventDetails(row._entry));
                info.MaxHeight=120;
                FrameworkElement view=info;
                if (data.Result!=null)
                {
                    var jump=Btn("На схему в этот момент",()=>OpenReplay(row._entry));
                    jump.ToolTip="Перейти к моменту события в повторе";
                    view=Split(info,jump.Gap(8));
                }
                details.Content=PanelOf(view,11).Gap(0,10);
            };
            list.Content=grid;
            grid.SelectedItem=focus==null ? rows[0] : rows.FirstOrDefault(r=>r._entry==focus) ?? rows[0];
            if (focus!=null) grid.Loaded+=(_,_)=>grid.ScrollIntoView(grid.SelectedItem);
            focus=null;
        }
        search.TextChanged+=(_,_)=>
        {
            scoped = null;
            journalScope = null;
            if (journalSearch.Length==0 && level!=2 && search.Text.Trim().Length>0)
            {
                level=2;
                RenderModes();
            }
            Fill();
        };
        type.SelectionChanged+=(_,_)=>
        {
            if (type.SelectedIndex>0 && level!=2)
            {
                level=2;
                RenderModes();
            }
            Fill();
        };
        RenderModes();
        Fill();
        var subtitle = ReportLabel($"{report.Battle}   ·   {Time(report.TimeMs)}");
        if (journalScope is { } scope)
        {
            subtitle.Text=$"{scope.Title}   ·   {scope.Detail}";
            subtitle.ToolTip=subtitle.Text;
            search.TextChanged+=(_,_)=>subtitle.ToolTip=subtitle.Text=$"{report.Battle}   ·   {Time(report.TimeMs)}";
        }
        var back = Btn(IsReplay ? "К повтору" : data.Active == null ? "К итогам" : "К ходу боя",()=>ShowPage("report"),false,"\uE72B");
        back.VerticalAlignment=VerticalAlignment.Center;
        var topBar=Stack(Split(Stack(Label("Журнал событий",22,Ink,true),subtitle.Gap(0,3)),back),
            Split(ReportSearchBox(dock,search,"Номер, группа или точка").Gap(0,0,14),
                Row(modes,Space(10),type)).Gap(0,13,0,10));
        var note = Split(Label("Выберите событие, чтобы увидеть подробности.",13,Muted),counter).Gap(0,9);
        DockPanel.SetDock(topBar,Dock.Top);
        DockPanel.SetDock(note,Dock.Bottom);
        DockPanel.SetDock(details,Dock.Bottom);
        dock.Children.Add(topBar);
        dock.Children.Add(note);
        dock.Children.Add(details);
        dock.Children.Add(list);
        return dock;
    }

    internal void VerifyReportNavigation()
    {
        VerifyReplayViewing();
        var report = data.Result!.Report;
        var unit = report.Units.First(u=>report.Journal.Any(e=>e.Subject==u.Id || e.Target==u.Id));
        SelectReportView(1,unit.Id);
        if (reportSelection is not { } selected || selected.Key != unit.Id)
            throw new InvalidOperationException("Не найден участник после поиска по личному номеру.");
        ViewEvents(selected);
        var events = RelatedEvents(report,selected).ToArray();
        if (events.Length == 0 || events.Any(e=>e.Subject != unit.Id && e.Target != unit.Id))
            throw new InvalidOperationException("В журнал попали посторонние события.");
        ShowPage("report");
        if (reportTab != 1 || reportSearch != unit.Id || reportSelection != selected)
            throw new InvalidOperationException("Потерян контекст участника при возврате из журнала.");
        ResetReportFilters();
        ShowPage("report");
    }
}
