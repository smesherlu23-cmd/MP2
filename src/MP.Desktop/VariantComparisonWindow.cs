using System.Windows.Data;
using System.Windows.Input;

namespace MP.Desktop;

internal sealed partial class MainWindow
{
    private Window ArchiveWindow(string title)
    {
        var win=Dialog(title);
        win.SizeToContent=SizeToContent.Manual;
        win.ResizeMode=ResizeMode.CanResize;
        win.Width=Math.Min(1180,SystemParameters.WorkArea.Width-36);
        win.Height=Math.Min(760,SystemParameters.WorkArea.Height-36);
        win.MinWidth=Math.Min(765,win.Width);
        win.MinHeight=Math.Min(450,win.Height);
        return win;
    }

    private void CompareVariants(long? id=null)
    {
        if (data.Active!=null) return;
        RunInfo[] runs;
        using (var db=data.Store.OpenArchive()) runs=db.List().Reverse().ToArray();
        if (runs.Length<2)
        {
            MessageBox.Show(this,"Сохраните ещё один расчёт, чтобы сравнить результаты.","Сравнить варианты",
                MessageBoxButton.OK,MessageBoxImage.Information);
            return;
        }
        var first=runs.FirstOrDefault(r=>r.Id==id)??runs[0];
        var second=runs.FirstOrDefault(r=>r.Id!=first.Id && r.Battle==first.Battle)??runs.First(r=>r.Id!=first.Id);
        var win=ArchiveWindow("Сравнение вариантов");
        using var cancel=new CancellationTokenSource();
        win.Closed+=(_,_)=>cancel.Cancel();
        var output=new Border();
        var title=Label("Сравнение вариантов",21,Ink,true);
        var message=ProjectNote("");
        var content=new DockPanel();
        var picks=new WrapPanel();
        var choices=new List<ComboBox>();
        var compare=Btn("Сравнить",()=>{},true);
        var reset=Btn("Изменить выбор",()=>{});
        reset.Click+=(_,_)=>Pick();
        var header=Stack(Split(title,reset),message.Gap(0,6,0,9),picks);
        DockPanel.SetDock(header,Dock.Top);
        content.Children.Add(header);
        content.Children.Add(output);
        win.Content=content.Gap(20,18,20,18);
        var labels=runs.Select(r=>$"№{r.Id}   {r.Battle}   ·   {Time(r.TimeMs)}"+(r.Selected?"   ✓":"")).ToArray();
        void AddSlot(RunInfo? run)
        {
            var items=run==null ? new[]{"Добавить вариант…"}.Concat(labels) : labels;
            var slot=Choices(items,run==null?0:Array.IndexOf(runs,run),215);
            System.Windows.Automation.AutomationProperties.SetName(slot,$"Вариант {choices.Count+1}");
            slot.SelectionChanged+=(_,_)=>Validate();
            choices.Add(slot);
            picks.Children.Add(slot.Gap(0,0,8,9));
        }
        long[] SelectedRuns() => choices.Select((box,i)=>box.SelectedIndex-(i>=2?1:0))
            .Where(i=>i>=0).Select(i=>runs[i].Id).ToArray();
        void Validate()
        {
            var chosen=SelectedRuns();
            compare.IsEnabled=chosen.Length>=2 && chosen.Distinct().Count()==chosen.Length;
            message.Text=compare.IsEnabled?"Первый столбец служит основой для сравнения. Добавьте до двух дополнительных вариантов.":
                "В столбцах должны быть разные варианты.";
        }
        void Pick()
        {
            output.Child=null;
            picks.Visibility=Visibility.Visible;
            reset.Visibility=Visibility.Collapsed;
            Validate();
        }
        AddSlot(first);
        AddSlot(second);
        for (int i=2;i<Math.Min(4,runs.Length);i++) AddSlot(null);
        picks.Children.Add(compare.Gap(0,0,0,9));
        async Task Compare()
        {
            if (!compare.IsEnabled) return;
            var ids=SelectedRuns();
            var token=cancel.Token;
            picks.Visibility=Visibility.Collapsed;
            message.Text="Загружаем выбранные отчёты…";
            try
            {
                var comparison=await Task.Run(()=>
                {
                    using var db=data.Store.OpenArchive();
                    return VariantComparison.Load(db,ids,token);
                },token);
                if (token.IsCancellationRequested) return;
                output.Child=ComparisonPanel(win,comparison);
                message.Text="Разница в итогах указана относительно №"+ids[0]+". Прочерк означает отсутствие записи.";
                reset.Visibility=Visibility.Visible;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) { Pick(); message.Text=ex.GetBaseException().Message; }
        }
        compare.Click+=async (_,_)=>await Compare();
        Pick();
        win.Loaded+=async (_,_)=>await Compare();
        win.ShowDialog();
    }

