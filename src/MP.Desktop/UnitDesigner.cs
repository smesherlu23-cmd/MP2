using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace MP.Desktop;

internal sealed partial class MainWindow
{
    private void OpenDesigner(int selected=0)
    {
        if (activeRun!=null || data.Active!=null || !CommitCurrent()) return;
        if (data.Draft.Rules.Models.Length==0) { ShowPage("models",add:true); return; }
        playback?.Pause?.Invoke();
        var win=Dialog("Конструктор бойцов и техники");
        win.SizeToContent=SizeToContent.Manual;
        win.ResizeMode=ResizeMode.CanResize;
        win.Width=Math.Min(1180,SystemParameters.WorkArea.Width-24);
        win.Height=Math.Min(790,SystemParameters.WorkArea.Height-26);
        win.MinWidth=Math.Min(860,win.Width);
        win.MinHeight=Math.Min(540,win.Height);
        win.Content=DesignerPanel(win,selected);
        if (win.ShowDialog()!=true) return;
        int target=(int)win.Tag;
        var group=current=="groups" ? editor?.SelectedIndex : null;
        ReleaseEditor();
        if (group!=null) ShowPage("groups",index:group);
        else ShowPage("models",index:target);
        notice.Text="Образец сохранён  ·  "+data.Draft.Rules.Models[target].Id+"   ·   Ctrl+Z отменяет изменение";
    }

