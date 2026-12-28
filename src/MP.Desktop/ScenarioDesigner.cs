using System.Windows.Input;
using static MP.Application.ScenarioLayout;
using Site = MP.Domain.Point;

namespace MP.Desktop;

internal sealed partial class MainWindow
{
    private void OpenMapEditor()
    {
        if (data.Active!=null || activeRun!=null || !CommitCurrent()) return;
        playback?.Pause?.Invoke();
        var win=Dialog("Схема сценария");
        win.SizeToContent=SizeToContent.Manual;
        win.ResizeMode=ResizeMode.CanResize;
        win.Width=Math.Min(1200,SystemParameters.WorkArea.Width-24);
        win.Height=Math.Min(780,SystemParameters.WorkArea.Height-26);
        win.MinWidth=Math.Min(840,win.Width);
        win.MinHeight=Math.Min(520,win.Height);
        win.Content=MapEditorPanel(win);
        if (win.ShowDialog()!=true) return;
        ReleaseEditor();
        ShowPage("review");
        notice.Text="Схема сохранена. Ctrl+Z отменяет всю правку.";
    }

    private FrameworkElement MapEditorPanel(Window win)
    {
        var draft=data.Draft;
        var history=new Stack<Scenario>();
        int mode=0, group=0, access=0;
        bool oneWay=false, editing=false, saved=false;
        var selected=draft.Points[0].Id;
        var tabs=new Border();
        var props=Stack();
        var hint=ProjectNote("");
        var status=Label("",13,Muted);
        var scale=Label("100 %",13,Muted);
        double zoom=1;
        var view=new ScrollViewer { HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalContentAlignment=HorizontalAlignment.Center,
            VerticalContentAlignment=VerticalAlignment.Center };
        var inspector=Scroll(props.Gap(0,0,6));
        Func<Scenario>? readFields=null;
        Action<string>? usePoint=null;
        var body=new DockPanel();
        CancellationTokenSource? checking=null;
        Button undoStep=null!, save=null!;
        undoStep=Btn("Отменить шаг",Back,false,"\uE7A7");
        save=Btn("Сохранить схему",Save,true);
        var add=Btn("Участок",AddSite,false,"\uE710");
        Formation Current()=>draft.Groups[group];
        Order? Initial()=>draft.Orders.FirstOrDefault(o=>o.AtSeconds==0 && o.Target==Current().Id);

        void Record(Scenario next)
        {
            if (ReferenceEquals(draft,next)) return;
            history.Push(draft);
            draft=next;
        }
        void Flush()
        {
            if (editing && readFields!=null) Record(readFields());
            editing=false;
        }
        void Back()
        {
            if (!editing && history.TryPop(out var previous)) draft=previous;
            Refresh();
        }
        async void Save()
        {
            if (checking!=null) return;
            using var cancelCheck=new CancellationTokenSource();
            try
            {
                Flush();
                if (history.Count==0) { win.DialogResult=false; return; }
                checking=cancelCheck;
                body.IsEnabled=false;
                status.Text="Проверка приказов…   Esc — прервать проверку";
                await Task.Run(()=>ScenarioLayout.Validate(draft,cancelCheck.Token));
                cancelCheck.Token.ThrowIfCancellationRequested();
                data.Change(draft);
                saved=true;
            }
            catch (OperationCanceledException) when (cancelCheck.IsCancellationRequested) { }
            catch (Exception ex)
            {
                MessageBox.Show(win,ex.GetBaseException().Message,"Проверьте схему",MessageBoxButton.OK,MessageBoxImage.Warning);
            }
            finally
            {
                checking=null;
                body.IsEnabled=true;
                UpdateStatus();
            }
            if (saved) win.DialogResult=true;
        }
        void UpdateStatus()
        {
            status.Text=$"Участков  {draft.Points.Length}    ·    Связей  {draft.Links.Length}    ·    Изменений  {history.Count}"+(editing?"  +":"");
            undoStep.IsEnabled=save.IsEnabled=editing || history.Count!=0;
        }
        void MarkEdited()
        {
            editing=true;
            UpdateStatus();
        }
        static int Number(TextBox field,string name)
        {
            if (int.TryParse(field.Text,out int n)) return n;
            field.Focus();
            throw new ArgumentException($"«{name}» должно быть целым числом.");
        }
        void AddSite()
        {
            Flush();
            var dialog=Dialog("Новый участок");
            dialog.Owner=win;
            var name=Input("",320);
            var terrain=Input("Равнина",320);
            var length=Input("100",148);
            var speed=Input("5",148);
            var ok=Btn("Добавить",()=>
            {
                var point=new Site(name.Text.Trim(),Number(length,"Длина"),terrain.Text.Trim(),Number(speed,"Скорость"));
                Record(ScenarioLayout.Add(draft,point));
                selected=point.Id;
                mode=0;
                dialog.DialogResult=true;
            },true);
            ok.IsDefault=true;
            var cancel=Btn("Отмена",()=>dialog.DialogResult=false);
            cancel.IsCancel=true;
            dialog.Content=Stack(Field("Название",name),Field("Тип местности",terrain).Gap(0,12),
                Row(Field("Длина, м",length),Space(24),Field("Скорость, м/с",speed)).Gap(0,12),
                Row(cancel,Space(10),ok).Gap(0,18)).Gap(20,20,20,20);
            dialog.Loaded+=(_,_)=>name.Focus();
            dialog.ShowDialog();
            Refresh();
        }
        void SiteFields(Site point)
        {
            hint.Text="Выберите участок на схеме. Изменения свойств применяются при переходе к другому участку или сохранении.";
            var terrain=Input(point.Terrain,double.NaN);
            var length=Input(point.Length.ToString(),double.NaN);
            var speed=Input(point.SpeedLimit.ToString(),double.NaN);
            var visibility=Input(point.Visibility.ToString(),double.NaN);
            var open=new CheckBox { Content="Открытый участок",IsChecked=point.Open };
            foreach (var f in new[]{terrain,length,speed,visibility}) f.TextChanged+=(_,_)=>MarkEdited();
            open.Click+=(_,_)=>MarkEdited();
            readFields=()=>ScenarioLayout.Edit(draft,point with { Terrain=terrain.Text.Trim(),Length=Number(length,"Длина"),
                SpeedLimit=Number(speed,"Скорость"),Visibility=Number(visibility,"Видимость"),Open=open.IsChecked==true });
            props.Children.Add(Stack(Label(point.Id,19,Ink,true),Field("Местность",terrain).Gap(0,15),
                Pair(Field("Длина, м",length).Gap(0,0,5),Field("Скорость, м/с",speed).Gap(5)).Gap(0,12),
                Field("Поправка видимости  ·  −100…100",visibility).Gap(0,12),open.Gap(0,14),
                Btn("Применить свойства",()=>{ Flush(); Refresh(); }).Gap(0,16)));
            var locations=draft.Groups.Where(g=>g.Point==selected).ToArray();
            if (locations.Length!=0) props.Children.Add(Label("Группы на участке",13,Muted,true).Gap(0,20,0,4));
            foreach (var g in locations)
            {
                var b=Flat(g.Id,Split(Label(g.Id,14,Ink,true),Label($"{g.Meter} м",13,Muted)),()=>
                {
                    Flush();
                    group=Array.IndexOf(draft.Groups,g);
                    mode=2;
                    Refresh();
                });
                props.Children.Add(b);
            }
            var remove=LinkButton("Удалить участок",()=>
            {
                var next=ScenarioLayout.Remove(draft,selected);
                if (!Confirm($"Удалить участок «{selected}» со схемы?")) return;
                Record(next);
                Refresh();
            });
            remove.Foreground=ColorOf(Danger);
            props.Children.Add(remove.Gap(0,14));
            usePoint=id=>{ Flush(); selected=id; Refresh(); };
        }

        void LinkFields()
        {
            hint.Text="Выберите начало справа, затем нажмите на участок назначения. Стрелка показывает односторонний переход, пунктир обозначает условие.";
            var start=Choices(draft.Points.Select(p=>p.Id),Array.FindIndex(draft.Points,p=>p.Id==selected),double.NaN);
            start.SelectionChanged+=(_,_)=>{ if (start.SelectedItem is string id) { selected=id; Refresh(); } };
            string[] modes=["Переход","Переход и обзор","Переход, обзор и прямой огонь"];
            var kind=Choices(modes,access,double.NaN);
            kind.SelectionChanged+=(_,_)=>access=kind.SelectedIndex;
            var forward=new CheckBox { Content="Только в одну сторону",IsChecked=oneWay };
            forward.Click+=(_,_)=>oneWay=forward.IsChecked==true;
            props.Children.Add(Stack(Label("Новая связь",18,Ink,true),Field("Начало",start).Gap(0,14),
                Field("Вид связи",kind).Gap(0,12),forward.Gap(0,14),Label("Связи участка",14,Muted,true).Gap(0,25)));
            foreach (var l in draft.Links.Where(l=>l.From==selected || l.To==selected))
            {
                var title=l.From+(l.OneWay?" → ":" ↔ ")+l.To;
                var type=modes[(int)l.Access]+(l.Reverse is Access rev && !l.OneWay && rev!=l.Access?" / "+modes[(int)rev]:"");
                var remove=Tool("Удалить связь "+title,"\uE74D",()=>{ Record(Disconnect(draft,l)); Refresh(); });
                props.Children.Add(Split(Stack(ProjectNote(title),ProjectNote(type+(l.Requires==null?"":" · "+l.Requires))),remove).Gap(0,13));
            }
            usePoint=id=>{ Record(Connect(draft,new(selected,id,(Access)access,OneWay:oneWay))); Refresh(); };
        }

        void GroupFields()
        {
            var g=Current();
            var choose=Choices(draft.Groups.Select(x=>x.Side+"  ·  "+x.Id),group,double.NaN);
            choose.SelectionChanged+=(_,_)=>Guard(()=>
            {
                if (choose.SelectedIndex<0 || choose.SelectedIndex==group) return;
                try { Flush(); }
                catch { choose.SelectedIndex=group; throw; }
                group=choose.SelectedIndex;
                Refresh();
            });
            var at=Label(g.Point+"  ·  "+g.Meter+" м",14,Blue,true);
            props.Children.Add(Stack(Label(mode==2?"Расстановка":"Начальный маршрут",18,Ink,true),
                Field("Группа",choose).Gap(0,15),at.Gap(0,12)));
            if (mode==2)
            {
                selected=g.Point;
                hint.Text="Выберите группу и нажмите на участок, чтобы перенести её на отметку 0 м. Точную позицию можно задать справа.";
                var meter=Input(g.Meter.ToString(),double.NaN);
                meter.TextChanged+=(_,_)=>MarkEdited();
                readFields=()=>ScenarioLayout.Place(draft,g.Id,g.Point,Number(meter,"Отметка"));
                props.Children.Add(Stack(Field("Отметка, м",meter),Btn("Установить отметку",()=>{ Flush(); Refresh(); }).Gap(0,12),
                    ProjectNote("При переносе сохраняются личные номера и все приказы. Проверьте маршрут с новой позиции.").Gap(0,16)).Gap(0,15));
                usePoint=id=>
                {
                    if (id==g.Point) { Flush(); Refresh(); return; }
                    if (editing && !Confirm("Перенести группу и сбросить введённую отметку до 0 м?")) return;
                    Record(ScenarioLayout.Place(draft,g.Id,id,0));
                    Refresh();
                };
                return;
            }
            hint.Text="Нажимайте на соседние участки по порядку. Каждый шаг меняет начальный приказ группы. Личные приказы имеют приоритет.";
            var initial=Initial();
            var route=initial?.Route??[];
            bool extend=initial!=null && initial==new Order(g.Id,Mission.Move,initial.Route);
            selected=route.LastOrDefault()??g.Point;
            var plan=ProjectNote(route.Length==0?"Маршрут пока не задан":g.Point+"  →  "+string.Join("  →  ",route));
            props.Children.Add(plan.Gap(0,14));
            void SetRoute(string[] next)
            {
                var updated=ScenarioLayout.Route(draft,g.Id,next);
                if (initial!=null && !extend && !Confirm($"Заменить начальный приказ группы «{g.Id}» вместе с его параметрами на движение?")) return;
                Record(updated);
                Refresh();
            }
            if (route.Length>1) props.Children.Add(Btn("Убрать последний переход",()=>SetRoute(route[..^1])).Gap(0,12));
            if (initial!=null) props.Children.Add(Btn("Сбросить начальный приказ",()=>
            {
                if (!Confirm($"Удалить начальный приказ группы «{g.Id}»? На группу может действовать общий приказ стороны.")) return;
                Record(draft with { Orders=draft.Orders.Where(o=>o!=initial).ToArray() });
                Refresh();
            }).Gap(0,10));
            if (initial!=null && !extend)
                props.Children.Add(ProjectNote("У группы есть особый приказ. Перед заменой потребуется подтверждение.").Gap(0,13));
            usePoint=id=>SetRoute([..route,id]);
        }
        void Draw()
        {
            var points=draft.Points.ToDictionary(p=>p.Id);
            var locations=draft.Groups.ToLookup(g=>g.Point);
            var sides=draft.Groups.Select(x=>x.Side).Distinct().ToArray();
            var path=new List<string>();
            if (mode==3) { path.Add(Current().Point); path.AddRange(Initial()?.Route??[]); }
            var moves=path.Zip(path.Skip(1)).ToHashSet();
            bool Highlighted(Link l)=>mode==3
                ? moves.Contains((l.From,l.To)) || !l.OneWay && moves.Contains((l.To,l.From))
                : l.From==selected || l.To==selected;
            Button? focus=null;
            var map=Network(draft,130,97,id=>
            {
                var site=points[id];
                bool chosen=id==selected;
                var node=Btn(id,()=>usePoint?.Invoke(id));
                node.Background=ColorOf(chosen?Selected:Surface);
                node.BorderBrush=ColorOf(chosen || path.Contains(id)?Accent:Line);
                node.BorderThickness=new Thickness(chosen?2:1);
                node.Padding=new Thickness(9,5,9,5);
                node.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                node.Effect=Shadow();
                var label=Label(id,14,Ink,true);
                var siteInfo=Label($"{site.Terrain}  ·  {site.Length} м",12,Muted);
                var count=Row();
                foreach (var side in sides)
                {
                    int n=locations[id].Count(x=>x.Side==side);
                    if (n>0) count.Children.Add(Label("●  "+n,13,side==sides[0]?FirstTeam:SecondTeam,true).Gap(0,0,10));
                }
                if (!locations[id].Any()) count.Children.Add(Label("Нет групп",12,Muted));
                var step=path.IndexOf(id);
                node.Content=Stack(step<0?(UIElement)label:Split(label,Label(step.ToString(),13,Blue,true)),
                    siteInfo.Gap(0,5),count.Gap(0,8));
                node.ToolTip=$"{site.Id}  ·  {site.Terrain}  ·  {site.Length} м"+
                    string.Concat(locations[id].Select(g=>$"\n{g.Side}  ·  {g.Id}  ·  {g.Meter} м"));
                if (chosen) focus=node;
                return node;
            },Highlighted);
            view.Content=map;
            Zoom(0);
            if (focus!=null) focus.Loaded+=(_,_)=>focus.BringIntoView();
        }
        void Zoom(double delta)
        {
            zoom=Math.Clamp(Math.Round(zoom+delta,2),.5,1.6);
            scale.Text=$"{zoom*100:0} %";
            if (view.Content is Canvas canvas) canvas.LayoutTransform=new ScaleTransform(zoom,zoom);
        }
        void MakeTabs()=>tabs.Child=Segments(["Участки","Связи","Группы","Маршрут"],mode,i=>
        {
            try { Flush(); }
            catch { MakeTabs(); throw; }
            mode=i;
            Refresh();
        });
        void Refresh()
        {
            editing=false;
            readFields=null;
            usePoint=null;
            props.Children.Clear();
            if (!draft.Points.Any(p=>p.Id==selected)) selected=draft.Points[0].Id;
            if (mode==0) SiteFields(draft.Points.First(p=>p.Id==selected));
            else if (mode==1) LinkFields();
            else GroupFields();
            MakeTabs();
            Draw();
            UpdateStatus();
        }
        var top=Split(Label(draft.Id,22,Ink,true),Row(undoStep,Space(8),add));
        var cancel=Btn("Закрыть",win.Close);
        var bottom=Split(status,Row(cancel,Space(8),save));
        DockPanel.SetDock(top,Dock.Top);
        DockPanel.SetDock(bottom,Dock.Bottom);
        body.Children.Add(top.Gap(0,0,0,15));
        body.Children.Add(bottom.Gap(0,15));
        var right=PanelOf(inspector,16);
        right.Width=310;
        DockPanel.SetDock(right,Dock.Right);
        body.Children.Add(right.Gap(14));
        var left=new DockPanel();
        var tools=Split(tabs,Row(Tool("Уменьшить","\uE738",()=>Zoom(-.1)),scale,Tool("Увеличить","\uE710",()=>Zoom(.1))));
        var sides=draft.Groups.Select(x=>x.Side).Distinct().ToArray();
        var legend=Pair(Label("●   "+sides[0],13,FirstTeam,true),Label("●   "+sides[1],13,SecondTeam,true));
        var info=Stack(hint,legend.Gap(0,10));
        DockPanel.SetDock(tools,Dock.Top);
        DockPanel.SetDock(info,Dock.Bottom);
        left.Children.Add(tools.Gap(0,0,0,12));
        left.Children.Add(info.Gap(0,12));
        left.Children.Add(PanelOf(view,8,Surface2));
        body.Children.Add(left);
        win.Closing+=(_,e)=>
        {
            if (checking!=null) { checking.Cancel(); e.Cancel=true; return; }
            if (!saved && (editing || history.Count!=0) && !Confirm("Закрыть схему без сохранения изменений?")) e.Cancel=true;
        };
        win.PreviewKeyDown+=(_,e)=>
        {
            if (e.Key==Key.Escape) { e.Handled=true; win.Close(); }
            if (checking!=null || Keyboard.Modifiers!=ModifierKeys.Control) return;
            if (e.Key==Key.Z && Keyboard.FocusedElement is not TextBox) { e.Handled=true; Guard(Back); }
            if (e.Key==Key.S && save.IsEnabled) { e.Handled=true; Guard(Save); }
        };
        Refresh();
        return body.Gap(18,18,18,18);
    }
}
