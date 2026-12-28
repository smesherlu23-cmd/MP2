using System.Windows.Input;

namespace MP.Desktop;

internal sealed partial class MainWindow
{
    private sealed record CatalogItem(string Section,string Key,string Title,string Detail,string Meta,string Page,
        string Icon,int? Index=null,long? Run=null,Scenario? Example=null,string? Group=null)
    {
        public bool Matches(string query)=>string.IsNullOrEmpty(query) ||
            $"{Title} {Detail} {Meta} {Group}".Contains(query,StringComparison.OrdinalIgnoreCase);
    }

    private List<CatalogItem> Objects()
    {
        var list=new List<CatalogItem>();
        var draft=data.Draft;
        string Prefix(string id)=>Files.Write(new[]{draft.Id,id});
        var saved=data.Store.OtherScenarios();
        void ScenarioRow(string name,string state,Scenario? content,Scenario? example=null)
        {
            string note=content==null?"Сохранён в проекте":$"{SizeText(content)}  ·  {Duration(content.LimitSeconds)}";
            list.Add(new("scenarios","scenario:"+name,name,note,state,
                "review","\uE8A5",Example:example,Group:example!=null?"Примеры":"Мои сценарии"));
        }
        ScenarioRow(draft.Id,"Открыт",draft);
        foreach (var name in saved) ScenarioRow(name,"Сохранён",null);
        foreach (var s in data.Templates.Values.OrderBy(x=>Counts(x).People))
            if (s.Id!=draft.Id && !saved.Contains(s.Id)) ScenarioRow(s.Id,"Пример",s,s);
        if (data.Active is {} active)
            list.Add(new("archive","live",draft.Id,Time(active.TimeMs),"На паузе","report","\uE768"));
        using var store=data.Store.OpenArchive();
        foreach (var r in store.List().Reverse())
            list.Add(new("archive","battle:"+r.Id,r.Battle+"  ·  №"+r.Id,Time(r.TimeMs),r.Selected?"В статистике":"Пробный",
                "report","\uE81C",Run:r.Id));
        var models=draft.Rules.Models.ToDictionary(m=>m.Id);
        var totals=new Dictionary<string,int>();
        foreach (var (group,i) in draft.Groups.Select((g,i)=>(g,i)))
        {
            foreach (var b in group.Units)
            {
                totals[b.Model]=totals.GetValueOrDefault(b.Model)+b.Count;
                var model=models[b.Model];
                if (model.CrewModel is {} crew)
                    totals[crew]=totals.GetValueOrDefault(crew)+model.CrewCount*b.Count;
            }
            int people=group.Units.Sum(b=>b.Count*(models[b.Model].Kind==Kind.Person?1:models[b.Model].CrewCount));
            int vehicles=group.Units.Where(b=>models[b.Model].Kind==Kind.Vehicle).Sum(b=>b.Count);
            var team=string.Join("  /  ",new[]{group.Side,group.Player,group.Detachment}.Where(x=>!string.IsNullOrEmpty(x)).Distinct());
            list.Add(new("forces","force:"+Prefix(group.Id),group.Id,team+"  ·  "+group.Point,
                $"{people} чел."+(vehicles>0?$"  ·  {vehicles} ед.":""),"groups","\uE716",i,Group:group.Side));
        }
        foreach (var (m,i) in draft.Rules.Models.Select((m,i)=>(m,i)))
        {
            int count=totals.GetValueOrDefault(m.Id);
            list.Add(new("units","model:"+Prefix(m.Id),m.Id,m.Equipment??(m.Kind==Kind.Person?"Боец":$"Экипаж  ·  {m.CrewCount} чел."),
                count.ToString(),"models",m.Kind==Kind.Person?"\uE77B":"\uE804",i,Group:m.Kind==Kind.Person?"Бойцы":"Техника"));
        }
        var rules=draft.Rules;
        list.Add(new("rulesets","rules:"+draft.Id,draft.Id,"Открытый сценарий",$"d{rules.Dice}  ·  {rules.Influence} %","rules","\uE82D"));
        foreach (var name in saved) list.Add(new("rulesets","rules:"+name,name,"Сохранённый сценарий","Из проекта","rules","\uE82D"));
        return list;
    }

