using System.Windows.Controls.Primitives;

namespace MP.Desktop;

internal sealed partial class MainWindow
{
    private static string Duration(int seconds)
    {
        var parts = new List<string>();
        if (seconds>=3600) parts.Add($"{seconds/3600} ч");
        if (seconds/60%60>0) parts.Add($"{seconds/60%60} мин");
        if (seconds%60>0) parts.Add($"{seconds%60} с");
        return string.Join(" ",parts);
    }

    private static (int People,int Vehicles) Counts(Scenario s,string? side=null)
    {
        var models = s.Rules.Models.ToDictionary(m=>m.Id);
        var batches = s.Groups.Where(g=>side==null || g.Side==side).SelectMany(g=>g.Units).ToArray();
        return (batches.Sum(b=>b.Count*(models[b.Model].Kind==Kind.Person ? 1 : models[b.Model].CrewCount)),
            batches.Where(b=>models[b.Model].Kind==Kind.Vehicle).Sum(b=>b.Count));
    }

    private static string SizeText(Scenario scenario)
    {
        var (people,vehicles)=Counts(scenario);
        int size=people+vehicles;
        string noun=(size%100 is 11 or 12 or 13 or 14) ? "участников" :
            (size%10) switch {1=>"участник",2 or 3 or 4=>"участника",_=>"участников"};
        return $"{size:N0} {noun}";
    }

    private static Button LinkButton(string title,Action click)
    {
        var b=Btn(title,click);
        b.Background=Brushes.Transparent;
        b.Foreground=ColorOf(Blue);
        b.BorderThickness=new Thickness(0);
        b.Padding=new Thickness(8,6,8,6);
        return b;
    }

    private void Activate(Scenario s)
    {
        data.Change(s,true);
        ReleaseEditor();
        data.PauseEvent=null;
    }

    private bool ReplaceDraft(Scenario scenario)
    {
        if (!CanReplace() || !CommitCurrent()) return false;
        new Battle(scenario).Step();
        bool same=scenario.Id==data.Draft.Id;
        if ((same && data.Store.Draft!=null && Files.Write(scenario)!=Files.Write(data.Draft)
             || !same && data.Store.OtherScenarios().Contains(scenario.Id)) &&
            !Confirm($"Заменить сценарий «{scenario.Id}» в каталоге? Рассчитанные бои останутся в архиве.")) return false;
        Activate(scenario);
        return true;
    }

