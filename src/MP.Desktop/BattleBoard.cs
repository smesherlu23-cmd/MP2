using System.Windows.Input;
using Shapes = System.Windows.Shapes;

namespace MP.Desktop;

internal sealed partial class MainWindow
{
    private string? boardPoint;

    // Выбор в схеме относится к данным отчёта, а не к редактируемому черновику.
    private FrameworkElement BattleBoard(BattleReport report)
    {
        var scenario = data.Source;
        var body = Stack();
        var sides = report.Sides;
        FrameworkElement Team(Summary side, string tint)
        {
            var title = Split(Label(side.Side,17,tint,true),Label($"{side.People:N0} чел.   ·   {side.Vehicles:N0} маш.",13,Muted));
            var summary = Stack(title,
                Label($"Ранены  {side.Wounded:N0}     Погибли  {side.Dead:N0}     Плен  {side.Captured:N0}",13).Gap(0,7));
            foreach (var task in report.Objectives.Where(t=>t.Side==side.Side))
            {
                var details=ProgressText(task);
                if (!IsRunningReport) details=ResultText(task.Outcome)+"  ·  "+details;
                var b=Flat(task.Id,Stack(Label(task.Id,14,Ink,true),Label(details,13,Muted).Gap(0,3)),
                    ()=>ViewEvents(new(2,task.Id,task.Id,details)));
                b.Padding=new Thickness(0,5,0,5);
                b.ToolTip=GoalNote(task,report)+"\nОткрыть события задачи";
                summary.Children.Add(b.Gap(0,6));
                if (task.Required<=0) continue;
                var bar=new Grid { Height=4,Background=ColorOf(Line) };
                var fill=new Border { Background=ColorOf(tint),HorizontalAlignment=HorizontalAlignment.Left };
                bar.SizeChanged+=(_,e)=>fill.Width=e.NewSize.Width*Math.Clamp((double)task.Actual/task.Required,0,1);
                bar.Children.Add(fill);
                summary.Children.Add(bar);
            }
            return PanelOf(summary,15);
        }
        FrameworkElement SummaryCards()=>Pair(Team(sides[0],FirstTeam).Gap(0,0,6),Team(sides[1],SecondTeam).Gap(6));
        if (prefs.Summary==0) body.Children.Add(SummaryCards().Gap(0,0,0,12));
        var points=report.Points.ToDictionary(p=>p.Point);
        var occupants=report.Units.Where(u=>u.Position!=null && u.Status is not
            (Status.Withdrawn or Status.Pending or Status.OnBoard or Status.Evacuated)).ToLookup(u=>u.Position!.Point);
        var control=report.Journal.Where(e=>e.Event=="control" && e.Point!=null).ToLookup(e=>e.Point!);
        if (boardPoint==null || !points.ContainsKey(boardPoint))
            boardPoint=report.Journal.LastOrDefault(e=>e.Event=="control" && e.TimeMs>0)?.Point ?? scenario.Points[0].Id;
        var detailsPanel=new Border();
        var nodes=new Dictionary<string,Button>();
        string Tint(PointResult p)=>p.Control==MP.Domain.Control.Disputed?Clay:
            p.Owner==sides[0].Side?FirstTeam:p.Owner==sides[1].Side?SecondTeam:Muted;
        string Owner(PointResult p)=>p.Owner??Translate(p.Control.ToString());
        void SelectPoint(string id)
        {
            boardPoint=id;
            foreach (var (key,b) in nodes)
            {
                b.Background=ColorOf(key==id?Selected:Paper);
                b.BorderBrush=ColorOf(key==id?Accent:Outline);
                System.Windows.Automation.AutomationProperties.SetItemStatus(b,key==id?"Выбрано":"");
            }
            var p=points[id];
            var source=scenario.Points.First(x=>x.Id==id);
            var events=Btn("События точки",()=>ViewEvents(new(3,id,id,Owner(p))),false,"\uE8A5");
            var list=Stack(Split(Stack(Label(id,16,Ink,true),
                Label($"{source.Terrain}  ·  {source.Length} м  ·  {Translate(p.Control.ToString())}  {p.Owner}",13,Tint(p)).Gap(0,4)),events));
            var last=control[id].LastOrDefault();
            if (last!=null) list.Children.Add(Label("Контроль с  "+Time(last.TimeMs),12,Muted).Gap(0,5));
            var adjacent=scenario.Links.Where(l=>l.From==id || (!l.OneWay && l.To==id))
                .Select(l=>l.From==id ? l.To : l.From).Distinct().ToArray();
            if (adjacent.Length>0)
            {
                var exits=new WrapPanel();
                exits.Children.Add(Label("Связи по сценарию",13,Muted).Gap(0,0,6));
                foreach (var to in adjacent)
                    exits.Children.Add(LinkButton(to,()=> { SelectPoint(to); nodes[to].BringIntoView(); }));
                list.Children.Add(exits.Gap(0,5));
            }
            var groups=occupants[id].GroupBy(x=>(x.Side,x.Group)).OrderBy(x=>x.Key.Side).ThenBy(x=>x.Key.Group);
            if (!groups.Any()) list.Children.Add(Label("На участке нет участников.",13,Muted).Gap(0,9));
            foreach (var group in groups)
            {
                var tint=group.Key.Side==sides[0].Side?FirstTeam:SecondTeam;
                var moving=group.Count(u=>u.Status==Status.Moving);
                var count=group.Count();
                var row=Split(Label(group.Key.Group,14,tint,true),
                    Label($"На участке  {count:N0}    В движении  {moving:N0}    ›",13));
                var open=Flat(group.Key.Group,row,()=>SelectReportView(1,group.Key.Group,groupOnly:true));
                open.ToolTip="Все участники группы «"+group.Key.Group+"»";
                list.Children.Add(open.Gap(0,3));
            }
            detailsPanel.Child=list;
        }

        var canvas=Network(scenario,116,78,id=>
        {
            var p=points[id];
            var count=occupants[id].Count();
            var node=Btn(id,()=>SelectPoint(id));
            node.Content=Stack(Label(id,14,Ink,true),Label(Owner(p),12,Tint(p),true).Gap(0,3),
                Label(count==0?"Нет участников":$"На точке  {count:N0}",12,Muted).Gap(0,3));
            node.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            node.Padding=new Thickness(9,4,9,4);
            node.ToolTip=$"{id}  ·  {Owner(p)}\nПоказать группы и контроль участка";
            nodes.Add(id,node);
            return node;
        });
        var scroller=new ScrollViewer { Content=canvas,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=345 };
        var map=Stack(Split(Label("Схема участков",16,Ink,true),LinkButton("Все позиции",()=>SelectReportView(3))),
            scroller,detailsPanel.Gap(0,9));
        if (scenario.Links.Any(l=>l.Requires!=null))
            map.Children.Insert(2,Label("Пунктир обозначает связь с условием.",12,Muted));
        SelectPoint(boardPoint);
        body.Children.Add(PanelOf(map,15));
        if (prefs.Summary==1) body.Children.Add(SummaryCards().Gap(0,12));
        return Scroll(body.Gap(0,0,6,6));
    }