    private sealed record CompareLine(string Title,string[] Text,bool Changed);

    private FrameworkElement ComparisonPanel(Window win,VariantComparison comparison)
    {
        var query=Input("",180);
        var changes=new CheckBox { Content="Только изменения",VerticalAlignment=VerticalAlignment.Center };
        var body=new DockPanel();
        var grid=new DataGrid { AutoGenerateColumns=false,IsReadOnly=true,CanUserAddRows=false,
            EnableRowVirtualization=true,SelectionMode=DataGridSelectionMode.Single };
        void Column(string title,string path,double minimum)
        {
            var style=new Style(typeof(TextBlock));
            style.Setters.Add(new Setter(MarginProperty,new Thickness(11,0,9,0)));
            style.Setters.Add(new Setter(VerticalAlignmentProperty,VerticalAlignment.Center));
            style.Setters.Add(new Setter(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis));
            style.Setters.Add(new Setter(ToolTipProperty,new Binding(path)));
            grid.Columns.Add(new DataGridTextColumn { Header=title,Binding=new Binding(path),ElementStyle=style,
                MinWidth=minimum,Width=new DataGridLength(1,DataGridLengthUnitType.Star) });
        }
        Column("Показатель","Title",188);
        for (int i=0;i<comparison.Runs.Length;i++)
        {
            var run=comparison.Runs[i];
            Column($"№{run.Id}   {run.Battle}",$"Text[{i}]",170);
        }
        grid.FrozenColumnCount=1;
        var count=Label("",13,Muted);
        var labels=comparison.Runs.Select(r=>$"№{r.Id}   {r.Battle}").ToArray();
        var report=Choices(labels,0,205);
        var info=ProjectNote("");
        var selected=Scroll(info);
        selected.MaxHeight=120;
        selected.MinHeight=44;
        grid.SelectionChanged+=(_,_)=>{
            info.Text=grid.SelectedItem is CompareLine row?
                string.Join("\n",row.Text.Select((value,i)=>$"№{comparison.Runs[i].Id}   {value}")):"";
            selected.ScrollToTop();
        };
        var rows=Array.Empty<CompareLine>();
        void Filter()
        {
            var text=query.Text.Trim();
            var filtered=rows.Where(r=>(changes.IsChecked!=true || r.Changed) &&
                (r.Title.Contains(text,StringComparison.OrdinalIgnoreCase) ||
                r.Text.Any(t=>t.Contains(text,StringComparison.OrdinalIgnoreCase)))).ToArray();
            grid.ItemsSource=filtered;
            count.Text=$"Показано {filtered.Length:N0} из {rows.Length:N0}";
            if (filtered.Length>0) grid.SelectedIndex=0;
            else info.Text="Совпадений нет. Измените запрос или снимите фильтр различий.";
        }
        void Fill(int index)
        {
            rows=comparison.Rows.Where(r=>r.Area==(ComparisonArea)index).Select(r=>new CompareLine(r.Title,
                r.Values.Select((v,i)=>ComparisonText(v)+
                    (i>0 && r.Area==ComparisonArea.Summary && r.Delta(i) is long d && d!=0 ? $"  ({d:+0;-0})":""))
                    .ToArray(),r.Changed)).ToArray();
            query.Clear();
            Filter();
        }
        var tabs=Segments(["Итоги","Задачи","Условия","Контроль","Участники"],0,Fill);
        query.TextChanged+=(_,_)=>Filter();
        changes.Click+=(_,_)=>Filter();
        var tools=Stack(tabs,Split(Row(Label("Поиск",13,Muted),Space(9),query,Space(16),changes),count).Gap(0,12,0,10));
        DockPanel.SetDock(tools,Dock.Top);
        var close=Btn("Закрыть",win.Close);
        close.IsCancel=true;
        var foot=Stack(selected.Gap(0,9,0,10),Split(Row(report,Space(8),Btn("Открыть отчёт",()=>
        {
            long id=comparison.Runs[report.SelectedIndex].Id;
            win.Close();
            OpenVariant(id);
        },true)),close));
        DockPanel.SetDock(foot,Dock.Bottom);
        body.Children.Add(tools);
        body.Children.Add(foot);
        body.Children.Add(grid);
        Fill(0);
        return body;
    }