    private string? ActiveKey(IEnumerable<CatalogItem> all)
    {
        if (IsBattle) return data.Active!=null?"live":"battle:"+data.RunId;
        if (current=="review") return "scenario:"+data.Draft.Id;
        return editor==null?null:all.FirstOrDefault(x=>x.Page==current && (x.Index==null || x.Index==editor.SelectedIndex))?.Key;
    }

    private Scenario ReadItem(CatalogItem item)=>item.Example??(item.Title==data.Draft.Id?data.Draft:data.Store.ReadScenario(item.Title));

    private void OpenObject(CatalogItem item)
    {
        if (data.Active!=null && item.Key!="live") return;
        if (item.Run is long id) { OpenVariant(id); return; }
        if (item.Section is "scenarios" or "rulesets")
        {
            var source=ReadItem(item);
            if (!CommitCurrent()) return;
            if (item.Example!=null)
            {
                if (data.Draft.Id==source.Id || data.Store.OtherScenarios().Contains(source.Id))
                { NewBattle(source); return; }
                Activate(source with { Rules=source.Rules with { Dice=data.Draft.Rules.Dice, Influence=data.Draft.Rules.Influence } });
            }
            else if (!ReferenceEquals(source,data.Draft) && data.Store.OtherScenarios().Contains(item.Title))
                Activate(data.Store.ReadScenario(item.Title));
        }
        ShowPage(item.Page,index:item.Index);
    }

    private void ToggleFavorite(CatalogItem item)
    {
        if (!prefs.Stars.Remove(item.Key)) prefs.Stars.Add(item.Key);
        SavePrefs();
        UpdateRail();
        if (current==item.Section && current!="archive") ShowPage(current);
    }