    private static FrameworkElement Box(string name,FrameworkElement child,string glyph,string ink=Steel)
    {
        var heading=Row(Icon(glyph,ink,17),Space(9),Label(name,17,Ink,true));
        return PanelOf(Stack(heading,Space(0,12),child),17).Gap(0,0,0,15);
    }
    private FrameworkElement HomePage()
    {
        var s=data.Draft;
        using var store=data.Store.OpenArchive();
        var runs=store.List().Reverse().ToArray();
        var posted=data.Store.AppliedRuns().ToHashSet();
        var pending=runs.GroupBy(x=>x.Battle)
            .Select(g=>g.FirstOrDefault(x=>x.Selected)??g.First()).Where(x=>!posted.Contains(x.Id)).Take(5).ToArray();
        var content=Stack(Split(Label("Рабочий стол",25,Ink,true),Row(
            Btn("Открыть файл",Open,false,"\uE8E5"),Space(8),
            Btn("Новый сценарий",()=>NewBattle(),false,"\uE710"))).Gap(0,0,0,17));

        var meta=Label($"Текущий сценарий    /    {Duration(s.LimitSeconds)}    /    {SizeText(s)}",13,Accent,true);
        var title=Label(s.Id,26,Ink,true);
        title.ToolTip=s.Id;
        var active=Stack(meta,title.Gap(0,7),
            Label(string.Join("    ·    ",s.Groups.Select(g=>g.Side).Distinct()),15,Muted).Gap(0,4));
        var resume=Btn("К подготовке",()=>ShowPage("review"),true,"\uE76C");
        resume.Padding=new Thickness(19,11,19,11);

        FrameworkElement Shortcut(string text,string note,string icon,Action click)
        {
            var line=new DockPanel();
            line.Children.Add(Icon(icon,Steel,18).Gap(0,0,11));
            line.Children.Add(Stack(Label(text,14,Ink,true),Label(note,12,Muted).Gap(0,4)));
            var button=Flat(text,line,click);
            button.Background=ColorOf(Surface2);
            button.Padding=new Thickness(13,11,13,11);
            button.ToolTip=note;
            return button;
        }
        var quick=new UniformGrid { Columns=3 };
        quick.Children.Add(Shortcut("Состав сторон",$"Групп  {s.Groups.Length}","\uE716",()=>ShowPage("groups")).Gap(0,0,6));
        quick.Children.Add(Shortcut("Схема сценария",$"Точек  {s.Points.Length}   ·   Связей  {s.Links.Length}","\uE707",OpenMapEditor).Gap(3,0,3));
        quick.Children.Add(Shortcut("Приказы и задачи",$"Приказов  {s.Orders.Length}   ·   Задач  {s.Objectives.Length}","\uE8FD",()=>ShowPage("orders")).Gap(6));
        content.Children.Add(PanelOf(Stack(Split(active,resume),quick.Gap(0,20)),20).Gap(0,0,0,16));

        var studio=new DockPanel();
        var portraits=Row();
        foreach (var model in s.Rules.Models.DistinctBy(m=>(m.Kind,m.Officer,m.Service)).Take(3))
        {
            var image=UnitArt(model,s.Rules.Catalogue?.FirstOrDefault(g=>g.Id==model.Equipment),66);
            image.Width=62;
            portraits.Children.Add(image.Gap(portraits.Children.Count==0?0:-14));
        }
        studio.Children.Add(portraits.Gap(0,0,18));
        var buttons=Row(Btn("Правила",OpenRuleStudio),Space(8),Btn("Конструктор бойцов",()=>OpenDesigner(),false,"\uE790"));
        DockPanel.SetDock(buttons,Dock.Right);
        studio.Children.Add(buttons);
        var summary=Stack(Label("Бойцы и техника",17,Ink,true),
            Label($"Образцов  {s.Rules.Models.Length}    ·    Комплектов  {s.Rules.Catalogue?.Length??0}",13,Muted).Gap(0,4));
        summary.VerticalAlignment=VerticalAlignment.Center;
        studio.Children.Add(summary.Gap(0,0,8));
        content.Children.Add(PanelOf(studio,14).Gap(0,0,0,16));

        var scenarios=Stack(Split(Label("Сценарии",17,Ink,true),LinkButton("Все",()=>ShowPage("scenarios"))));
        var scenarioRows=Objects().Where(o=>o.Section=="scenarios" && o.Title!=s.Id).Take(5).ToArray();
        foreach (var item in scenarioRows)
        {
            var row=Flat(item.Title,Split(Stack(Label(item.Title,14,Ink,true),
                Label(item.Detail,12,Muted).Gap(0,3)),Label(item.Meta,12,Steel)),()=>OpenObject(item));
            row.Padding=new Thickness(4,9,4,9);
            scenarios.Children.Add(row);
        }
        var results=Stack(Split(Label("К разбору",17,Ink,true),LinkButton("Архив",()=>ShowPage("archive"))));
        if (pending.Length==0)
        {
            results.Children.Add(ProjectNote(runs.Length==0 ?
                "Здесь появятся итоги первого боя. На странице сценария нажмите «Один шаг», чтобы начать с паузы." :
                "Все выбранные результаты учтены в карточках. Подробные отчёты доступны в архиве.").Gap(0,14,0,15));
            results.Children.Add(LinkButton(runs.Length==0?"Открыть сценарий":"Общая статистика",
                runs.Length==0 ? ()=>ShowPage("review") : Statistics));
        }
        foreach (var r in pending)
        {
            var row=Flat(r.Battle,Split(Stack(Label(r.Battle,14,Ink,true),
                Label($"№{r.Id}   ·   {Time(r.TimeMs)}   ·   {(r.Selected?"В статистике":"Пробный вариант")}",12,Muted).Gap(0,3)),
                Icon("\uE76C",Steel,13)),()=>OpenVariant(r.Id));
            row.Padding=new Thickness(4,9,4,9);
            results.Children.Add(row);
        }
        content.Children.Add(Pair(PanelOf(scenarios,16).Gap(0,0,8),PanelOf(results,16).Gap(8)));
        if (prefs.Tips)
        {
            var close=LinkButton("Скрыть",()=>{prefs.Tips=false;SavePrefs();ShowPage("home");});
            var tips=ProjectNote("Ctrl+K   Поиск и команды       Ctrl+G   Участник боя       Ctrl+B   Боковая панель");
            content.Children.Add(Split(tips,close).Gap(3,13));
        }
        return content.Gap(0,0,6,8);
    }

