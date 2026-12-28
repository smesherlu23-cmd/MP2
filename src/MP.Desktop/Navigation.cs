using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Shell;

namespace MP.Desktop;

internal sealed partial class MainWindow
{
    private readonly Border rail=new() { Background=ColorOf(Surface2),BorderBrush=ColorOf(Line),BorderThickness=new(0,0,1,0) };
    private readonly DockPanel toolsBar=new();
    private readonly StackPanel menu=new();
    private readonly TextBlock crumb=Label("",14,Ink,true);
    private readonly TextBlock pathLabel=Label("",12,Muted);
    private Button back=null!, next=null!, undo=null!, redo=null!, create=null!, find=null!, expand=null!;
    private readonly Border commands=new();
    private readonly List<Place> trail=[];
    private int cursor=-1;
    private bool jumping;
    private sealed record Place(string Page,string? Scenario,int? Index,long? Run);
    private bool IsBattle=>current is "report" or "journal";
    private sealed record Preferences
    {
        public List<string> Stars {get;init;}=[];
        public List<string> Recent {get;init;}=[];
        public List<string> Open {get;init;}=[];
        public bool Light {get;set;}=true;
        public int JournalDock {get;set;}
        public bool ShowJournal {get;set;}=true;
        public double JournalHeight {get;set;}=270;
        public double JournalWidth {get;set;}=370;
        public int Summary {get;set;}
        public int PauseView {get;set;}
        public bool Tips {get;set;}=true;
        public bool HideSide {get;set;}
        public double SideWidth {get;set;}=253;
        public double Zoom {get;set;}=1;
    }
    private Preferences prefs=new();
    private string SettingsPath=>Path.Combine(folder,"desktop.json");
    private void SavePrefs()
    {
        try
        {
            File.WriteAllText(SettingsPath+".tmp",Files.Write(prefs));
            File.Move(SettingsPath+".tmp",SettingsPath,true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { notice.Text="Не удалось сохранить настройки окна. "+ex.Message; }
    }

    private static Button Flat(string name,FrameworkElement visual,Action run)
    {
        var b=Btn(name,run);
        b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        b.BorderThickness=new Thickness(0);
        b.Padding=new Thickness(6,4,6,4);
        b.Background=Brushes.Transparent;
        b.Content=visual;
        b.ToolTip=name;
        WindowChrome.SetIsHitTestVisibleInChrome(b,true);
        return b;
    }

    private static Button Tool(string name,string glyph,Action run,int size=15)
    {
        var b=Flat(name,Icon(glyph,Muted,size),run);
        b.HorizontalContentAlignment=HorizontalAlignment.Center;
        b.Width=31;
        b.Height=29;
        b.Padding=new Thickness(0);
        return b;
    }

    private Button SideToggle(string caption)
    {
        var b=Tool(caption,"",ToggleRail);
        b.Content=new System.Windows.Shapes.Path
        {
            Data=Geometry.Parse("M2,1 H15 Q17,1 17,3 V12 Q17,14 15,14 H2 Q0,14 0,12 V3 Q0,1 2,1 Z M6,1 V14"),
            Stroke=ColorOf(Muted), StrokeThickness=1.35
        };
        return b;
    }

    private static void Command(ContextMenu list,string title,Action action,string shortcut="",bool enabled=true)
    {
        var item=new MenuItem{Header=title,InputGestureText=shortcut,IsEnabled=enabled};
        item.Click+=(_,_)=>Guard(action);
        list.Items.Add(item);
    }
    private static ContextMenu PopupAt(FrameworkElement owner)=>new(){PlacementTarget=owner,Placement=PlacementMode.Bottom,MinWidth=185};
    private void BuildChrome()
    {
        if (File.Exists(SettingsPath))
        {
            try { prefs=Files.Read<Preferences>(File.ReadAllText(SettingsPath)); }
            catch (Exception e) when (e is IOException or System.Text.Json.JsonException or UnauthorizedAccessException)
            { prefs=new(); }
        }
        Theme.SetLight(prefs.Light);
        WindowChrome.SetWindowChrome(this,new WindowChrome { CaptionHeight=51, GlassFrameThickness=new(0),
            CornerRadius=new(0), UseAeroCaptionButtons=false, ResizeBorderThickness=new(5) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width=new(253) });
        root.ColumnDefinitions.Add(new ColumnDefinition());
        root.Children.Add(rail);
        var side=new DockPanel();
        rail.Child=side;
        var image=new Image { Source=new BitmapImage(new Uri("pack://application:,,,/Echelon.png")),Width=23,Height=23,Clip=new RectangleGeometry(new Rect(0,0,23,23),5,5) };
        
        var brand=new DockPanel();
        var brandName=Label("Echelon Commander",13,Ink,true);
        brand.Children.Add(image.Gap(0,0,8));
        brand.Children.Add(brandName);
        var logo=Flat("Главное",brand,()=>ShowPage("home"));
        var sideHead=Split(logo,SideToggle("Скрыть боковую панель (Ctrl+B)")).Gap(9,0,8);
        sideHead.Height=52;
        DockPanel.SetDock(sideHead,Dock.Top);
        side.Children.Add(sideHead);
        var bottom=Stack().Gap(9,5,9,10);
        DockPanel.SetDock(bottom,Dock.Bottom);
        side.Children.Add(bottom);
        side.Children.Add(Scroll(menu));
        var handle=new FrameworkElementFactory(typeof(Border));
        handle.SetValue(Border.BackgroundProperty,Brushes.Transparent);
        var grip=new Thumb { Width=5,HorizontalAlignment=HorizontalAlignment.Right,Cursor=Cursors.SizeWE,
            Template=new ControlTemplate(typeof(Thumb)){VisualTree=handle} };
        grip.DragDelta+=(_,e)=>{prefs.SideWidth=Math.Clamp(rail.ActualWidth+e.HorizontalChange,200,415); Fit();};
        grip.DragCompleted+=(_,_)=>SavePrefs();
        grip.MouseDoubleClick+=(_,_)=>{prefs.SideWidth=253; Fit(); SavePrefs();};
        root.Children.Add(grip);

        var body=new DockPanel();
        Grid.SetColumn(body,1);
        root.Children.Add(body);
        var header=new Border { Height=52,Background=ColorOf(Surface),BorderBrush=ColorOf(Line),BorderThickness=new(0,0,0,1) };
        DockPanel.SetDock(header,Dock.Top);
        body.Children.Add(header);
        void Maximize()=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;
        var min=Tool("Свернуть","\uE921",()=>WindowState=WindowState.Minimized,11);
        var max=Tool("Развернуть","\uE922",Maximize,11);
        var close=Tool("Закрыть","\uE8BB",Close,11);
        foreach (var b in new[]{min,max,close}) { b.Width=38; b.Height=34; }
        StateChanged+=(_,_)=>{
            max.Content=Icon(WindowState==WindowState.Maximized?"\uE923":"\uE922",Muted,11);
            root.Margin=WindowState==WindowState.Maximized?SystemParameters.WindowResizeBorderThickness:new Thickness(0);
        };
        header.Child=Split(toolsBar,Row(min,max,close).Gap(8,0,5));
        expand=SideToggle("Показать боковую панель (Ctrl+B)");
        back=Tool("Назад (Alt+←)","\uE76B",()=>Travel(false));
        next=Tool("Вперёд (Alt+→)","\uE76C",()=>Travel(true));
        var arrows=Row(expand,back,next).Gap(9,0,7);
        toolsBar.Children.Add(arrows);
        undo=Tool("Отменить правку (Ctrl+Z)","\uE7A7",()=>Undo(false));
        redo=Tool("Повторить правку (Ctrl+Y)","\uE7A6",()=>Undo(true));
        create=Btn("Создать",CreateMenu,false,"\uE710");
        find=Tool("Найти (Ctrl+K)","\uE721",SearchAll);
        Button options=null!;
        options=Tool("Меню программы","\uE700",()=>AppMenu(options));
        Button themeButton=null!;
        void SetTheme()
        {
            Theme.SetLight(prefs.Light);
            themeButton.Content=Icon(prefs.Light?"\uE708":"\uE706",Muted);
            themeButton.ToolTip=prefs.Light?"Включить тёмную тему":"Включить светлую тему";
        }
        themeButton=Tool("Переключить тему","",()=>{ prefs.Light=!prefs.Light; SetTheme(); SavePrefs(); });
        SetTheme();
        var buttons=Row(commands,create,Space(5),undo,redo,find,themeButton,options);
        WindowChrome.SetIsHitTestVisibleInChrome(buttons,true);
        DockPanel.SetDock(buttons,Dock.Right);
        toolsBar.Children.Add(buttons);
        var route=Stack(crumb,pathLabel).Gap(0,0,5);
        route.VerticalAlignment=VerticalAlignment.Center;
        toolsBar.Children.Add(route);
        var footer=Split(notice,interrupt).Gap(20,0,20,0);
        notice.TextWrapping=TextWrapping.Wrap;
        notice.SizeChanged+=(_,_)=>footer.Margin=new Thickness(20,0,20,notice.Text.Length>0?7:0);
        DockPanel.SetDock(footer,Dock.Bottom);
        body.Children.Add(footer);
        body.Children.Add(page);
        page.Margin=new(24,18,24,16);
        root.SizeChanged+=(_,_)=>Fit();
        body.SizeChanged+=(_,_)=>{
            bool compact=body.ActualWidth<930;
            page.Margin=compact?new(14,12,14,10):new(24,18,24,16);
            find.Width=compact?31:134;
            find.Content=compact?Icon("\uE721",Muted,15):PanelOf(
                Row(Icon("\uE721",Muted,13),Space(6),Label("Поиск",12,Muted),Space(16),Label("Ctrl+K",12,Muted)),6,Surface2,6);
        };
        prefs.Zoom=Math.Clamp(prefs.Zoom,.8,2);
        void SetScale(double width,double height)
        {
            double z=Math.Min(prefs.Zoom,Math.Max(1,Math.Min(width/805,height/545)));
            if (root.LayoutTransform is not ScaleTransform previous || Math.Abs(previous.ScaleX-z)>.001)
                root.LayoutTransform=new ScaleTransform(z,z);
        }
        SetScale(Width,Height);
        SizeChanged+=(_,e)=>SetScale(e.NewSize.Width,e.NewSize.Height);
        void Fit()
        {
            var width=root.ActualWidth;
            bool overlay=sideOverlay && (IsBattle || width<986);
            bool hidden=data.Active!=null || !overlay && (prefs.HideSide || width<986 || IsBattle);
            expand.Visibility=hidden && data.Active==null?Visibility.Visible:Visibility.Collapsed;
            rail.Visibility=grip.Visibility=hidden?Visibility.Collapsed:Visibility.Visible;
            double size=Math.Clamp(prefs.SideWidth,200,Math.Max(200,width-805));
            brandName.Text=size<220?"Echelon":"Echelon Commander";
            root.ColumnDefinitions[0].Width=new(hidden || overlay ? 0:size);
            Grid.SetColumnSpan(rail,overlay?2:1);
            rail.HorizontalAlignment=overlay?HorizontalAlignment.Left:HorizontalAlignment.Stretch;
            rail.Width=overlay?250:double.NaN;
            Panel.SetZIndex(rail,2);
            Panel.SetZIndex(grip,3);
            bottom.Children.Clear();
            bottom.Children.Add(new Border {Background=ColorOf(Line),Height=1}.Gap(5,0,5,6));
            bottom.Children.Add(NavLink("help","\uE897"));
            bottom.Children.Add(NavLink("project","\uE713"));
        }
        fitRail=Fit;
        Fit();
    }

    private bool sideOverlay;
    private Action fitRail=null!;
    private void ToggleRail()
    {
        if (data.Active!=null) return;
        if (IsBattle || root.ActualWidth<986) { sideOverlay=!sideOverlay; }
        else { sideOverlay=false; prefs.HideSide=!prefs.HideSide; }
        fitRail();
        SavePrefs();
    }

    private void Zoom(double delta)
    {
        double max=Math.Max(1,Math.Min(ActualWidth/805,ActualHeight/545));
        prefs.Zoom=delta==0?1:Math.Clamp(Math.Round(prefs.Zoom+delta,1),.8,Math.Min(2,max));
        root.LayoutTransform=new ScaleTransform(prefs.Zoom,prefs.Zoom);
        notice.Text=$"Масштаб {prefs.Zoom:P0}";
        SavePrefs();
    }

    private void CreateMenu()
    {
        var list=PopupAt(create);
        Command(list,"Новый сценарий…",()=>NewBattle(),"Ctrl+N");
        Command(list,"Новые силы",()=>ShowPage("groups",add:true));
        Command(list,"Новый шаблон",()=>ShowPage("models",add:true));
        Command(list,"Новое оснащение",()=>ShowPage("gear",add:true));
        Command(list,"Новый участок боя",()=>ShowPage("field",add:true));
        Command(list,"Новый приказ",()=>ShowPage("orders",add:true));
        Command(list,"Новая задача",()=>ShowPage("goals",add:true));
        list.IsOpen=true;
    }

    private void AppMenu(Button owner)
    {
        var list=PopupAt(owner);
        Command(list,"Открыть сценарий…",Open,"Ctrl+O",data.Active==null);
        Command(list,"Сохранить копию JSON…",SaveCopy);
        Command(list,"Найти…",SearchAll,"Ctrl+K");
        list.Items.Add(new Separator());
        Command(list,rail.IsVisible?"Скрыть боковую панель":"Показать боковую панель",ToggleRail,"Ctrl+B",data.Active==null);
        Command(list,"Увеличить",()=>Zoom(.1),"Ctrl++");
        Command(list,"Уменьшить",()=>Zoom(-.1),"Ctrl+−");
        Command(list,"Сбросить масштаб",()=>Zoom(0),"Ctrl+0");
        list.Items.Add(new Separator());
        Command(list,"Вид экрана боя…",BoardOptions);
        Command(list,"Схема сценария…",OpenMapEditor,enabled:data.Active==null);
        Command(list,"Конструктор бойцов…",()=>OpenDesigner(),enabled:data.Active==null);
        Command(list,"Сравнить варианты…",()=>CompareVariants(data.RunId),enabled:data.Active==null);
        Command(list,"Общая статистика",Statistics,enabled:data.Active==null);
        Command(list,"Проект и резервные копии",()=>ShowPage("project"),enabled:data.Active==null);
        Command(list,"Справка",()=>ShowPage("help"),enabled:data.Active==null);
        list.IsOpen=true;
    }

    private static string SectionOf(string id)=>id switch
    {
        "report" or "journal"=>"archive",
        "groups" or "personal" or "transfer"=>"forces",
        "models"=>"units",
        "rules" or "gear" or "profiles" or "districts"=>"rulesets",
        "roster"=>"project",
        "review"=>"scenarios",
        _ when forms.ContainsKey(id)=>"scenarios",
        _=>id
    };

    private void ResetNavigation()
    {
        trail.Clear();
        cursor=-1;
        prefs.Recent.Clear();
        prefs.Stars.Clear();
        SavePrefs();
    }

    private void Remember()
    {
        if (jumping) return;
        var location=new Place(current,editor!=null||current is "review" or "forces" or "units" or "rulesets"?data.Draft.Id:null,
            editor?.SelectedIndex,IsBattle?data.RunId:null);
        if (cursor>=0 && trail[cursor]==location) return;
        if (cursor+1<trail.Count) trail.RemoveRange(cursor+1,trail.Count-cursor-1);
        trail.Add(location);
        if (trail.Count>100) trail.RemoveAt(0);
        cursor=trail.Count-1;
    }

    private int Destination(bool forward)
    {
        int step=forward?1:-1;
        for (int i=cursor+step;i>=0 && i<trail.Count;i+=step)
        {
            var p=trail[i];
            if (data.Active!=null && (p.Page is not ("report" or "journal") || p.Run!=null)) continue;
            if (p.Page is "report" or "journal" && p.Run==null && data.Active==null) continue;
            if (p.Scenario!=null && p.Scenario!=data.Draft.Id && !data.Store.OtherScenarios().Contains(p.Scenario)) continue;
            return i;
        }
        return -1;
    }

    private void Travel(bool forward)
    {
        if (activeRun!=null || !CommitCurrent()) return;
        int target=Destination(forward);
        if (target<0) return;
        var previous=trail[target];
        jumping=true;
        try
        {
            if (previous.Scenario!=null && previous.Scenario!=data.Draft.Id)
                Activate(data.Store.ReadScenario(previous.Scenario));
            if (previous.Run is long id && data.RunId!=id)
            {
                data.Variant(id);
                ResetReportFilters();
            }
            ShowPage(previous.Page,index:previous.Index);
            if (current==previous.Page) cursor=target;
        }
        finally { jumping=false; UpdateRail(); }
    }

    private Button NavLink(string name,string icon)
    {
        var b=Flat(sections[name],Row(Icon(icon,Steel),Space(9),Label(sections[name],14,Ink,true)),()=>ShowPage(name));
        b.Padding=new Thickness(9,6,6,6);
        b.IsEnabled=data.Active==null;
        b.Background=name==SectionOf(current)?ColorOf(Selected):Brushes.Transparent;
        return b;
    }

    private void UpdateRail()
    {
        bool paused=data.Active!=null;
        if (sideOverlay) sideOverlay=false;
        fitRail();
        back.IsEnabled=Destination(false)>=0;
        next.IsEnabled=Destination(true)>=0;
        undo.IsEnabled=data.CanUndo;
        redo.IsEnabled=data.CanRedo;
        undo.Visibility=redo.Visibility=IsBattle?Visibility.Collapsed:Visibility.Visible;
        create.Visibility=paused?Visibility.Collapsed:Visibility.Visible;
        create.IsEnabled=!paused;
        crumb.Text=IsBattle ? data.Source.Id : editor!=null ? forms[current] : current=="review" ? data.Draft.Id : sections[current];
        crumb.ToolTip=crumb.Text;
        pathLabel.Text=editor!=null?$"{sections[SectionOf(current)]}  ›  {data.Draft.Id}":
            IsBattle ? "Бои  ›  "+(current=="journal"?"Журнал":paused?"На паузе":"Итоги") :
            current=="review"?"Сценарии":"";
        pathLabel.Visibility=pathLabel.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
        commands.Child=null;
        if (!paused && (IsBattle || current is "units" or "forces" or "rulesets"))
            commands.Child=LinkButton("К черновику",()=>ShowPage("review")).Gap(0,0,8);
        if (paused)
        {
            menu.Children.Clear();
            return;
        }
        var all=Objects();
        string? activeKey=ActiveKey(all);
        if (activeKey!=null && activeKey!="live" && prefs.Recent.FirstOrDefault()!=activeKey)
        {
            prefs.Recent.Remove(activeKey);
            prefs.Recent.Insert(0,activeKey);
            if (prefs.Recent.Count>8) prefs.Recent.RemoveAt(prefs.Recent.Count-1);
            SavePrefs();
        }
        menu.Children.Clear();
        menu.Margin=new Thickness(9,0,9,10);
        menu.Children.Add(NavLink("home","\uE80F"));
        void Heading(string label)=>menu.Children.Add(Label(label,12,Muted,true).Gap(9,15,0,5));
        bool highlighted=false;
        void RowOf(CatalogItem item,bool nested=false)
        {
            bool selected=item.Key==activeKey && !highlighted;
            highlighted|=selected;
            var title=Label(item.Title,13,Ink,selected);
            var contents=new DockPanel();
            contents.Children.Add(Icon(item.Icon,Steel,14).Gap(0,0,8));
            contents.Children.Add(title);
            var b=Flat(item.Title,contents,()=>OpenObject(item));
            b.ToolTip=item.Title+"\n"+item.Detail;
            b.Padding=new Thickness(nested?29:9,5,6,5);
            b.Background=selected?ColorOf(Selected):Brushes.Transparent;
            BindObject(b,item);
            menu.Children.Add(b);
        }
        void Section(string key,string icon,Action? plus)
        {
            var objects=all.Where(o=>o.Section==key).ToArray();
            bool open=prefs.Open.Contains(key);
            var arrow=Tool(open?"Свернуть":"Развернуть",open?"\uE70D":"\uE76C",()=>
            {
                if (!prefs.Open.Remove(key)) prefs.Open.Add(key);
                bool overlay=sideOverlay;
                SavePrefs(); UpdateRail();
                if (overlay) { sideOverlay=true; fitRail(); }
            },10);
            arrow.Width=21;
            var count=Label(objects.Length.ToString(),12,Muted);
            var title=new DockPanel();
            title.Children.Add(Icon(icon,Steel,16).Gap(0,0,9));
            title.Children.Add(Label(sections[key],14,Ink,true));
            var btn=Flat(sections[key],Split(title,count),()=>ShowPage(key));
            btn.Padding=new Thickness(3,5,4,5);
            var block=new DockPanel();
            block.Children.Add(arrow);
            var add=plus==null?Space(23):Tool("Создать · "+sections[key],"\uE710",plus,12);
            add.Width=23;
            DockPanel.SetDock(add,Dock.Right);
            block.Children.Add(add);
            block.Children.Add(btn);
            menu.Children.Add(new Border { CornerRadius=new(6),Child=block,
                Background=SectionOf(current)==key && (!open || !objects.Take(6).Any(i=>i.Key==activeKey))?ColorOf(Selected):Brushes.Transparent });
            if (!open) return;
            foreach (var item in objects.Take(6)) RowOf(item,true);
            if (objects.Length==0) menu.Children.Add(Label(key=="archive"?"Нет боёв":"Пусто",12,Muted).Gap(31,3,0,6));
            if (objects.Length>6)
            {
                var more=LinkButton($"Ещё {objects.Length-6}…",()=>ShowPage(key));
                more.HorizontalAlignment=HorizontalAlignment.Left;
                menu.Children.Add(more.Gap(21));
            }
        }
        void ShortList(string caption,List<string> keys)
        {
            var found=keys.Select(k=>all.FirstOrDefault(o=>o.Key==k)).OfType<CatalogItem>().ToArray();
            if (found.Length==0) return;
            Heading(caption);
            foreach (var item in found) RowOf(item);
        }
        void ActionRow(string title,string icon,Action run)
        {
            var b=Flat(title,Row(Icon(icon,Blue),Space(10),Label(title,14,Ink)),run);
            b.Padding=new Thickness(10,7,5,7);
            menu.Children.Add(b);
        }
        Heading("Проект");
        Section("scenarios","\uE8A5",()=>NewBattle());
        Route("roster","Постоянный состав","\uE77B");
        Heading("Подготовка");
        var active=Label(data.Draft.Id,14,Accent,true);
        var summary=Label($"{SizeText(data.Draft)}  ·  {Duration(data.Draft.LimitSeconds)}",12,Muted);
        var review=Flat(data.Draft.Id,Stack(active,summary.Gap(0,4)),()=>ShowPage("review"));
        review.ToolTip="Открыть подготовку  ·  "+data.Draft.Id;
        review.Padding=new Thickness(10,10,10,10);
        review.Background=ColorOf(current=="review"?Selected:Surface);
        menu.Children.Add(review.Gap(0,4,0,7));
        void Route(string id,string title,string glyph)
        {
            var b=Flat(title,Row(Icon(glyph,Steel),Space(10),Label(title,14,Ink,true)),()=>ShowPage(id));
            b.Padding=new Thickness(10,7,5,7);
            b.Background=current==id?ColorOf(Selected):Brushes.Transparent;
            menu.Children.Add(b);
        }
        ActionRow("Схема сценария","\uE707",OpenMapEditor);
        Route("field","Местность","\uE81E");
        Route("groups","Состав сторон","\uE716");
        ActionRow("Конструктор бойцов","\uE790",()=>OpenDesigner());
        Route("orders","Приказы и задачи","\uE8FD");
        Route("support","Поддержка","\uE90F");
        ActionRow("Редактор правил","\uE9E9",OpenRuleStudio);
        Heading("Бои и аналитика");
        Section("archive","\uE81C",null);
        ActionRow("Сравнить варианты","\uE8FD",()=>CompareVariants());
        ActionRow("Статистика","\uE9D2",Statistics);
        Heading("Библиотека");
        Route("forces","Каталог групп","\uE8FD");
        Section("units","\uE8A9",()=>ShowPage("models",add:true));
        Section("rulesets","\uE82D",null);
        ShortList("Избранное",prefs.Stars);
        ShortList("Недавние",prefs.Recent.Where(k=>k!=activeKey && !prefs.Stars.Contains(k)).ToList());
    }
}
