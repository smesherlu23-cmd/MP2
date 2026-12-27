namespace MP.Desktop;

internal sealed partial class MainWindow
{
    private static readonly Dictionary<string,string> pauses = new()
    {
        ["Без паузы"] = "", ["Первый контакт"] = "stage-start", ["Смена контроля"] = "control",
        ["Ранение"] = "aid-request", ["Залп"] = "volley", ["Подкрепление"] = "arrival",
        ["Отход"] = "retreat", ["Пленение"] = "captured", ["Разрушение"] = "collapse"
    };

    private FrameworkElement Preparation()
    {
        var s = data.Draft;
        bool paused = data.Active != null;
        var list = new[] { "Выбрать шаблон" }.Concat(data.Templates.Keys.Order()).ToArray();
        var templates = Choices(list,0,202);
        templates.SelectionChanged += (_,_) => Guard(() =>
        {
            if (templates.SelectedIndex <= 0) return;
            if (!Confirm("Загрузить шаблон вместо черновика? Архивные отчёты сохранятся."))
            {
                templates.SelectedIndex = 0;
                return;
            }
            var template = data.Templates[(string)templates.SelectedItem];
            data.Change(template with { Rules = template.Rules with { Dice = s.Rules.Dice, Influence = s.Rules.Influence } });
            ShowPage("home");
        });
        var sides = s.Groups.Select(g => g.Side).Distinct().Order().ToArray();
        var models = s.Rules.Models.ToDictionary(m => m.Id);
        var name = Input(s.Id,205);
        var seconds = Input(s.LimitSeconds.ToString(),100);
        var seed = Input(s.Seed.ToString(),96);
        var hold = Choices(pauses.Keys,Array.IndexOf(pauses.Values.ToArray(), data.PauseEvent ?? ""),157);
        hold.SelectionChanged += (_,_) => data.PauseEvent = hold.SelectedIndex > 0 ? pauses[(string)hold.SelectedItem] : null;
        void Commit()
        {
            if (paused) return;
            if (!int.TryParse(seconds.Text,out int time) || time < 1 || !int.TryParse(seed.Text, out int number) ||
                string.IsNullOrWhiteSpace(name.Text))
                throw new ArgumentException("Нужны название, время в секундах и целое начальное число.");
            if (data.Draft.Id != name.Text.Trim() || time != data.Draft.LimitSeconds || number != data.Draft.Seed)
                data.Change(data.Draft with { Id = name.Text.Trim(), LimitSeconds = time, Seed = number });
        }
        commitHome = Commit;
        var fresh = Btn("\uE72C",()=>seed.Text = Random.Shared.Next(1,10000000).ToString());
        fresh.FontFamily = new FontFamily("Segoe MDL2 Assets");
        fresh.ToolTip = "Новое начальное число для другого исхода";
        fresh.Padding = new Thickness(10,9,10,9);
        fresh.VerticalAlignment = VerticalAlignment.Bottom;
        var start = Row(Btn("Шаг",()=>{Commit(); Run(true);},false,"\uE893"),Space(8),
            Btn(paused ? "Продолжить" : "Рассчитать бой",()=>{Commit(); Run();},true,"\uE768"));
        var hero = Split(Stack(Label(s.Id,28,Ink,true), Label(paused ? $"Пауза  /  {Time(data.Active!.TimeMs)}" :
            "Подготовка сценария",13,Muted).Gap(0,3)),start);
        var actions = Row(Field("Название боя",name),Space(14),Field("Лимит, с",seconds),
            Space(14),Field("Генератор",seed),Space(5),fresh.Gap(0,20),Space(14),Field("Пауза по событию",hold));
        var apply = Btn("Сохранить",()=>{Commit(); ShowPage("home"); notice.Text = "Черновик сохранён";});
        foreach (var e in new FrameworkElement[] { apply, name, seconds, seed, fresh, templates }) e.IsEnabled = !paused;
        var configuration = PanelOf(Split(actions,apply.Gap(0,20)),16);

        Border Team(string side, string accent, string wash)
        {
            var groups = s.Groups.Where(x => x.Side == side).ToArray();
            var parts = groups.SelectMany(x => x.Units).ToArray();
            int vehicles = parts.Where(b => models[b.Model].Kind == Kind.Vehicle).Sum(b => b.Count);
            int people = parts.Sum(b => b.Count * (models[b.Model].Kind == Kind.Vehicle ? models[b.Model].CrewCount : 1));
            var order = s.Orders.FirstOrDefault(o => o.Target == side && o.AtSeconds == 0);
            var position = string.Join("   ·   ",groups.Select(x => x.Point).Distinct());
            var orders = Btn("Изменить",()=>{ Commit(); ShowPage("orders"); });
            orders.Padding = new Thickness(11,5,11,5);
            var text = Label(order?.Text ?? (order == null ? "Общий приказ не задан" : MissionText(order.Mission)),15,Ink,true);
            text.ToolTip = order?.Text;
            var header = Split(Row(PanelOf(Icon("\uE7C1",accent,19),9,wash,8,wash),Space(10),
                Stack(Label(side,18,Ink,true),Label(groups.First().Player ?? "Сторона боя",12,Muted))),
                Label($"{groups.Length} групп",13, Muted));
            var metrics = Row(Icon("\uE716",accent,17),Space(7),Label(people.ToString("N0"),21,Ink,true),Space(6),
                Label("чел.",13,Muted), Space(22), Icon("\uE804",accent,17),Space(7),
                Label(vehicles.ToString(),21,Ink,true),Space(6),Label("машин",13,Muted));
            var goal = string.Join("  ·  ",s.Objectives.Where(g => g.Side == side).Select(g => g.Id));
            var objective = Label(goal.Length > 0 ? goal : "Без формальной задачи",13,Muted);
            objective.ToolTip = goal;
            return PanelOf(Stack(header,metrics.Gap(0,14),Label(position,13,Muted).Gap(0,7),
                new Border { Background = ColorOf(Line), Height = 1 }.Gap(0,15,0,12),
                Split(Stack(Label("ОБЩИЙ ПРИКАЗ",11,accent,true),text.Gap(0,4)),orders),objective.Gap(0,5)));
        }

        var points = s.Points.Select(p => new
        {
            Точка = p.Id, Местность = p.Terrain, Длина = $"{p.Length} м", Групп = s.Groups.Count(g => g.Point == p.Id),
            Переходы = string.Join(", ",s.Links.Where(l => l.From == p.Id || !l.OneWay && l.To == p.Id)
                .Select(l => l.From == p.Id ? l.To : l.From)), Застройка = p.District ?? "—"
        }).ToArray();
        var sideCards = Pair(Team(sides[0],Blue,"#EAF1FF").Gap(0,0,8), Team(sides[1],Clay,"#FFF1E9").Gap(8));
        return Stack(hero,Space(0,16),configuration,Space(0,19),
            Split(Row(Label("Стороны",18,Ink,true),Space(16),Label($"D{s.Rules.Dice}   ±{s.Rules.Influence}%   /   Связь  ·  " +
                (s.Rules.Radio == Radio.Everyone ? "у всех" : "у офицеров"),13,Muted)),templates),
            Space(0,11),sideCards,Space(0,18),
            Split(Row(Label("Позиции",18,Ink,true),Space(12),Label(points.Length.ToString(),14,Muted)),
                Row(Btn("Условия и поддержка",()=>{Commit();ShowPage("support");}),
                    Space(8),Btn("Редактор поля",()=>{Commit();ShowPage("field");}))),
            Space(0,10),Table(points,Math.Min(420,points.Length*36+42)),Space(0,12));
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
        Background = ColorOf(Paper), FontFamily = FontFamily, FontSize = 14
    };
}