    private FrameworkElement HelpPage()
    {
        Button ShowTips()
        {
            var b=LinkButton("Показать подсказки на главной",()=>{prefs.Tips=true;SavePrefs();ShowPage("home");});
            b.HorizontalAlignment=HorizontalAlignment.Left;
            return b;
        }
        return Stack(Label("Справка",22,Ink,true).Gap(0,0,0,17),
            Box("Сценарий",ProjectNote("Выберите готовый пример или нажмите «Создать». В открытом сценарии задайте время и обстановку. Выберите участок, назначьте силы сторон, приказы и задачи. Разделы «Силы», «Шаблоны» и «Наборы правил» относятся к текущему сценарию. Все правки сохраняются в проекте при переходе между страницами. Для отдельной копии откройте меню программы и выберите сохранение в JSON."),"\uE8A5"),
            Box("Схема и состав",ProjectNote("В «Схеме сценария» выберите участок, настройте переходы, расставьте группы и укажите маршрут по соседним участкам. Ctrl+S проверяет и сохраняет изменения. «Конструктор бойцов» показывает характеристики образца с учётом оснащения. «Создать вариант» сохраняет копию, которую можно назначить одной группе. В составе доступны дерево, таблица и карточки."),"\uE790"),
            Box("Архив и сравнение",ProjectNote("В готовом отчёте откройте повтор, выберите скорость или перемотайте к нужному событию. В меню «⋯» настраивается расположение журнала и сводки. Для сравнения выберите от двух до четырёх вариантов. История перенесённых карточек доступна в постоянном составе."),"\uE8FD"),
            Box("Бой и итоги",ProjectNote("«Начать бой» рассчитает события до автопаузы или завершения. «Один шаг» остановит игру на следующей отметке времени. На паузе доступны решения ГМа. Пауза сохраняется автоматически и восстанавливается после перезапуска. В меню «⋯» доступны резервная копия, отмена расчёта и досрочное завершение. Ctrl+G открывает поиск участника. Готовые варианты остаются в «Боях». Для статистики выбирается один вариант. Перенос в карточки состава запрашивает отдельное подтверждение."),"\uE81C"),
            Box("Клавиатура",Stack(ProjectNote("Ctrl+K   Поиск      ·      Ctrl+N   Создать      ·      Ctrl+O   Открыть файл      ·      Ctrl+Enter   Начать бой"),
                ProjectNote("Alt+← / →   История      ·      Ctrl+B   Навигатор      ·      Ctrl+Alt+I   Свойства или журнал").Gap(0,7),
                ProjectNote("Ctrl+S   Сохранить      ·      Ctrl+Z / Y   Отменить или повторить сохранённую правку текущего сценария").Gap(0,7),
                ProjectNote("В редакторе списка   ·   Ins   Добавить      ·      Ctrl+D   Дублировать      ·      F2   Изменить имя").Gap(0,7),
                ShowTips().Gap(0,8)),"\uE765"),
            Label("Echelon Commander  ·  MP 0.4.0  ·  Движок "+Battle.Version,12,Muted));
    }

    private Scenario Starter()
    {
        var basic=data.Templates["У окраины"];
        return new("Новый бой",600,Random.Shared.Next(1,10000000),basic.Rules,
            [new("Позиция 1",100,"Равнина",3),new("Позиция 2",100,"Равнина",3)],
            [new("Позиция 1","Позиция 2",Access.Direct)],
            [new("Группа 1","Север","Позиция 1",0,[new("A","Боец",1)]),
             new("Группа 2","Юг","Позиция 2",0,[new("B","Боец",1)])],
            [new("Север",Mission.Hold),new("Юг",Mission.Hold)],[]);
    }

    private void NewBattle(Scenario? template=null)
    {
        if (!CommitCurrent()) return;
        var win=Dialog("Новый сценарий");
        win.Content=CreateBattleForm(win,template);
        if (win.ShowDialog()==true) ShowPage("review");
    }

