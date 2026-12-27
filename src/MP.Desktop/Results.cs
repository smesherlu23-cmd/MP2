using Condition = MP.Domain.Condition;
namespace MP.Desktop;

internal sealed partial class MainWindow
{
    private int reportTab;
    private string journalSearch = "";
    private static string ResultText(Outcome outcome) => outcome switch
    {
        Outcome.Success => "Выполнена", Outcome.Partial => "Частично",
        Outcome.Failure => "Не выполнена", _ => "Решает ГМ"
    };

    private static string State(UnitResult u) => u.Kind == Kind.Person ? u.Wound switch
    {
        Condition.Light => "Лёгкое", Condition.Medium => "Среднее", Condition.Heavy => "Погиб",
        _ => "В норме"
    } : u.Machine switch
    {
        Machine.Disabled => "Недоступна", Machine.Lost => "Потеряна",
        Machine.Damaged => "Повреждена", _ => "Исправна"
    };

    private static string LocationText(Position? p) => p == null ? "—" :
        $"{p.Point} · {p.Meter:0.###} м" + (p.House == null ? "" : $" · {p.House}");

    private FrameworkElement Report(BattleReport report)
    {
        bool paused = data.Active != null;
        var tools = paused
            ? Row(Btn("Приказ ГМа",ChangeOrder),Space(6),Btn("Завершить",()=>Run(stop:true)),Space(6),
                Btn("Шаг",()=>Run(true)), Space(6),Btn("Продолжить",()=>Run(),true,"\uE768"))
            : Row(Btn("Ещё один прогон",()=>
                {
                    if (Files.Write(data.Source) != Files.Write(data.Draft) && !Confirm("Загрузить исходный сценарий этого варианта вместо черновика?")) return;
                    data.Change(data.Source with { Seed = Random.Shared.Next(), Decisions = null });
                    Run();
                }),Space(7),Btn("Оценка ГМа",DecisionDialog), Space(7), Btn("Экспорт",Export),Space(7),
                Btn("Варианты",()=>ShowPage("archive"),true));
        var heading = Split(Stack(Label(report.Battle,24,Ink,true), Label(Time(report.TimeMs) + "   /   " +
            (paused ? "Пауза" : string.Join(", ",report.Reasons.Select(r => r switch {
                EndReason.SideOut=>"Выбытие стороны",EndReason.ObjectivesFinal=>"Задачи определены",
                EndReason.GameMaster=>"Остановка ГМ", _=>"Лимит времени" }))),13,Muted).Gap(0,4)),tools);
        Border Side(Summary s,int i)
        {
            string team = i == 0 ? Blue : Clay;
            var text = Stack(Split(Label(s.Side,18,team,true),Label($"{s.People} чел.   ·   {s.Vehicles} машин",13,Muted)),
                Label($"Ранены   {s.Wounded}       Погибли   {s.Dead}       Потеряно машин   {s.VehiclesLost}",14,Ink,true).Gap(0,13),
                Label($"Плен   {s.Captured}    ·    Отход   {s.Withdrawn}    ·    Эвакуация   {s.Evacuated}    ·    Расход   {s.Spent}",12,Muted).Gap(0,7));
            foreach (var task in report.Objectives.Where(t => t.Side == s.Side).Take(2))
                text.Children.Add(Split(Label(task.Id,13,Ink,true),
                    Label($"{ResultText(task.Outcome)}   {task.Actual}/{task.Required}",13,
                        task.Outcome == Outcome.Success ? Teal : Clay,true)).Gap(0,13));
            return PanelOf(text,16);
        }
        var tabs = Choices(["Сводка по группам","Участники","Задачи","Позиции","Здания","Поддержка","Запасы","Имущество","Наблюдения"],reportTab);
        var search = Input("",220);
        search.ToolTip = "Поиск по номеру, имени, группе или точке";
        var list = new ContentControl();
        void Fill()
        {
            bool Match(params string?[] values) => string.IsNullOrWhiteSpace(search.Text) ||
                values.Any(x => x?.Contains(search.Text.Trim(),StringComparison.OrdinalIgnoreCase) == true);
            var units = report.Units.Where(u => Match(u.Id,u.Side,u.Model,u.Group,u.Name,u.Position?.Point,u.Equipment,u.Reason));
            var grid = reportTab switch
            {
                1 => Table(units.Select(u=>new { Номер=u.Id, Имя=u.Name??"—", Группа=u.Group, Тип=u.Model,
                    Состояние=State(u), Положение=LocationText(u.Position), Боезапас=u.Ammo, Расход=u.Spent, Движение=u.Distance,
                    Статус=u.Reason, Помощь=u.Treated?"Да":"—", Комплект=u.Equipment??"—", Экипаж=u.Vehicle??"—",
                    Видел=u.SeenMs is long at ? $"{u.LastSeen} · {Time(at)}":"—", Донесение=u.ReportMs is long received ?
                        $"{u.ReportPoint} · {Time(received)}":"—" }).ToArray()),
                2 => Table(report.Objectives.Where(t=>Match(t.Id,t.Side)).Select(t=>new {
                    Задача=t.Id, Сторона=t.Side, Прогресс=t.Actual, Требуется=t.Required, Итог=ResultText(t.Outcome) }).ToArray()),
                3 => Table(report.Points.Where(p=>Match(p.Point,p.Owner)).Select(p=>new {
                    Позиция=p.Point, Сторона=p.Owner??"—", Контроль=p.Control switch {
                      MP.Domain.Control.Disputed=>"Спорная",MP.Domain.Control.Held=>"Удерживается",
                      MP.Domain.Control.Grey=>"Серая зона",MP.Domain.Control.Protected=>"Тыл",_=>"Свободна"} }).ToArray()),
                4 => Table((report.Houses??[]).Where(h=>Match(h.Id,h.Point,h.Owner)).Select(h=>new {
                    Дом=h.Id, Отметка=h.Meter, Прочность=h.Durability, Контроль=h.Owner??"—",
                    Внутри=report.Units.Count(u=>u.Position?.House==h.Id && u.Wound!=Condition.Heavy) }).ToArray()),
                5 => Table((report.Support??[]).Where(t=>Match(t.Id,t.State)).Select(t=>new {
                    Событие=t.Id, Состояние=Translate(t.State), Выполнено=t.Completed, Осталось=t.Remaining,
                    Машина=t.Aircraft?.ToString()??"—", На_борту=t.OnBoard?.Length??0 }).ToArray()),
                6 => Table((report.Stores??[]).Where(t=>Match(t.Id)).Select(t=>new {
                    Склад=t.Id, Осталось=t.Remaining, Передано=t.Delivered, Прибыл=t.Present?"Да":"Нет" }).ToArray()),
                7 => Table((report.Items??[]).Where(t=>Match(t.Owner,t.Equipment,t.Id,t.Origin)).Select(t=>new {
                    Предмет=t.Equipment, Исходный_владелец=t.Origin, Владелец=t.Owner??"—", Место=LocationText(t.Location),
                    Остаток=t.Ammo, Трофей=t.Trophy?"Да":"Нет", Повреждение=t.Broken?"Да":"Нет" }).ToArray()),
                8 => Table((report.Observations??[]).Where(o=>Match(o.Point,o.Side) || Match(o.Observers) || Match(o.Identified))
                    .Select(o=>new { Время=Time(o.TimeMs), Сторона=o.Side, Участок=o.Point,
                        Заметили=o.Presence ? o.Identified.Length.ToString() : "—",
                        Шанс=o.Check is Check check ? check.Chance.ToString("0.##")+"%" : "—",
                        Личные_номера=string.Join(", ",o.Identified), Наблюдатели=string.Join(", ",o.Observers) }).ToArray()),
                _ => Table(units.GroupBy(u=>(u.Side,u.Group)).Select(g=>new {
                    Сторона=g.Key.Side, Группа=g.Key.Group, Люди=g.Count(u=>u.Kind==Kind.Person), Техника=g.Count(u=>u.Kind==Kind.Vehicle),
                    Ранены=g.Count(u=>u.Wound is Condition.Light or Condition.Medium), Погибли=g.Count(u=>u.Wound==Condition.Heavy),
                    Плен=g.Count(u=>u.Captor!=null), Расход=g.Sum(u=>u.Spent),
                    Точки=string.Join(", ",g.Select(u=>u.Position?.Point).OfType<string>().Distinct()) }).ToArray())
            };
            grid.MouseDoubleClick += (_,_) =>
            {
                if (grid.SelectedItem == null) return;
                var row = grid.SelectedItem;
                string Key(string p) => row.GetType().GetProperty(p)?.GetValue(row)?.ToString() ?? "";
                string value = reportTab switch { 0=>Key("Группа"), 1=>Key("Номер"), 2=>Key("Задача"),
                    3=>Key("Позиция"),4=>Key("Дом"),5=>Key("Событие"),6=>Key("Склад"),8=>Key("Участок"),_=>Key("Исходный_владелец") };
                if (value.Length > 0) { journalSearch=value; ShowPage("journal"); }
            };
            list.Content = grid;
        }
        tabs.SelectionChanged += (_,_) => { reportTab = tabs.SelectedIndex; search.Text=""; Fill(); };
        search.TextChanged += (_,_)=>Fill();
        Fill();
        var upper = Stack(heading,Space(0,16), Pair(Side(report.Sides[0],0).Gap(0,0,8),Side(report.Sides[1],1).Gap(8)),
            Split(Row(tabs,Space(15),Label("Поиск",13,Muted),Space(7),search),Btn("Журнал событий",()=>
            { journalSearch="";ShowPage("journal"); },false,"\uE8A5")).Gap(0,16,0,12));
        var panel = new DockPanel();
        DockPanel.SetDock(upper,Dock.Top);
        panel.Children.Add(upper);
        panel.Children.Add(list);
        return panel;
    }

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
        "service-stop"=>"Работа прервана","house-damaged"=>"Повреждение дома","undelivered"=>"Приказ не доставлен",
        "no-radio"=>"Нет связи","supply-request"=>"Запрос снабжения","supply-start"=>"Выдача начата","supply-cancel"=>"Выдача прервана",
        "repair-request"=>"Запрос ремонта","crew-evacuated"=>"Эвакуация экипажа","pickup-start"=>"Подбор",
        "pickup-cancel"=>"Подбор прерван","pressure"=>"Давление",
        "surrender"=>"Сдача","together-failed"=>"Состав изменился","withdraw-blocked"=>"Путь закрыт",_=>value
    };

    private FrameworkElement Journal(BattleReport report)
    {
        var search = Input(journalSearch,210);
        var types = report.Journal.Select(e => e.Event).Distinct().OrderBy(Translate).ToArray();
        var type = Choices(new[]{"Все события"}.Concat(types.Select(Translate)),0,184);
        var mode = Choices(["Важные","Все подробности"],journalSearch.Length==0?0:1,158);
        var participants = report.Units.ToDictionary(u=>u.Id);
        var list = new ContentControl();
        var counter = Label("",13,Muted);
        var detail = Label("Выберите событие, чтобы увидеть его подробности.",13,Ink);
        detail.TextWrapping = TextWrapping.Wrap;
        void Fill()
        {
            journalSearch=search.Text.Trim();
            bool Contains(string? t) => t?.Contains(journalSearch,StringComparison.OrdinalIgnoreCase)==true;
            bool Member(string? id) => id!=null && participants.TryGetValue(id,out var u) &&
                (Contains(u.Group)||Contains(u.Name)||Contains(u.Side));
            var events = report.Journal.Where(e =>
                (type.SelectedIndex>0 ? e.Event==types[type.SelectedIndex-1] : mode.SelectedIndex==1 ||
                 e.Event is "control" or "roll" or "stage-start" or "stage-end" or "volley" or "arrival" or "flight" or "collapse"
                     or "decision" or "cancelled" or "retreat" or "air-defence" or "surrender" or "order") &&
                (journalSearch.Length==0 || Contains(e.Subject)||Contains(e.Target)||Contains(e.Point)||Contains(e.Detail)
                    ||Member(e.Subject)||Member(e.Target))).ToArray();
            counter.Text = $"{events.Length:N0} из {report.Journal.Length:N0}";
            var grid = Table(events.Select(e=>new {
                Время=Time(e.TimeMs), Событие=Translate(e.Event), Участник=e.Subject, Получатель=e.Target??"—",
                Точка=e.Point??"—", Значение=e.Value?.ToString()??"—",
                Результат=e.Check?.Success switch {true=>"Успех",false=>"Неудача",_=>e.Detail??"—"},_entry=e }).ToArray());
            grid.SelectionChanged += (_,_) =>
            {
                var obj=grid.SelectedItem;
                if (obj?.GetType().GetProperty("_entry")?.GetValue(obj) is not Entry e) return;
                detail.Text = $"{Time(e.TimeMs)}   ·   {Translate(e.Event)}   ·   {e.Subject}   {e.Target}   {e.Point}   {e.Detail}" +
                    (e.Check is Check c ? $"\nБаза {c.Base}%   ·   Поправки {c.Adjustment:+0;-0;0} п. п.   ·   Грань {c.Face?.ToString()??"—"}   ·   Влияние {c.Influence:0.##}%   ·   Шанс {c.Chance:0.##}%   ·   Выпало {c.Sample:0.####}" : "");
            };
            list.Content=grid;
        }
        search.TextChanged+=(_,_)=>Fill();
        type.SelectionChanged+=(_,_)=>Fill();
        mode.SelectionChanged+=(_,_)=>Fill();
        Fill();
        var topBar=Stack(Split(Label("Журнал событий",24,Ink,true),Btn("К сводке",()=>ShowPage("report"))),
            Row(mode,Space(10),type,Space(14),Label("Фильтр",13,Muted),Space(8),search,Space(16),counter).Gap(0,14,0,12));
        var foot=PanelOf(detail,13).Gap(0,10);
        var dock = new DockPanel();
        DockPanel.SetDock(topBar,Dock.Top); DockPanel.SetDock(foot,Dock.Bottom);
        dock.Children.Add(topBar); dock.Children.Add(foot); dock.Children.Add(list);
        return dock;
    }

    private void DecisionDialog()
    {
        var goals = data.Result!.Report.Objectives;
        if (goals.Length == 0) throw new ArgumentException("В сценарии нет задач.");
        var win = Dialog("Решение ведущего");
        var goal = Choices(goals.Select(g=>g.Id),0,330);
        var outcome = Choices(Enum.GetValues<Outcome>().Select(ResultText),0,330);
        var reason = Input("",330);
        win.Content=Stack(Field("Задача",goal),Field("Оценка",outcome).Gap(0,12),Field("Пояснение",reason).Gap(0,12),
            Btn("Сохранить отдельным вариантом",()=>
            {
                data.Decide(new((string)goal.SelectedItem,(Outcome)outcome.SelectedIndex,reason.Text.Trim()));
                win.DialogResult=true;
            },true).Gap(0,16)).Gap(20,20,20,20);
        if (win.ShowDialog()==true) ShowPage("report");
    }

    private void Export()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Отчёт MP|*.json", FileName = "report.json" };
        if (dlg.ShowDialog(this)==true) File.WriteAllText(dlg.FileName,Files.Write(data.Result!));
    }
}