    private void QuickLook(CatalogItem item)
    {
        var win=Dialog("Быстрый просмотр");
        var details=Stack(Label(sections[item.Section],13,Steel,true),Label(item.Title,21,Ink,true).Gap(0,5),
            ProjectNote(item.Detail+"   ·   "+item.Meta).Gap(0,8,0,13));
        if (item.Section is "scenarios" or "rulesets")
        {
            var s=ReadItem(item);
            if (item.Section=="rulesets") details.Children.Add(ProjectNote($"Кубик d{s.Rules.Dice}   ·   Влияние {s.Rules.Influence}%   ·   Шаблонов {s.Rules.Models.Length}"));
            details.Children.Add(ProjectNote($"{Duration(s.LimitSeconds)}   ·   {SizeText(s)}   ·   Групп — {s.Groups.Length}"));
            details.Children.Add(ProjectNote(string.Join("   /   ",s.Groups.Select(g=>g.Side).Distinct())).Gap(0,6));
            details.Children.Add(ProjectNote(string.Join("   →   ",s.Points.Take(8).Select(p=>p.Id))).Gap(0,6));
        }
        if (item.Section=="forces" && item.Index is int i)
            details.Children.Add(ProjectNote(string.Join("\n",data.Draft.Groups[i].Units.Select(u=>$"{u.Model}    × {u.Count}"))));
        if (item.Section=="units" && item.Index is int n)
        {
            var m=data.Draft.Rules.Models[n];
            details.Children.Add(ProjectNote($"Боезапас {m.Ammo}   ·   Защита {m.Protection}   ·   Скорость {m.Speed} м/с"));
        }
        var close=Btn("Закрыть",()=>win.DialogResult=false);
        close.IsCancel=true;
        var open=Btn("Открыть",()=>win.DialogResult=true,true);
        open.IsDefault=true;
        var scroll=Scroll(details);
        scroll.MaxHeight=320;
        win.Content=Stack(scroll,Split(close,open).Gap(0,16)).Gap(22,22,22,22);
        ((FrameworkElement)win.Content).Width=405;
        win.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Space) win.DialogResult=false;};
        if (win.ShowDialog()==true) OpenObject(item);
    }

    private void Duplicate(CatalogItem item)
    {
        if (item.Section=="scenarios")
        {
            var s=ReadItem(item);
            if (!CommitCurrent()) return;
            if (item.Title==data.Draft.Id) s=data.Draft;
            var used=data.Store.OtherScenarios().Append(data.Draft.Id).ToHashSet();
            using var db=data.Store.OpenArchive();
            used.UnionWith(db.List().Select(r=>r.Battle));
            string name=s.Id+" · копия";
            for (int i=2;used.Contains(name);i++) name=s.Id+" · копия "+i;
            Activate(s with {Id=name});
            ShowPage("review");
            return;
        }
        OpenObject(item);
        if (current==item.Page && editor!=null && editor.SelectedIndex==item.Index) editor.AddRecord(true);
    }

    private void Rename(CatalogItem item)
    {
        OpenObject(item);
        if (item.Section=="scenarios" && page.Child is ReviewPage view && view.FindName("ReviewTitle") is TextBox title)
        { title.Focus(); title.SelectAll(); }
        else if (current==item.Page && editor!=null) editor.BeginEdit();
    }

    private void BindObject(Button b,CatalogItem item)
    {
        if (item.Key=="live") return;
        var list=new ContextMenu();
        Command(list,"Открыть",()=>OpenObject(item),"Enter");
        if (item.Section=="units" && item.Index is int sample)
            Command(list,"Конструктор бойцов…",()=>OpenDesigner(sample));
        Command(list,"Быстрый просмотр",()=>QuickLook(item),"Пробел");
        if (item.Section is "scenarios" or "forces" or "units")
        {
            Command(list,"Переименовать",()=>Rename(item),"F2");
            Command(list,"Дублировать",()=>Duplicate(item),"Ctrl+D");
        }
        var pin=new MenuItem();
        list.Opened+=(_,_)=>pin.Header=prefs.Stars.Contains(item.Key)?"Убрать из избранного":"В избранное";
        pin.Click+=(_,_)=>Guard(()=>ToggleFavorite(item));
        list.Items.Add(pin);
        b.ContextMenu=list;
        b.PreviewKeyDown+=(_,e)=>
        {
            if (e.Key==Key.Space) Guard(()=>QuickLook(item));
            else if (e.Key==Key.Enter) Guard(()=>OpenObject(item));
            else if (item.Section is not ("scenarios" or "forces" or "units")) return;
            else if (e.Key==Key.D && Keyboard.Modifiers==ModifierKeys.Control) Guard(()=>Duplicate(item));
            else if (e.Key==Key.F2) Guard(()=>Rename(item));
            else return;
            e.Handled=true;
        };
    }

    private FrameworkElement Catalogue(string section)
    {
        var items=Objects().Where(o=>o.Section==section).ToArray();
        var actions=section switch
        {
            "scenarios"=>Row(Btn("Открыть файл…",Open),Space(7),Btn("Новый сценарий",()=>NewBattle(),true,"\uE710")),
            "forces"=>Row(Btn("Состав проекта",()=>ShowPage("roster")),Space(7),Btn("Новые силы",()=>ShowPage("groups",add:true),true,"\uE710")),
            "units"=>Row(Btn("Конструктор",()=>OpenDesigner()),Space(7),Btn("Оснащение",()=>ShowPage("gear")),Space(7),Btn("Новый шаблон",()=>ShowPage("models",add:true),true,"\uE710")),
            _=>Row(Btn("Открыть правила",()=>ShowPage("rules"),true))
        };
        var note=section switch
        {
            "scenarios"=>"Обстановка, силы сторон, задачи и план боя",
            "forces"=>data.Draft.Id+"   ·   Состав и размещение подразделений",
            "units"=>data.Draft.Id+"   ·   Образцы бойцов и машин для сборки подразделений",
            _=>"У каждого сценария свой набор. Выбор строки откроет его для правки."
        };
        var search=Input("",235);
        search.ToolTip="Поиск по названию и свойствам";
        var count=Label("",13,Muted);
        var header=Stack(Split(Stack(Label(sections[section],22,Ink,true),Label(note,13,Muted).Gap(0,4)),actions),
            Row(Icon("\uE721",Muted,14),Space(9),Label("Поиск",13,Muted),Space(8),search,Space(13),count).Gap(0,16,0,14));
        if (section=="rulesets")
        {
            var rules=data.Draft.Rules;
            var links=Row(LinkButton($"Оснащение  ·  {rules.Catalogue?.Length??0}",()=>ShowPage("gear")),Space(9),
                LinkButton($"Застройка  ·  {rules.Districts?.Length??0}",()=>ShowPage("districts")),Space(9),
                LinkButton($"Поддержка  ·  {rules.Support?.Length??0}",()=>ShowPage("profiles")));
            header.Children.Add(PanelOf(Stack(Label(data.Draft.Id,14,Ink,true),links.Gap(0,4)),13).Gap(0,0,4,14));
        }
        var layout=new DockPanel();
        DockPanel.SetDock(header,Dock.Top);
        layout.Children.Add(header);
        var content=Stack();
        var scroll=Scroll(content);
        layout.Children.Add(scroll);
        Grid LineOf(FrameworkElement left,FrameworkElement center,FrameworkElement right,FrameworkElement tools)
        {
            var grid=new Grid();
            foreach (var w in new[]{new GridLength(1,GridUnitType.Star),new GridLength(1.05,GridUnitType.Star),new GridLength(134),new GridLength(120)})
                grid.ColumnDefinitions.Add(new ColumnDefinition{Width=w});
            foreach(var cell in new[]{left,center,right,tools})
            {
                Grid.SetColumn(cell,grid.Children.Count);
                grid.Children.Add(cell);
            }
            return grid;
        }
        void Fill()
        {
            content.Children.Clear();
            var matches=items.Where(o=>o.Matches(search.Text.Trim())).ToArray();
            count.Text=$"{matches.Length} из {items.Length}";
            if (matches.Length==0)
            {
                content.Children.Add(ProjectEmpty("\uE721","Ничего не найдено","Уточните запрос или очистите поле поиска.","Очистить",search.Clear));
                return;
            }
            foreach (var group in matches.GroupBy(o=>o.Group))
            {
                if (group.Key!=null) content.Children.Add(Row(Label(group.Key,14,Ink,true),Space(8),Label(group.Count().ToString(),12,Muted)).Gap(1,4,0,8));
                var (second,third)=section switch
                {
                    "scenarios"=>("Состав и время","Статус"),"forces"=>("Подчинение и точка","Численность"),
                    "units"=>("Оснащение","В группах"),_=>("Сценарий","Параметры")
                };
                var rows=Stack(LineOf(Label("Название",12,Muted,true),Label(second,12,Muted,true),Label(third,12,Muted,true),Space()).Gap(13,9,10,9));
                foreach (var item in group)
                {
                    var name=new DockPanel();
                    name.Children.Add(Icon(item.Icon,Steel,15).Gap(0,0,8));
                    if (prefs.Stars.Contains(item.Key)) name.Children.Add(Icon("\uE735",Accent,13).Gap(0,0,6));
                    name.Children.Add(Label(item.Title,14,Blue,true));
                    var open=Flat(item.Title,name,()=>OpenObject(item));
                    open.Padding=new(0,7,5,7);
                    BindObject(open,item);
                    var more=Tool("Действия","\uE712",()=>
                    {
                        open.ContextMenu.PlacementTarget=open;
                        open.ContextMenu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;
                        open.ContextMenu.IsOpen=true;
                    });
                    var buttons=Row(LinkButton("Открыть",()=>OpenObject(item)),Space(6),more);
                    var details=Label(item.Detail,13,Muted).Gap(0,0,10);
                    details.ToolTip=item.Detail;
                    var row=LineOf(open,details,Label(item.Meta,13,item.Meta=="Открыт"?Teal:Muted),buttons);
                    row.ContextMenu=open.ContextMenu;
                    row.MouseLeftButtonDown+=(_,e)=>{if(e.ClickCount==2) Guard(()=>OpenObject(item));};
                    rows.Children.Add(new Border { Background=ColorOf(Line),Height=1 });
                    rows.Children.Add(row.Gap(13,4,10,4));
                }
                content.Children.Add(PanelOf(rows,0).Gap(0,0,4,17));
            }
        }
        search.TextChanged+=(_,_)=>Fill();
        layout.PreviewKeyDown+=(_,e)=>{
            if (e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control) { search.Focus();search.SelectAll();e.Handled=true; }
            if (e.Key==Key.Escape && search.IsFocused) { search.Clear(); e.Handled=true; }
        };
        search.KeyDown+=(_,e)=>{
            if (e.Key==Key.Enter && items.FirstOrDefault(x=>x.Matches(search.Text.Trim())) is {} first)
            { e.Handled=true; Guard(()=>OpenObject(first)); }
        };
        Fill();
        return layout;
    }

    private FrameworkElement SearchPanel(Window win,Action<Action> choose)
    {
        var search=Input("",double.NaN);
        var items=Objects().Select(item=>(item.Title,Note:sections[item.Section]+"  ·  "+item.Detail,Open:(Action)(()=>OpenObject(item)))).ToList();
        foreach (var pair in sections.Concat(forms))
            if (pair.Key is not ("journal" or "report") || data.Last!=null)
                items.Add((pair.Value,forms.ContainsKey(pair.Key)?"Раздел сценария":"Перейти",()=>ShowPage(pair.Key)));
        foreach(var (p,i) in data.Draft.Points.Select((p,i)=>(p,i)))
            items.Add((p.Id,"Участок  ·  "+p.Terrain,()=>ShowPage("field",index:i)));
        foreach(var (p,i) in (data.Draft.Rules.Catalogue??[]).Select((p,i)=>(p,i)))
            items.Add((p.Id,"Оснащение",()=>ShowPage("gear",index:i)));
        foreach(var (p,i) in data.Draft.Objectives.Select((p,i)=>(p,i)))
            items.Add((p.Id,"Задача  ·  "+p.Side,()=>ShowPage("goals",index:i)));
        items.Add(("Схема сценария","Команда",OpenMapEditor));
        items.Add(("Конструктор бойцов","Команда",()=>OpenDesigner()));
        items.Add(("Редактор правил","Команда",OpenRuleStudio));
        items.Add(("Сравнить варианты","Команда",()=>CompareVariants()));
        items.Add(("Вид экрана боя","Команда",BoardOptions));
        items.Add(("Создать сценарий","Команда",()=>NewBattle()));
        items.Add(("Открыть файл…","Команда",Open));
        items.Add(("Общая статистика","Команда",Statistics));
        if (data.Active!=null) items=[("Бой на паузе","Вернуться к расчёту",()=>ShowPage("report")),("Журнал","События боя",()=>ShowPage("journal"))];
        var list=new ListBox { Height=320,BorderThickness=new(0),Background=ColorOf(Paper),HorizontalContentAlignment=HorizontalAlignment.Stretch };
        ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
        void Fill()
        {
            list.Items.Clear();
            var query=search.Text.Trim();
            foreach(var row in items.Where(i=>(i.Title+" "+i.Note).Contains(query,StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(i=>i.Title.StartsWith(query,StringComparison.OrdinalIgnoreCase)).Take(65))
            {
                var note=Label(row.Note,12,Muted);
                note.MaxWidth=265;
                list.Items.Add(new ListBoxItem { Content=Split(Label(row.Title,14),note),Tag=row.Open,Padding=new(10,7,10,7) });
            }
            if (list.Items.Count>0) list.SelectedIndex=0;
            else list.Items.Add(new ListBoxItem { Content=Label("Ничего не найдено",13,Muted),IsEnabled=false });
        }
        void Go()
        {
            if (list.SelectedItem is not ListBoxItem {Tag:Action open}) return;
            choose(open);
            win.DialogResult=true;
        }
        search.TextChanged+=(_,_)=>Fill();
        win.PreviewKeyDown+=(_,e)=>{
            if (e.Key==Key.Enter) Go();
            else if (e.Key==Key.Escape) win.DialogResult=false;
            else if (e.Key is Key.Up or Key.Down)
            {
                list.SelectedIndex=Math.Clamp(list.SelectedIndex+(e.Key==Key.Down?1:-1),0,list.Items.Count-1);
                list.ScrollIntoView(list.SelectedItem);
            }
            else return;
            e.Handled=true;
        };
        list.MouseLeftButtonUp+=(_,e)=>{ if(e.OriginalSource is DependencyObject origin && ItemsControl.ContainerFromElement(list,origin) is ListBoxItem) Go(); };
        win.Loaded+=(_,_)=>search.Focus();
        Fill();
        var body=Stack(Label("Найти объект или команду",16,Ink,true),search.Gap(0,12,0,10),list,
            Label("↑ ↓   Выбрать     ·     Enter   Открыть     ·     Esc   Закрыть",12,Muted).Gap(0,9));
        body.Width=570;
        return body.Gap(18,18,18,18);
    }

    private void SearchAll()
    {
        var win=Dialog("Поиск");
        Action? open=null;
        win.Content=SearchPanel(win,action=>open=action);
        if (win.ShowDialog()==true) open?.Invoke();
    }
}