    private FrameworkElement CreateBattleForm(Window win,Scenario? template)
    {
        var options = new[]{ Starter() }.Concat(data.Templates.Values.OrderBy(s=>Counts(s).People)).ToArray();
        int selected=template==null ? 0 : Array.IndexOf(options,template);
        var library=Stack();
        var buttons=new List<Button>();
        var caption=Label("",19,Ink,true);
        var name=Input("",405);
        var help=Label("",13,Muted);
        help.TextWrapping=TextWrapping.Wrap;
        var picture=new Border { Height=108 };
        using var store=data.Store.OpenArchive();
        var existing=store.List().Select(r=>r.Battle).ToHashSet();
        var drafts=data.Store.OtherScenarios().Append(data.Draft.Id).ToHashSet();
        existing.UnionWith(drafts);
        string previous="";
        void Preview()
        {
            var source=options[selected];
            if (name.Text==previous || string.IsNullOrWhiteSpace(name.Text))
            {
                string next=source.Id;
                for (int n=2;existing.Contains(next);n++) next=$"{source.Id} {n}";
                name.Text=previous=next;
            }
            help.Text=selected==0 ? "Две группы по одному бойцу и две связанные точки. Задайте свой состав и приказы." :
                $"{SizeText(source)}   ·   Группы — {source.Groups.Length}   ·   {Duration(source.LimitSeconds)}";
            var (people,vehicles)=Counts(source);
            picture.Child=PanelOf(Stack(Row(Icon("\uE716",Steel,18),Space(10),Label($"{people:N0} чел.    ·    {vehicles:N0} ед. техники",15,Ink,true)),
                Label(string.Join("   /   ",source.Groups.Select(g=>g.Side).Distinct()),14,Muted).Gap(0,8),
                Label(string.Join("   →   ",source.Points.Select(p=>p.Id).Take(4)),13,Muted).Gap(0,5)),14);
            caption.Text=selected==0?"Базовый сценарий":source.Id;
            for (int i=0;i<buttons.Count;i++)
            {
                buttons[i].Background=i==selected?ColorOf(Selected):Brushes.Transparent;
                buttons[i].Foreground=i==selected?ColorOf(Blue):ColorOf(Ink);
                System.Windows.Automation.AutomationProperties.SetItemStatus(buttons[i],i==selected?"Выбрано":"");
            }
        }
        foreach(var (opt,i) in options.Select((s,i)=>(s,i)))
        {
            var button=Btn(i==0?"Базовый сценарий":opt.Id,()=>{ selected=i; Preview(); });
            button.HorizontalContentAlignment=HorizontalAlignment.Left;
            button.Padding=new Thickness(12,11,12,11);
            button.BorderThickness=new Thickness(0);
            button.Width=190;
            library.Children.Add(button.Gap(0,1,0,1));
            buttons.Add(button);
        }
        Preview();
        var create=Btn("Создать сценарий",()=>
        {
            var source=options[selected];
            if (string.IsNullOrWhiteSpace(name.Text)) throw new ArgumentException("Введите название боя.");
            if (drafts.Contains(name.Text.Trim()))
                throw new ArgumentException("Сценарий с таким названием уже есть в каталоге. Введите другое название.");
            if (existing.Contains(name.Text.Trim()) && !Confirm("Это название уже используется. В статистике все расчёты с этим названием считаются вариантами одного боя. Продолжить?")) return;
            if (!ReplaceDraft(source with { Id=name.Text.Trim(), Rules=source.Rules with {
                    Dice=data.Draft.Rules.Dice, Influence=data.Draft.Rules.Influence }})) return;
            win.DialogResult=true;
        },true);
        create.IsDefault=true;
        var cancel=Btn("Отмена",()=>win.DialogResult=false);
        cancel.HorizontalAlignment=HorizontalAlignment.Left;
        cancel.IsCancel=true;
        var content=Stack(picture,Space(0,12),caption,help.Gap(0,6,0,16),
            Field("Название сценария",name));
        content.Width=405;
        var left=Stack(Label("Основа сценария",14,Muted,true).Gap(10,6,0,12),library);
        left.VerticalAlignment=VerticalAlignment.Top;
        return Stack(Row(PanelOf(left,9),Space(24),content),Space(0,23),Split(cancel,create)).Gap(23,23,23,23);
    }
}