    private static string ComparisonText(object? item) => item switch
    {
        null=>"—",
        long time=>Time(time),
        GoalResult g=>$"{Editor.ComparisonValue(g.Goal)} · {ResultText(g.Outcome)} · {ProgressText(g)}",
        Decision d=>$"{ResultText(d.Outcome)} · {d.Reason}",
        PointResult p=>Translate(p.Control.ToString())+(p.Owner==null?"":" · "+p.Owner),
        UnitResult u=>$"{State(u)} · {u.Reason} · {u.Name} {u.Model} · {u.Side} · {u.Group} · {LocationText(u.Position)}"+
            (u.Group!=u.InitialGroup?$" · исходная группа {u.InitialGroup}":"")+
            (u.Vehicle==null?"":$" · экипаж {u.Vehicle}")+(u.OrderTarget==null?"":$" · адресат приказа {u.OrderTarget}")+
            $" · может двигаться {Editor.ComparisonValue(u.CanMove)} · может действовать {Editor.ComparisonValue(u.CanAct)}"+
            $" · расход {u.Spent} · остаток {u.Ammo} · получено {u.Received} · комплект {u.Equipment??"—"} · путь {u.Distance:0.###} м"+
            $" · подготовка {u.Training}"+(u.Officer?" · офицер":"")+(u.Treated?" · помощь оказана":"")+
            (u.Immobilized?" · нет подвижности":"")+(u.Broken?" · неисправно":"")+
            (u.SeenMs is long seen?$" · видел {u.LastSeen} в {Time(seen)}":"")+
            (u.ReportMs is long at?$" · донесение {u.ReportPoint} в {Time(at)}":""),
        Model m=>$"{Editor.ComparisonValue(m.Kind)} · {m.Equipment} · скорость {m.Speed} · защита {m.Protection} · боезапас {m.Ammo}"+
            $" · шанс {m.Chance}% · сила {m.Power} ±{m.Spread} · ПВО {m.AirDefense}% · {Editor.ComparisonValue(m.Service)}"+
            (m.Officer?" · офицер":"")+(m.CrewCount>0?$" · экипаж {m.CrewModel} × {m.CrewCount}, минимум {m.MinimumCrew}":""),
        Gear g=>$"{g.AmmoType} · шанс {g.Chance}% · сила {g.Power} ±{g.Spread} · защита {g.Protection} · ПВО {g.AirDefense}% · обзор {g.ObservationBonus}",
        District d=>$"Здания {d.Houses} · вход {d.EntrySeconds} с · прочность {d.Durability}",
        SupportProfile p=>$"Интервал {p.IntervalSeconds} с · точность {p.Accuracy}% · сила {p.Power} ±{p.Spread} · здания {p.BuildingDamage}",
        PersonalSettings x=>$"{x.Name} · подготовка {x.Training} · боезапас {x.Ammo} · {x.Equipment switch { null=>"комплект по шаблону", ""=>"без комплекта", _=>x.Equipment }} · {Editor.ComparisonValue(x.Wound)}"+
            (x.Machine is Machine machine?$" · {VehicleState(machine)}":"")+(x.Officer is bool officer?$" · офицер {Editor.ComparisonValue(officer)}":"")+
            (x.Immobilized?" · нет подвижности":"")+(x.Broken?" · неисправно":"")+(x.Surrendered?" · сдался":"")+
            (x.Offline?" · без связи":"")+(x.Treated?" · помощь оказана":"")+(x.Captor!=null?$" · плен {x.Captor}":""),
        _=>item.ToString()??""
    };
}

public sealed partial class Editor
{
    internal static string ComparisonValue(object value) => Translate(value);
}