    private static Canvas Network(Scenario scenario, double w, double h, Func<string,Button> create,
        Func<Link,bool>? highlight=null)
    {
        // Расположение по уровням графа. Схема выражает связи и их направление,
        // без предположений о расстоянии на экране или проходимости в данный момент.
        var layers=PointColumns(scenario);
        double dx=w+32, dy=h+30;
        double height=layers.Max(g=>g.Count)*dy;
        var canvas=new Canvas { Width=layers.Count*dx-15,Height=height,HorizontalAlignment=HorizontalAlignment.Center };
        var coords=new Dictionary<string,System.Windows.Point>();
        for (int col=0; col<layers.Count; col++)
        {
            var layer=layers[col];
            for (int row=0;row<layer.Count;row++)
                coords[layer[row]]=new(6+col*dx+w/2,height/2+(row-(layer.Count-1)/2d)*dy);
        }
        foreach (var link in scenario.Links)
        {
            var a=coords[link.From];
            var b=coords[link.To];
            bool selected=highlight?.Invoke(link)==true;
            var stroke=ColorOf(selected?Accent:Steel);
            var edge=new Shapes.Line { X1=a.X,Y1=a.Y,X2=b.X,Y2=b.Y,Stroke=stroke,StrokeThickness=selected?3:1.6 };
            edge.ToolTip=link.From+(link.OneWay?" → ":" ↔ ")+link.To+
                (link.Requires==null?"":"  ·  Условие: "+link.Requires);
            if (link.Requires!=null) edge.StrokeDashArray=new DoubleCollection { 3,2 };
            canvas.Children.Add(edge);
            if (!link.OneWay || a==b) continue;
            var direction=b-a;
            direction.Normalize();
            var middle=a+(b-a)*.5;
            var normal=new Vector(-direction.Y,direction.X);
            canvas.Children.Add(new Shapes.Polygon { Fill=stroke,
                Points=[middle+direction*5,middle-direction*4+normal*5,middle-direction*4-normal*5] });
        }
        foreach (var (id,center) in coords)
        {
            var node=create(id);
            node.Width=w;
            node.Height=h;
            Canvas.SetLeft(node,center.X-w/2);
            Canvas.SetTop(node,center.Y-h/2);
            canvas.Children.Add(node);
        }
        return canvas;
    }

