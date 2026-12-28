using System.Windows.Input;

namespace MP.Desktop;

internal sealed partial class MainWindow
{
    private Action? toggleBattleJournal;
    private bool showJournalFilters;
    private int inspectorLevel;
    private string inspectorQuery = "";
    private string? inspectorType;
    private Entry? inspectorSelection;
    private bool expandJournal;

    private void ResetInspectorFilters()
    {
        inspectorLevel=0;
        inspectorQuery="";
        inspectorType=null;
        inspectorSelection=null;
        expandJournal=showJournalFilters=false;
    }

    private void BoardOptions()
    {
        var win=Dialog("Вид экрана боя");
        var dock=Choices(["Справа","Слева","Снизу"],Math.Clamp(prefs.JournalDock,0,2),double.NaN);
        var summary=Choices(["Над схемой","Под схемой","Только на вкладке задач"],Math.Clamp(prefs.Summary,0,2),double.NaN);
        var journal=new CheckBox { Content="Показывать журнал", IsChecked=prefs.ShowJournal };
        var defaultView=Choices(["Схема","Задачи","Таблицы","Графики"],Math.Clamp(prefs.PauseView,0,3),double.NaN);
        var apply=Btn("Применить",()=>
        {
            prefs.JournalDock=dock.SelectedIndex;
            prefs.Summary=summary.SelectedIndex;
            prefs.ShowJournal=journal.IsChecked==true;
            prefs.PauseView=defaultView.SelectedIndex;
            SavePrefs();
            win.DialogResult=true;
        },true);
        var cancel=Btn("Отмена",()=>win.DialogResult=false);
        cancel.IsCancel=true;
        win.Content=Stack(Label("Расположение панелей",19,Ink,true),
            Field("Начальный вид на паузе",defaultView).Gap(0,16),
            Field("Показатели сторон и задачи",summary).Gap(0,12),
            Field("Положение журнала",dock).Gap(0,12),journal.Gap(0,13),
            ProjectNote("Перетащите границу журнала для изменения размера. Двойной щелчок вернёт исходный размер.").Gap(0,12),
            Split(Space(),Row(cancel,Space(8),apply)).Gap(0,18)).Gap(20,18,20,18);
        ((FrameworkElement)win.Content).Width=Math.Min(395,SystemParameters.WorkArea.Width-60);
        if (win.ShowDialog()!=true) return;
        if (current=="report")
        {
            reportTab=InitialView;
            ShowPage(current);
        }
    }

    private int InitialView => prefs.PauseView switch { 1=>-1,2=>0,3=>-2,_=>-3 };