    private FrameworkElement DesignerPanel(Window win,int selected)
    {
        var scenario=data.Draft;
        var rules=scenario.Rules;
        var models=rules.Models;
        selected=Math.Clamp(selected,0,models.Length-1);
        var original=UnitDesign.From(rules,selected);
        var design=original;
        var title=Label("",23,Ink,true);
        var subtitle=Label("",13,Muted);
        var status=Label("",13,Muted);
        var portrait=new Grid { Height=227,Background=ColorOf(Surface2),ClipToBounds=true };
        portrait.Children.Add(new System.Windows.Shapes.Ellipse { Width=197,Height=197,Fill=ColorOf(Selected) });
        var photo=new Border();
        portrait.Children.Add(photo);
        var tier=Label("",11,Muted,true);
        tier.VerticalAlignment=VerticalAlignment.Top;
        portrait.Children.Add(tier.Gap(12,10));
        (string, Kind, Service, bool, string?, string?)? imageKey=null;
        var stats=Stack();
        var kitLabel=Label("",16,Ink,true);
        var kitIcon=new Image { Width=42,Height=34,Stretch=Stretch.Uniform,Visibility=Visibility.Collapsed };
        var kitHeader=new DockPanel();
        kitHeader.Children.Add(kitIcon.Gap(0,0,10));
        kitHeader.Children.Add(Split(kitLabel,Label("Изм.",12,Muted)));
        var hero=Stack(PanelOf(portrait,0,Surface2,12),PanelOf(Stack(kitHeader,stats),14).Gap(0,10));
        var controls=new Border();
        var filter=Input("",double.NaN);
        var modelList=Stack();
        int category=0;
        var invalid=new HashSet<TextBox>();
        bool dirty=false;
        var groups=Array.Empty<Formation>();

        Button reset=null!, removePicture=null!, copy=null!, apply=null!;
        void SetPicture(string? picture)
        {
            design=design with { Model=design.Model with { Picture=picture } };
            RefreshHero();
        }
        var choosePicture=Tool("Загрузить фотографию PNG или JPEG","\uE722",()=>
        {
            if (ChoosePicture(win) is {} picture) SetPicture(picture);
        });
        removePicture=Tool("Снять фото образца","\uE74D",()=>SetPicture(null));
        var pictureActions=PanelOf(Row(choosePicture,removePicture),2,Surface,10);
        pictureActions.HorizontalAlignment=HorizontalAlignment.Right;
        pictureActions.VerticalAlignment=VerticalAlignment.Bottom;
        portrait.Children.Add(pictureActions.Gap(0,0,9,9));
        copy=Btn("Создать вариант…",()=>Apply(true));
        apply=Btn("Применить",()=>Apply(false),true);
        reset=LinkButton("Сбросить",()=>{ design=original; RefreshAll(); });
        void Apply(bool create)
        {
            if (invalid.Count>0) return;
            string? name=null, group=null;
            if (create)
            {
                var dlg=new Window { Owner=win,Title="Новый образец",FontSize=14,FontFamily=win.FontFamily,
                    WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=ColorOf(Paper),Foreground=ColorOf(Ink),
                    SizeToContent=SizeToContent.WidthAndHeight,ResizeMode=ResizeMode.NoResize };
                string suffix=design.Model.Id+" · вариант";
                string unique=suffix;
                for (int n=2;models.Any(m=>m.Id==unique);n++) unique=suffix+" "+n;
                var text=Input(unique,390);
                var target=Choices(["Только сохранить в шаблонах",..groups.Select(g=>g.Id+"  ·  "+g.Side)],0,390);
                var ok=Btn("Создать",()=>dlg.DialogResult=true,true);
                ok.IsDefault=true;
                var cancel=Btn("Отмена",()=>dlg.DialogResult=false);
                cancel.IsCancel=true;
                var feedback=ProjectNote("");
                feedback.Width=390;
                void Check()
                {
                    ok.IsEnabled=text.Text.Trim().Length>0 && !models.Any(m=>m.Id==text.Text.Trim());
                    feedback.Text= !ok.IsEnabled ? "Укажите новое имя без повторов." : target.SelectedIndex>0 ?
                        "В выбранной группе заменится только исходный образец. Номера участников и личные настройки сохранятся." :
                        "Новый образец появится в этом сценарии. Состав групп останется прежним.";
                }
                text.TextChanged+=(_,_)=>Check();
                target.SelectionChanged+=(_,_)=>Check();
                Check();
                dlg.Content=Stack(Field("Название",text),Field("Где применить",target).Gap(0,14),
                    feedback.Gap(0,12),Split(Space(),Row(cancel,Space(8),ok)).Gap(0,18)).Gap(22,20,22,20);
                if (dlg.ShowDialog()!=true) return;
                name=text.Text;
                group=target.SelectedIndex>0?groups[target.SelectedIndex-1].Id:null;
            }
            var candidate=design.Apply(scenario,selected,name,group);
            if (!create && !Confirm($"Обновить образец «{original.Model.Id}» во всём сценарии? Личные исключения и архивные бои сохранятся.")) return;
            data.Change(candidate);
            win.Tag=create ? candidate.Rules.Models.Length-1 : selected;
            dirty=false;
            win.DialogResult=true;
        }

        void RefreshHero()
        {
            dirty=design!=original || invalid.Count>0;
            reset.IsEnabled=dirty;
            copy.IsEnabled=invalid.Count==0;
            apply.IsEnabled=copy.IsEnabled && dirty;
            var model=design.Model;
            string role=model.Kind==Kind.Vehicle ? $"Машина   /   Экипаж  {model.CrewCount}" :
                model.Officer ? "Офицер" : model.Service==Service.None ? "Боец" : Translate(model.Service.ToString());
            title.Text=model.Id;
            title.ToolTip=model.Id;
            subtitle.Text=$"{role}    ·    {scenario.Id}";
            status.Text=invalid.Count>0 ? "Проверьте выделенные значения" :
                dirty ? "Предпросмотр  ·  Изменения ещё не записаны" : "Исходный образец";
            status.Foreground=ColorOf(invalid.Count>0?Danger:dirty?Accent:Muted);
            // Не декодируем фото из сценария заново при вводе каждой цифры.
            var key=(model.Id,model.Kind,model.Service,model.Officer,model.Picture,design.Kit?.Picture);
            if (imageKey!=key)
            {
                removePicture.Visibility=model.Picture==null ? Visibility.Collapsed : Visibility.Visible;
                kitIcon.Source=Editor.Decode(design.Kit?.Picture);
                kitIcon.Visibility=kitIcon.Source==null ? Visibility.Collapsed : Visibility.Visible;
                photo.Child=UnitArt(model,design.Kit,215);
                tier.Text=model.Kind==Kind.Person?"ЛИЧНЫЙ СОСТАВ":"ТЕХНИКА";
                imageKey=key;
            }
            stats.Children.Clear();
            void Metric(string key,int before,int after,string unit="",int scale=100)
            {
                var delta=Label(after==before?"—":(after-before).ToString("+0;-0;0"),13,
                    after==before?Muted:after>before?Teal:Clay,true);
                delta.Width=50;
                delta.TextAlignment=TextAlignment.Right;
                var value=Label(after.ToString("N0")+unit,14,Ink,true);
                var bar=new Grid { Height=3,Background=ColorOf(Line) };
                var fill=new Border { Background=ColorOf(after==before?Steel:Accent),HorizontalAlignment=HorizontalAlignment.Left };
                bar.SizeChanged+=(_,e)=>fill.Width=e.NewSize.Width*Math.Clamp((double)after/scale,0,1);
                bar.Children.Add(fill);
                var line=Split(Label(key,13),Row(value,delta));
                line.ToolTip=$"Было  {before}{unit}    ·    Стало  {after}{unit}";
                stats.Children.Add(line.Gap(0,8));
                if (after>=0) stats.Children.Add(bar.Gap(0,4));
            }
            Metric("Скорость",original.Model.Speed,model.Speed," м/с",10);
            Metric("Защита",original.Protection,design.Protection,"",10);
            Metric("Боезапас",original.Model.Ammo,model.Ammo,"",25);
            Metric("Шанс действия",original.Chance,design.Chance,"%");
            Metric("Сила",original.Power,design.Power,"",10);
            Metric("Разброс",original.Spread,design.Spread,"",10);
            Metric("Обзор",original.Observation,design.Observation," п. п.");
            Metric("ПВО",original.AirDefense,design.AirDefense,"%");
            var kit=design.Kit?.Id switch { ""=>"Свой комплект",null=>model.Equipment??"Базовый профиль",var n=>n };
            kitLabel.Text=kit;
            kitLabel.ToolTip=kit;
        }

        void RefreshControls()
        {
            invalid.Clear();
            var list=Stack();
            var model=design.Model;
            void Heading(string text)=>list.Children.Add(Label(text,16,Ink,true).Gap(0,6,0,9));
            void Note(string text)=>list.Children.Add(ProjectNote(text).Gap(0,1,0,10));
            void Number(string name,int value,int min,int max,Action<int> change)
            {
                var input=Input(value.ToString(),90);
                input.ToolTip=$"От {min} до {max}";
                System.Windows.Automation.AutomationProperties.SetName(input,name);
                input.TextChanged+=(_,_)=>{
                    if (int.TryParse(input.Text,out int n) && n>=min && n<=max)
                    {
                        invalid.Remove(input);
                        input.ClearValue(BorderBrushProperty);
                        change(n);
                    }
                    else { invalid.Add(input); input.BorderBrush=ColorOf(Danger); }
                    RefreshHero();
                };
                list.Children.Add(Split(Label(name,13),input).Gap(0,0,0,7));
            }
            void EditKit(Func<Gear,Gear> update)=>design=design.Modify(update(design.Profile));
            void EditModel(Func<Model,Model> update)=>design=design with { Model=update(design.Model) };
            void Slot(string name,string details,string glyph,bool chosen,Action set,string? picture=null)
            {
                FrameworkElement icon=Editor.Decode(picture) is {} source
                    ? new Image { Width=52,Height=54,Stretch=Stretch.Uniform,Source=source }
                    : Icon(glyph,chosen?Accent:Steel,20);
                var info=Label(details,12,Muted);
                info.TextWrapping=TextWrapping.Wrap;
                var row=new DockPanel();
                row.Children.Add(icon.Gap(0,0,13));
                row.Children.Add(Split(Stack(Label(name,14,Ink,true),info.Gap(0,4)),Icon(chosen?"\uE73E":"\uE76C",chosen?Accent:Muted,14)));
                var button=Flat(name,row,()=>{ set(); RefreshAll(); });
                button.ToolTip=name+"\n"+details;
                button.Padding=new Thickness(12,11,12,11);
                button.BorderBrush=ColorOf(chosen?Accent:Line);
                button.BorderThickness=new Thickness(1);
                button.Background=ColorOf(chosen?Selected:Surface);
                list.Children.Add(button.Gap(0,0,0,7));
            }
            if (category==0)
            {
                Heading("Готовые комплекты");
                Note("Выберите комплект целиком или настройте его части на соседних вкладках.");
                Slot("Базовый профиль",$"Шанс {model.Chance}%   ·   Сила {model.Power}   ·   Защита {model.Protection}",
                    "\uE8B7",model.Equipment==null && design.Kit==null,()=>design=design.WithKit(null));
                foreach (var kit in rules.Catalogue??[])
                    Slot(kit.Id,$"Шанс {kit.Chance}%   ·   Сила {kit.Power}   ·   Защита +{kit.Protection}\nБоеприпасы {kit.AmmoType}   ·   Обзор {kit.ObservationBonus:+0;-0;0}",
                        "\uE7B8",design.Kit==kit,()=>design=design.WithKit(kit),kit.Picture);
                if (rules.Catalogue is not {Length:>0})
                    Note("Каталог пуст. Настройте параметры на вкладке «Модули». Новый комплект появится в каталоге при сохранении.");
            }
            else if (category==1)
            {
                Heading("Основное оснащение");
                Note("Правки создают отдельный комплект. Остальные образцы сохранят своё оснащение.");
                void KitPicture(string? picture)
                {
                    EditKit(g=>g with { Picture=picture });
                    RefreshAll();
                }
                var actionsPhoto=new WrapPanel();
                actionsPhoto.Children.Add(LinkButton("Фото комплекта…",()=>
                {
                    if (invalid.Count!=0) throw new ArgumentException("Сначала исправьте выделенные значения.");
                    if (ChoosePicture(win) is {} picture) KitPicture(picture);
                }));
                if (design.Kit?.Picture!=null) actionsPhoto.Children.Add(LinkButton("Снять фото",()=>
                {
                    if (invalid.Count!=0) throw new ArgumentException("Сначала исправьте выделенные значения.");
                    KitPicture(null);
                }));
                list.Children.Add(actionsPhoto.Gap(0,0,0,9));
                var part=design.Profile;
                var ammo=Input(part.AmmoType,105);
                ammo.TextChanged+=(_,_)=>{
                    if (string.IsNullOrWhiteSpace(ammo.Text)) { invalid.Add(ammo); ammo.BorderBrush=ColorOf(Danger); }
                    else
                    {
                        invalid.Remove(ammo); ammo.ClearValue(BorderBrushProperty);
                        EditKit(g=>g with { AmmoType=ammo.Text.Trim() });
                    }
                    RefreshHero();
                };
                list.Children.Add(Split(Label("Тип боеприпасов",13),ammo).Gap(0,0,0,7));
                Number("Шанс действия, %",part.Chance,0,100,n=>EditKit(g=>g with { Chance=n }));
                Number("Сила",part.Power,0,10000,n=>EditKit(g=>g with { Power=n }));
                Number("Разброс",part.Spread,0,10000,n=>EditKit(g=>g with { Spread=n }));
                Heading("Дополнительные модули");
                Number("Доп. защита",part.Protection,0,10000,n=>EditKit(g=>g with { Protection=n }));
                Number("Обзор, п. п.",part.ObservationBonus,-100,100,n=>EditKit(g=>g with { ObservationBonus=n }));
                Number("ПВО, %",part.AirDefense,0,100,n=>EditKit(g=>g with { AirDefense=n }));
                Heading("Из другого комплекта");
                Note("Выберите одну часть. Остальные характеристики останутся без изменений.");
                foreach (var gear in rules.Catalogue??[])
                {
                    void Import(Func<Gear,Gear> update)
                    {
                        if (invalid.Count!=0) throw new ArgumentException("Сначала исправьте выделенные значения.");
                        EditKit(update);
                        RefreshAll();
                    }
                    var actions=new WrapPanel();
                    actions.Children.Add(LinkButton("Основа",()=>Import(g=>g with { AmmoType=gear.AmmoType, Power=gear.Power,Chance=gear.Chance,Spread=gear.Spread,Picture=gear.Picture })));
                    actions.Children.Add(LinkButton($"Защита {gear.Protection}",()=>Import(g=>g with { Protection=gear.Protection })));
                    actions.Children.Add(LinkButton($"Обзор {gear.ObservationBonus}",()=>Import(g=>g with { ObservationBonus=gear.ObservationBonus })));
                    actions.Children.Add(LinkButton($"ПВО {gear.AirDefense}",()=>Import(g=>g with { AirDefense=gear.AirDefense })));
                    list.Children.Add(PanelOf(Stack(Label(gear.Id,13,Ink,true),actions),10).Gap(0,0,0,7));
                }
            }
            else
            {
                Heading("Параметры образца");
                Number("Скорость, м/с",model.Speed,1,10000,n=>EditModel(m=>m with { Speed=n }));
                Number("Боезапас",model.Ammo,0,1000000,n=>EditModel(m=>m with { Ammo=n }));
                Number("Базовая защита",model.Protection,0,10000,n=>EditModel(m=>m with { Protection=n }));
                Number("Базовое ПВО, %",model.AirDefense,0,100,n=>EditModel(m=>m with { AirDefense=n }));
                Heading("Роль");
                var role=Choices(["Без службы","Медицинская помощь","Эвакуация","Ремонт","Вывоз техники","Инженерные работы","Снабжение"],(int)model.Service,double.NaN);
                role.SelectionChanged+=(_,_)=>{ EditModel(m=>m with {Service=(Service)role.SelectedIndex}); RefreshHero(); };
                list.Children.Add(role);
                var officer=new CheckBox { Content="Офицер",IsChecked=model.Officer };
                officer.Click+=(_,_)=>{ EditModel(m=>m with {Officer=officer.IsChecked==true}); RefreshHero(); };
                list.Children.Add(officer.Gap(0,12,0,12));
                if (model.Kind==Kind.Vehicle)
                    Note($"Экипаж  ·  {model.CrewModel} × {model.CrewCount}. Для изменения экипажа откройте шаблон машины.");
                Heading("Где используется");
                foreach (var group in groups)
                    list.Children.Add(Split(Label(group.Id,13),Label(group.Side,13,Muted)).Gap(0,3));
                if (groups.Length==0) Note("В основных составах групп этого образца нет. Он может использоваться в экипажах.");
            }
            controls.Child=list.Gap(1,0,9,10);
        }

        void RefreshAll() { RefreshControls(); RefreshHero(); }

        void FillModels()
        {
            modelList.Children.Clear();
            foreach (var (model,i) in models.Select((m,i)=>(m,i)).Where(x=>x.m.Id.Contains(filter.Text.Trim(),StringComparison.OrdinalIgnoreCase)))
            {
                var content=new DockPanel();
                var art=UnitArt(model,rules.Catalogue?.FirstOrDefault(g=>g.Id==model.Equipment),42);
                art.Width=44;
                content.Children.Add(art.Gap(0,0,9));
                content.Children.Add(Stack(Label(model.Id,13,Ink,true),
                    Label(model.Kind==Kind.Vehicle?"Машина":model.Officer?"Офицер":model.Service==Service.None?"Боец":Translate(model.Service.ToString()),12,Muted)));
                var item=Flat(model.Id,content,()=>{
                    if (i==selected || dirty && !Confirm("Отменить несохранённые изменения и открыть другой образец?")) return;
                    selected=i;
                    Load();
                });
                item.Background=i==selected?ColorOf(Selected):Brushes.Transparent;
                item.ToolTip=model.Id;
                modelList.Children.Add(item.Gap(0,0,3,4));
            }
            if (modelList.Children.Count==0) modelList.Children.Add(Label("Ничего не найдено",13,Muted));
        }
        void Load()
        {
            design=original=UnitDesign.From(rules,selected);
            groups=scenario.Groups.Where(g=>g.Units.Any(b=>b.Model==original.Model.Id)).ToArray();
            FillModels();
            RefreshAll();
        }

        var tabs=new Border();
        void MakeTabs()=>tabs.Child=Segments(["Комплект","Модули","Роль"],category,i=>{
            if (invalid.Count>0) { MakeTabs(); invalid.First().Focus(); return; }
            category=i; RefreshControls();
        });
        MakeTabs();
        var left=new DockPanel();
        var search=Field("Поиск образца",filter).Gap(0,0,8,11);
        DockPanel.SetDock(search,Dock.Top);
        left.Children.Add(search);
        left.Children.Add(Scroll(modelList));
        filter.TextChanged+=(_,_)=>FillModels();
        var right=new DockPanel();
        DockPanel.SetDock(tabs,Dock.Top);
        right.Children.Add(tabs.Gap(0,0,0,8));
        right.Children.Add(Scroll(controls));
        var columns=new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(1,GridUnitType.Star),MinWidth=160,MaxWidth=256 });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(1.55,GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(1.7,GridUnitType.Star),MinWidth=300 });
        var middle=Scroll(hero.Gap(0,0,6));
        Grid.SetColumn(middle,1); Grid.SetColumn(right,2);
        columns.Children.Add(left); columns.Children.Add(middle.Gap(12,0,8)); columns.Children.Add(right);
        var panel=new DockPanel();
        var top=Split(Stack(title,subtitle.Gap(0,4)),reset).Gap(0,0,0,17);
        var cancel=Btn("Закрыть",win.Close);
        win.Closing+=(_,e)=>{ if (dirty && !Confirm("Закрыть конструктор и сбросить несохранённые изменения?")) e.Cancel=true; };
        win.PreviewKeyDown+=(_,e)=>{ if (e.Key==Key.Escape) { e.Handled=true; win.Close(); } };
        var foot=Split(status,Row(cancel,Space(8),copy,Space(8),apply)).Gap(0,16);
        DockPanel.SetDock(top,Dock.Top); DockPanel.SetDock(foot,Dock.Bottom);
        panel.Children.Add(top); panel.Children.Add(foot); panel.Children.Add(columns);
        Load();
        return panel.Gap(20,18,20,18);
    }
}