    private static List<List<string>> PointColumns(Scenario scenario)
    {
        var columns=new List<List<string>>();
        var remaining=scenario.Points.Select(p=>p.Id).ToHashSet();
        var links=scenario.Links.SelectMany(l=>new[]{(l.From,l.To),(l.To,l.From)})
            .ToLookup(l=>l.Item1,l=>l.Item2);
        foreach (var start in scenario.Points.OrderBy(p=>links[p.Id].Count()))
        {
            if (!remaining.Remove(start.Id)) continue;
            var column=new List<string> { start.Id };
            while (column.Count!=0)
            {
                columns.Add(column);
                column=column.SelectMany(p=>links[p]).Where(remaining.Remove).ToList();
            }
        }
        return columns;
    }

    private sealed record ParticipantMatch(string Номер,string Имя,string Группа,string Состояние,UnitResult _unit);

    private void LocateParticipant(BattleReport report)
    {
        playback?.Pause?.Invoke();
        var win=Dialog("Поиск участника");
        var query=Input("",double.NaN);
        var list=new ContentControl();
        UnitResult? selected=null;
        var open=Btn("История участника",OpenSelected,true,"\uE8A5");
        var count=Label("",13,Muted);
        void OpenSelected()
        {
            if (selected!=null) win.DialogResult=true;
        }
        void Filter()
        {
            var term=query.Text.Trim();
            var matches=report.Units.Where(u=>u.Id.Contains(term,StringComparison.OrdinalIgnoreCase) ||
                u.Name?.Contains(term,StringComparison.OrdinalIgnoreCase)==true)
                .OrderByDescending(u=>u.Id.Equals(term,StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(u=>u.Name?.Equals(term,StringComparison.OrdinalIgnoreCase)==true)
                .Select(u=>new ParticipantMatch(u.Id,u.Name??"—",u.Group,State(u),u)).ToArray();
            var table=Table(matches,Math.Min(315,SystemParameters.WorkArea.Height*.42));
            table.SelectionChanged+=(_,_)=>{
                selected=(table.SelectedItem as ParticipantMatch)?._unit;
                open.IsEnabled=selected!=null;
            };
            selected=null;
            open.IsEnabled=false;
            table.MouseDoubleClick+=(_,e)=>{
                if (e.OriginalSource is DependencyObject child && ItemsControl.ContainerFromElement(table,child) is DataGridRow)
                    OpenSelected();
            };
            list.Content=table;
            count.Text=matches.Length==0?"Совпадений нет":$"Найдено  {matches.Length:N0}";
            if (matches.Length>0) table.SelectedIndex=0;
        }
        query.TextChanged+=(_,_)=>Filter();
        Filter();
        win.Content=Stack(Field("Личный номер или имя",query),list.Gap(0,12),
            Split(count,open).Gap(0,12)).Gap(20,18,20,18);
        ((FrameworkElement)win.Content).Width=Math.Min(670,SystemParameters.WorkArea.Width-72);
        win.ContentRendered+=(_,_)=>query.Focus();
        win.PreviewKeyDown+=(_,e)=>{
            if (e.Key==Key.Down && query.IsKeyboardFocused && list.Content is DataGrid grid && grid.Items.Count>0)
            {
                e.Handled=true;
                grid.Focus();
                grid.CurrentCell=new DataGridCellInfo(grid.Items[0],grid.Columns[0]);
            }
            else if (e.Key==Key.Enter) { e.Handled=true; OpenSelected(); }
            else if (e.Key==Key.Escape) { e.Handled=true; win.DialogResult=false; }
        };
        if (win.ShowDialog()!=true || selected is not {} unit) return;
        ViewEvents(new(1,unit.Id,unit.Name??unit.Id,State(unit)));
    }
}
