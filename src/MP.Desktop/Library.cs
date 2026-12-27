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
        var content=Stack(
            Label("Главное",22,Ink,true),Label("Echelon Commander  ·  Симулятор боя для ГМ",13,Muted).Gap(0,4,0,20));
        var active=Split(Stack(Label(s.Id,16,Ink,true),Label($"{SizeText(s)}  ·  Участки — {s.Points.Length}  ·  {Duration(s.LimitSeconds)}",13,Muted).Gap(0,4)),
            Row(Btn("Все сценарии",()=>ShowPage("scenarios")),Space(8),Btn("Открыть сценарий",()=>ShowPage("review"),true,"\uE8A5")));
        content.Children.Add(Box("Продолжить",active,"\uE823"));
        if (pending.Length>0)
        {
            var rows=Stack();
            foreach(var r in pending)
            {
                if (rows.Children.Count>0) rows.Children.Add(new Border { Background=ColorOf(Line),Height=1 }.Gap(0,9,0,9));
                rows.Children.Add(Split(Stack(Label(r.Battle,14,Ink,true),
                    Label($"№{r.Id}   ·   {Time(r.TimeMs)}   ·   {(r.Selected?"В статистике":"Пробный вариант")}",12,Muted)),
                    Btn("К итогам",()=>OpenVariant(r.Id))));
            }
            content.Children.Add(Box("Итоги не записаны в силы",rows,"\uE7BA",Clay));
        }
        if (runs.Length==0)
        {
            var steps=Stack();
            void Step(string number,string caption,string text,Action open)
            {
                var line=new DockPanel();
                var link=LinkButton(caption,open);
                link.FontSize=14;
                line.Children.Add(Label(number,14,Muted,true));
                line.Children.Add(link);
                line.Children.Add(ProjectNote(text));
                steps.Children.Add(line.Gap(0,2,0,2));
            }
            Step("1.","Сценарии","Откройте готовый пример и нажмите «Начать бой» или «Один шаг».",()=>ShowPage("scenarios"));
            Step("2.","Шаблоны","Опишите бойцов и машины, затем соберите из них группы в разделе «Силы».",()=>ShowPage("units"));
            Step("3.","Создать сценарий","Назначьте сторонам силы, задачи и приказы. Укажите длительность боя.",()=>NewBattle());
            content.Children.Add(Box("С чего начать",steps,"\uE8F1"));
        }
        if (prefs.Tips)
        {
            var close=Btn("Понятно",()=>{prefs.Tips=false;SavePrefs();ShowPage("home");});
            var tips=Stack(Split(Label("Приёмы работы в окне",17,Ink,true),close),
                ProjectNote("Правый щелчок по строке открывает её действия. Пробел показывает свойства.").Gap(0,8),
                ProjectNote("Ctrl+K ищет объекты и команды. Alt+← и Alt+→ возвращают к открытым страницам.").Gap(0,6),
                ProjectNote("Ctrl+B скрывает меню слева. Ctrl+Alt+I переключает свойства сил или журнал боя.").Gap(0,6));
            content.Children.Add(PanelOf(tips,17,"#262E36",10,"#394A59"));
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
            Box("Бой и итоги",ProjectNote("«Начать бой» рассчитает события до автопаузы или завершения. «Один шаг» остановит игру на следующей отметке времени. На паузе доступны решения ГМа. Расчёт на паузе хранится до закрытия программы. Готовые варианты остаются в «Боях». Для статистики выбирается один вариант. Перенос в карточки состава запрашивает отдельное подтверждение."),"\uE81C"),
            Box("Клавиатура",Stack(ProjectNote("Ctrl+K   Поиск      ·      Ctrl+N   Создать      ·      Ctrl+O   Открыть файл      ·      Ctrl+Enter   Начать бой"),
                ProjectNote("Alt+← / →   История      ·      Ctrl+B   Навигатор      ·      Ctrl+Alt+I   Свойства или журнал").Gap(0,7),
                ProjectNote("Ctrl+S   Сохранить      ·      Ctrl+Z / Y   Отменить или повторить сохранённую правку текущего сценария").Gap(0,7),
                ProjectNote("В редакторе списка   ·   Ins   Добавить      ·      Ctrl+D   Дублировать      ·      F2   Изменить имя").Gap(0,7),
                ShowTips().Gap(0,8)),"\uE765"),
            Label("Echelon Commander  ·  MP 0.2.2  ·  Движок "+Battle.Version,12,Muted));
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