    private FrameworkElement WithJournal(FrameworkElement main, BattleReport report, Button toggle)
    {
        var grid=new Grid();
        bool left=prefs.JournalDock==1, bottom=prefs.JournalDock==2;
        int outside=left?0:2, work=left?2:0;
        var col=new ColumnDefinition();
        var row=new RowDefinition();
        if (bottom)
        {
            grid.RowDefinitions.Add(new RowDefinition());
            grid.RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto });
            grid.RowDefinitions.Add(row);
        }
        else
        {
            grid.ColumnDefinitions.Add(left?col:new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });
            grid.ColumnDefinitions.Add(left?new ColumnDefinition():col);
        }
        var splitter=new GridSplitter {
            ResizeDirection=bottom?GridResizeDirection.Rows:GridResizeDirection.Columns,
            ResizeBehavior=GridResizeBehavior.PreviousAndNext,
            HorizontalAlignment=HorizontalAlignment.Stretch, VerticalAlignment=VerticalAlignment.Stretch,
            Width=bottom?double.NaN:9,Height=bottom?9:double.NaN,
            Background=Brushes.Transparent,Cursor=bottom?Cursors.SizeNS:Cursors.SizeWE,
            ToolTip="Потяните границу журнала. Двойной щелчок вернёт исходный размер." };
        var journal=JournalInspector(report);
        if (bottom) { Grid.SetRow(splitter,1); Grid.SetRow(journal,2); }
        else { Grid.SetColumn(splitter,1); Grid.SetColumn(journal,outside); }
        grid.Children.Add(main);
        grid.Children.Add(splitter);
        grid.Children.Add(journal);
        bool narrow=false, peek=false;
        void Arrange()
        {
            double extent=bottom?grid.ActualHeight:grid.ActualWidth;
            if (extent<=0) return;
            narrow=extent<(bottom?510:870);
            if (!narrow) peek=false;
            bool open=narrow?peek:prefs.ShowJournal;
            double min=bottom?245:304;
            double maximum=Math.Max(min,Math.Min(760,narrow?extent*.92:extent-(bottom?240:522)));
            double size=open?Math.Clamp(bottom?prefs.JournalHeight:prefs.JournalWidth,min,maximum):0;
            if (bottom)
            {
                Grid.SetRowSpan(main,narrow?3:1);
                row.MinHeight=open?min:0;
                row.MaxHeight=open?maximum:0;
                row.Height=new GridLength(size);
            }
            else
            {
                Grid.SetColumn(main,narrow?0:work);
                Grid.SetColumnSpan(main,narrow?3:1);
                col.MinWidth=open?min:0;
                col.MaxWidth=open?maximum:0;
                col.Width=new GridLength(size);
            }
            journal.Visibility=splitter.Visibility=open?Visibility.Visible:Visibility.Collapsed;
            toggle.Background=ColorOf(open?Selected:Surface2);
            toggle.ToolTip=(open?"Скрыть":"Показать")+" журнал   ·   Ctrl+Alt+I";
            System.Windows.Automation.AutomationProperties.SetItemStatus(toggle,open?"Открыт":"Закрыт");
        }
        void StoreSize()
        {
            if (bottom) prefs.JournalHeight=row.ActualHeight;
            else prefs.JournalWidth=col.ActualWidth;
            SavePrefs();
        }
        grid.SizeChanged+=(_,_)=>Arrange();
        splitter.DragCompleted+=(_,_)=>StoreSize();
        splitter.KeyUp+=(_,_)=>StoreSize();
        splitter.MouseDoubleClick+=(_,_)=>{
            if (bottom) prefs.JournalHeight=270; else prefs.JournalWidth=370;
            Arrange(); SavePrefs();
        };
        void Toggle()
        {
            if (narrow) peek=!peek;
            else { prefs.ShowJournal=!prefs.ShowJournal; SavePrefs(); }
            Arrange();
        }
        toggleBattleJournal=Toggle;
        grid.Unloaded+=(_,_)=>{ if (toggleBattleJournal==Toggle) toggleBattleJournal=null; };
        grid.PreviewKeyDown+=(_,e)=>
        {
            if (e.Key!=Key.Escape || !peek || e.OriginalSource is TextBox { Text.Length: > 0 }) return;
            peek=false;
            Arrange();
            toggle.Focus();
            e.Handled=true;
        };
        return grid;
    }

    // В больших боях журнал содержит десятки тысяч строк. Элементы создаются
    // только для видимой части списка и используются повторно при прокрутке.
    private sealed class EventList(Func<Entry,FrameworkElement> display) : ListBox
    {
        protected override void PrepareContainerForItemOverride(DependencyObject container, object item)
        {
            base.PrepareContainerForItemOverride(container,item);
            if (container is ListBoxItem row && item is Entry entry)
            {
                row.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                row.Padding=new Thickness(0);
                row.Content=display(entry);
            }
        }
    }

    private FrameworkElement JournalInspector(BattleReport report)
    {
        var dock=new DockPanel();
        var people=report.Units.ToDictionary(u=>u.Id);
        var types=report.Journal.Select(e=>e.Event).Distinct().OrderBy(Translate).ToArray();
        if (inspectorType!=null && !types.Contains(inspectorType)) inspectorType=null;
        var search=Input(inspectorQuery,double.NaN);
        var type=Choices(new[]{"Все типы"}.Concat(types.Select(Translate)),Array.IndexOf(types,inspectorType)+1,double.NaN);
        var level=Choices(["Главное","Обычно","Всё"],inspectorLevel,114);
        level.Height=level.MinHeight=type.Height=type.MinHeight=29;
        var count=Label("",12,Muted);
        var details=new Border();
        string Tint(Entry e)
        {
            var team=people.GetValueOrDefault(e.Subject)?.Side ??
                (e.Event=="control" ? e.Target : e.Subject);
            return team==report.Sides[0].Side ? FirstTeam : team==report.Sides[1].Side ? SecondTeam : Muted;
        }
        FrameworkElement LineView(Entry e)
        {
            var label=Translate(e.Event);
            if (e.Value != null && e.Event is "stage-start" or "stage-end" or "roll" or "volley") label+=" · "+e.Value;
            var top=Split(ReportLabel(label,13,Ink,true), Label(Time(e.TimeMs),12,Muted).Gap(8));
            var text=ReportLabel(EventDescription(e),12);
            return new Border { BorderBrush=ColorOf(Tint(e)), BorderThickness=new Thickness(3,0,0,0),
                Child=Stack(top,text.Gap(0,3)).Gap(9,4,8,4) };
        }
        var events=new EventList(LineView) { BorderThickness=new Thickness(0),Background=ColorOf(Surface),
            HorizontalContentAlignment=HorizontalAlignment.Stretch };
        events.Resources[SystemColors.HighlightBrushKey]=ColorOf(Selected);
        events.Resources[SystemColors.InactiveSelectionHighlightBrushKey]=ColorOf(Selected);
        ScrollViewer.SetHorizontalScrollBarVisibility(events,ScrollBarVisibility.Disabled);
        VirtualizingPanel.SetVirtualizationMode(events,VirtualizationMode.Recycling);
        var none=Label("Нет подходящих событий",13,Muted);
        none.HorizontalAlignment=HorizontalAlignment.Center;
        var content=new Grid();
        content.Children.Add(events);
        content.Children.Add(none);
        var filters=Stack(ReportSearchBox(dock,search,"Поиск в журнале"),type.Gap(0,6));
        var filter=Btn("Фильтр",()=>{});
        filter.Padding=new Thickness(7,5,7,5);
        void DisplayFilters()
        {
            filters.Visibility=showJournalFilters?Visibility.Visible:Visibility.Collapsed;
            filter.Content=inspectorType!=null || inspectorQuery.Length!=0 ? "Фильтр •" : "Фильтр";
            filter.Background=ColorOf(showJournalFilters ? Selected : Surface2);
        }
        filter.Click+=(_,_)=>{showJournalFilters=!showJournalFilters; DisplayFilters();};
        dock.AddHandler(PreviewKeyDownEvent,new KeyEventHandler((_,e)=>
        {
            if (e.Key!=Key.F || Keyboard.Modifiers!=ModifierKeys.Control || showJournalFilters) return;
            showJournalFilters=true;
            DisplayFilters();
            search.Focus();
            search.SelectAll();
            e.Handled=true;
        }),true);
        DisplayFilters();
        var close=Btn("×",()=>toggleBattleJournal?.Invoke());
        close.ToolTip="Скрыть журнал";
        close.Padding=new Thickness(6,4,6,4);
        close.BorderThickness=new Thickness(0);
        close.Background=Brushes.Transparent;
        var header=Stack(Split(Label("Журнал",14,Ink,true),Row(level,filter.Gap(6),close.Gap(5))),filters.Gap(0,6)).Gap(10,9,8,7);
        void Expand()
        {
            expandJournal=true;
            journalSearch=inspectorQuery;
            journalScope=null;
            ShowPage("journal");
        }
        var full=Btn("Полный журнал  ↗",Expand);
        full.Padding=new Thickness(8,4,8,4);
        var footer=Split(count,full).Gap(10,6,10,8);
        DockPanel.SetDock(header,Dock.Top);
        DockPanel.SetDock(footer,Dock.Bottom);
        DockPanel.SetDock(details,Dock.Bottom);
        dock.Children.Add(header);
        dock.Children.Add(footer);
        dock.Children.Add(details);
        dock.Children.Add(content);

        void Fill()
        {
            var selected=inspectorSelection;
            var rows=report.Journal.Where(e=>MatchesEvent(e,inspectorLevel,inspectorType,inspectorQuery,people)).ToArray();
            Array.Reverse(rows);
            count.Text=$"{rows.Length:N0} из {report.Journal.Length:N0}";
            none.Visibility=rows.Length==0?Visibility.Visible:Visibility.Collapsed;
            events.ItemsSource=rows;
            if (selected!=null && rows.Contains(selected)) events.SelectedItem=selected;
            else events.SelectedIndex=rows.Length>0?0:-1;
            if (events.SelectedItem!=null) events.ScrollIntoView(events.SelectedItem);
        }
        events.SelectionChanged+=(_,_)=>
        {
            inspectorSelection=events.SelectedItem as Entry;
            if (inspectorSelection is not {} e) { details.Child=null; return; }
            var detail=EventDetails(e);
            string? unit=people.ContainsKey(e.Subject) ? e.Subject : e.Target!=null && people.ContainsKey(e.Target) ? e.Target : null;
            if (unit!=null)
            {
                var member=Btn("Открыть участника",()=>SelectReportView(1,unit));
                member.Padding=new Thickness(7,4,7,4);
                member.HorizontalAlignment=HorizontalAlignment.Left;
                detail.Children.Add(member.Gap(0,7));
            }
            var scroller=Scroll(detail);
            scroller.MaxHeight=146;
            details.Child=PanelOf(scroller,10,Surface2,6).Gap(7,6,7);
        };
        events.PreviewKeyDown+=(_,e)=>{ if(e.Key==Key.Enter) { e.Handled=true; Guard(Expand); } };
        events.MouseDoubleClick+=(_,e)=>
        {
            if (e.OriginalSource is DependencyObject from && ItemsControl.ContainerFromElement(events,from) is ListBoxItem)
                Guard(Expand);
        };
        level.SelectionChanged+=(_,_)=>
        {
            inspectorLevel=level.SelectedIndex;
            if (inspectorLevel!=2 && type.SelectedIndex>0) type.SelectedIndex=0;
            else Fill();
        };
        type.SelectionChanged+=(_,_)=>
        {
            inspectorType=type.SelectedIndex>0?types[type.SelectedIndex-1]:null;
            DisplayFilters();
            if (inspectorType!=null && inspectorLevel!=2) level.SelectedIndex=2;
            else Fill();
        };
        search.TextChanged+=(_,_)=>
        {
            inspectorQuery=search.Text.Trim();
            DisplayFilters();
            if (inspectorQuery.Length>0 && inspectorLevel!=2) level.SelectedIndex=2;
            else Fill();
        };
        Fill();
        return PanelOf(dock,0,Surface,8);
    }

    // Графики строятся по фактическим отметкам журнала. Между событиями
    // значение не меняется. Для одновременных записей берём последнее состояние.
    private FrameworkElement ReportCharts(BattleReport report)
    {
        if (report.TimeMs==0)
            return Label("Графики появятся после первой отметки времени.",13,Muted);
        var units=report.Units.ToDictionary(u=>u.Id,u=>u.Side);
        var teams=report.Sides;
        var owners=new Dictionary<string,string?>();
        var taken=new int[2];
        var assisted=new int[2];
        var controls=new List<(long Time,int First,int Second)> { (0,0,0) };
        var services=new List<(long Time,int First,int Second)> { (0,0,0) };
        static void Change(List<(long Time,int First,int Second)> series,long time,int[] values)
        {
            if (series[^1].Time==time) series.RemoveAt(series.Count-1);
            series.Add((time,values[0],values[1]));
        }
        foreach (var e in report.Journal)
        {
            if (e.Event=="control")
            {
                for (int i=0;i<2;i++)
                {
                    if (owners.GetValueOrDefault(e.Subject)==teams[i].Side) taken[i]--;
                    if (e.Target==teams[i].Side) taken[i]++;
                }
                owners[e.Subject]=e.Target;
                Change(controls,e.TimeMs,taken);
            }
            if (e.Event=="service-end" && units.TryGetValue(e.Subject,out string? team))
            {
                assisted[team==teams[0].Side?0:1]++;
                Change(services,e.TimeMs,assisted);
            }
        }
        FrameworkElement Draw(string title,List<(long Time,int First,int Second)> series)
        {
            int max=Math.Max(1,series.Max(s=>Math.Max(s.First,s.Second)));
            var chart=new Grid { Height=125 };
            chart.Children.Add(new Border { BorderBrush=ColorOf(Line),BorderThickness=new Thickness(0,1,0,1) });
            chart.Children.Add(new Border { Background=ColorOf(Line),Height=1 });
            var area=new Canvas { Width=600,Height=125 };
            for (int i=0;i<2;i++)
            {
                var trace=new System.Windows.Shapes.Polyline { Stroke=ColorOf(i==0?FirstTeam:SecondTeam),
                    StrokeThickness=2, StrokeLineJoin=PenLineJoin.Round };
                if (i==1) trace.StrokeDashArray=new DoubleCollection { 5,3 };
                double last=125;
                foreach (var item in series)
                {
                    var x=600d*item.Time/report.TimeMs;
                    if (x>0) trace.Points.Add(new(x,last));
                    last=125d*(1-(i==0?item.First:item.Second)/(double)max);
                    trace.Points.Add(new(x,last));
                }
                trace.Points.Add(new(600,last));
                area.Children.Add(trace);
            }
            chart.Children.Add(new Viewbox { Stretch=Stretch.Fill,Child=area });
            var axis=new DockPanel();
            var ticks=new DockPanel { Width=44 };
            var high=Label(max.ToString(),12,Muted);
            DockPanel.SetDock(high,Dock.Top);
            ticks.Children.Add(high);
            var zero=Label("0",12,Muted);
            zero.VerticalAlignment=VerticalAlignment.Bottom;
            ticks.Children.Add(zero);
            axis.Children.Add(ticks);
            axis.Children.Add(chart);
            var legend=Pair(ReportLabel($"━━  {teams[0].Side}  ·  {series[^1].First:N0}",13,FirstTeam,true),
                ReportLabel($"┄┄  {teams[1].Side}  ·  {series[^1].Second:N0}",13,SecondTeam,true));
            return PanelOf(Stack(Label(title,15,Ink,true),legend.Gap(0,7),axis.Gap(0,12),
                Split(Label("00:00:00",12,Muted),Label(Time(report.TimeMs),12,Muted)).Gap(44,7)),14,radius:8);
        }
        return Scroll(Stack(Draw("Точки под контролем",controls),Draw("Завершённые работы служб",services).Gap(0,12)).Gap(0,0,5));
    }
}
