using System.Windows.Automation;
using System.Windows.Controls.Primitives;

namespace MP.Desktop;

internal sealed partial class MainWindow
{
    private void OpenRuleStudio()
    {
        if (data.Active != null || activeRun != null || !CommitCurrent()) return;
        playback?.Pause?.Invoke();
        var win = Dialog("Редактор правил");
        win.SizeToContent = SizeToContent.Manual;
        win.ResizeMode = ResizeMode.CanResize;
        win.Width = Math.Min(1120, SystemParameters.WorkArea.Width-36);
        win.Height = Math.Min(790, SystemParameters.WorkArea.Height-42);
        win.MinWidth = Math.Min(win.Width,840);
        win.MinHeight = Math.Min(win.Height,480);
        win.Content = RuleStudioPanel(win).Gap(22,18,22,18);
        if (win.ShowDialog()!=true) return;
        ReleaseEditor();
        ShowPage(current=="rules" ? "rules" : "review");
        notice.Text = "Правила изменены только в текущем сценарии. Ctrl+Z отменяет всю правку.";
    }

    private FrameworkElement RuleStudioPanel(Window win)
    {
        var scenario=data.Draft;
        var initial=scenario.Rules;
        var reference=initial;
        var edited=initial;
        var sources=new List<(string Title,Func<RuleSet> Read)>
        {
            ("До правок",()=>initial),
            ("Стандартные параметры",()=>new RuleSet(initial.Models))
        };
        foreach (var id in data.Store.OtherScenarios())
            sources.Add(("Проект  ·  "+id,()=>data.Store.ReadScenario(id).Rules));
        foreach (var template in data.Templates.Values.OrderBy(x=>x.Id))
            sources.Add(("Пример  ·  "+template.Id,()=>template.Rules));

        var compare=Choices(sources.Select(x=>x.Title),width:double.NaN);
        AutomationProperties.SetName(compare,"Источник правил для сравнения");
        var form=Stack();
        var chart=Stack();
        var previewMessage=ProjectNote("");
        var message=ProjectNote("");
        AutomationProperties.SetLiveSetting(message,AutomationLiveSetting.Polite);
        var basis=Input("60",double.NaN);
        var adjustment=Input("0",double.NaN);
        AutomationProperties.SetName(basis,"Базовый шанс в примере, проценты");
        AutomationProperties.SetName(adjustment,"Поправка в примере, процентные пункты");
        var inputs=new List<Func<RuleSet,RuleSet>>();
        var setters=new List<Action<RuleSet>>();
        var renderers=new List<Action>();
        bool filling=false;
        bool dirty=false;
        win.Closing+=(_,e)=>
        {
            if (dirty && !Confirm("Закрыть редактор без сохранения изменённых правил?")) e.Cancel=true;
        };
        var cancel=Btn("Отмена",win.Close);
        cancel.IsCancel=true;
        var apply=Btn("Сохранить правила",()=>
        {
            var next=scenario with { Rules=edited };
            new Battle(next).Step();
            data.Change(next);
            dirty=false;
            win.DialogResult=true;
        },true);

        void Plot()
        {
            chart.Children.Clear();
            if (!int.TryParse(basis.Text,out int chance) || chance is <0 or >100 ||
                !int.TryParse(adjustment.Text,out int delta) || delta is <-100 or >100)
            {
                previewMessage.Text="Укажите базовый шанс от 0 до 100 и поправку от −100 до 100.";
                return;
            }
            previewMessage.Text="Шанс при каждом результате броска. На двух средних гранях поправка кубика равна нулю.";
            void Distribution(string title,RuleSet rules,string tint)
            {
                var preview=RuleComparison.Preview(rules,chance,delta);
                var subtitle=$"D{rules.Dice}  ·  ±{rules.Influence}%";
                chart.Children.Add(Split(Label(title,14,Ink,true), Label(subtitle,13,tint,true)).Gap(0,14,0,9));
                foreach (var face in preview)
                {
                    var value=Label($"{face.Probability:0.##}%",12);
                    value.TextAlignment=TextAlignment.Right;
                    value.Width=61;
                    var number=Label(face.Face.ToString(),12,Muted,true);
                    number.Width=24;
                    var modifier=Label($"{face.Modifier:+0.##;-0.##;0}%",12,Muted);
                    modifier.Width=64;
                    var bar=new Grid { Background=ColorOf(Line),Height=8,VerticalAlignment=VerticalAlignment.Center };
                    bar.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength((double)face.Probability,GridUnitType.Star) });
                    bar.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength((double)(100-face.Probability),GridUnitType.Star) });
                    bar.Children.Add(new Border { Background=ColorOf(tint), CornerRadius=new(3) });
                    var line=new DockPanel();
                    DockPanel.SetDock(value,Dock.Right);
                    line.Children.Add(value);
                    line.Children.Add(number);
                    line.Children.Add(modifier);
                    line.Children.Add(bar);
                    chart.Children.Add(line.Gap(0,1,0,2));
                }
            }
            Distribution("После правок",edited,Accent);
            if (reference.Dice!=edited.Dice || reference.Influence!=edited.Influence)
                Distribution(compare.SelectedIndex==0?"До правок":"Для сравнения",reference,Blue);
            else chart.Children.Add(ProjectNote("Кубик и его влияние совпадают с образцом.").Gap(0,10));
        }

        void Refresh()
        {
            if (filling) return;
            foreach (var render in renderers) render();
            try
            {
                edited=inputs.Aggregate(initial,(current,read)=>read(current));
                message.Foreground=ColorOf(Muted);
                dirty=apply.IsEnabled=edited!=initial;
                message.Text=apply.IsEnabled?"Изменится только этот сценарий. Ctrl+Z отменяет правку.":"Параметры совпадают с исходными.";
                Plot();
            }
            catch (ArgumentException ex)
            {
                message.Foreground=ColorOf(Danger);
                message.Text=ex.Message;
                dirty=true;
                apply.IsEnabled=false;
                chart.Children.Clear();
                previewMessage.Text="Исправьте отмеченные поля для расчёта.";
            }
        }

        void Section(string title)
        {
            var before=Label("Было",12,Muted);
            before.Width=55;
            before.TextAlignment=TextAlignment.Center;
            var after=Label("Стало",12,Muted);
            after.Width=111;
            after.TextAlignment=TextAlignment.Center;
            var copy=Label("Взять из образца",12,Muted);
            copy.Width=114;
            copy.TextAlignment=TextAlignment.Center;
            form.Children.Add(Split(Label(title,15,Ink,true),Row(before,after,copy)).Gap(0,12,0,5));
        }

        void Setting(string name,Func<RuleSet,int> read,Func<RuleSet,int,RuleSet> write,int min=0,int max=100,
            int[]? choices=null,Func<int,string>? format=null)
        {
            string Text(int value)=>format?.Invoke(value)??value.ToString();
            System.Windows.Controls.Control input;
            Func<int?> get;
            Action<RuleSet> set;
            if (choices!=null)
            {
                var combo=Choices(choices.Select(Text),Array.IndexOf(choices,read(initial)),105);
                combo.SelectionChanged+=(_,_)=>Refresh();
                get=()=>combo.SelectedIndex<0?null:choices[combo.SelectedIndex];
                set=rules=>combo.SelectedIndex=Array.IndexOf(choices,read(rules));
                input=combo;
            }
            else
            {
                var box=Input(Text(read(initial)),105);
                box.TextChanged+=(_,_)=>Refresh();
                get=()=>int.TryParse(box.Text,out int number) && number>=min && number<=max ? number : null;
                set=rules=>box.Text=Text(read(rules));
                input=box;
            }
            AutomationProperties.SetName(input,name);
            var baseline=Label(Text(read(initial)),12,Muted);
            baseline.Width=55;
            baseline.TextAlignment=TextAlignment.Center;
            baseline.ToolTip=baseline.Text;
            var copy=LinkButton("",()=>set(reference));
            copy.Width=111;
            copy.Padding=new Thickness(4);
            var text=Label(name,13);
            text.TextWrapping=TextWrapping.Wrap;
            text.ToolTip=name;
            renderers.Add(()=>
            {
                int? value=get();
                copy.Content="← "+Text(read(reference));
                copy.ToolTip="Взять «"+name+"» из выбранного образца";
                AutomationProperties.SetName(copy,copy.ToolTip.ToString()!);
                copy.IsEnabled=value!=read(reference);
                input.BorderBrush=ColorOf(value==null?Danger:value==read(initial)?Outline:Accent);
                text.Foreground=ColorOf(value==null?Danger:value==read(initial)?Ink:Accent);
            });
            inputs.Add(rules=>write(rules,get()??throw new ArgumentException(max==int.MaxValue ?
                $"«{name}» должно быть целым числом от {min}." : $"«{name}» должно быть от {min} до {max}.")));
            setters.Add(set);
            form.Children.Add(Split(text,Row(baseline,input.Gap(3,0,3),copy.Gap(3))).Gap(0,3,0,3));
        }

        Section("Бросок и связь");
        Setting("Кубик",r=>r.Dice,(r,v)=>r with { Dice=v },choices:[4,6,8,10,12,20],format:v=>"D"+v);
        Setting("Влияние кубика",r=>r.Influence,(r,v)=>r with { Influence=v },
            choices:Enumerable.Range(0,21).Select(x=>x*5).ToArray(),format:v=>v+"%");
        Setting("Рации",r=>(int)r.Radio,(r,v)=>r with { Radio=(Radio)v },choices:[0,1],format:v=>v==0?"У всех":"Офицеры");
        Setting("Задержка донесения, с",r=>r.ReportSeconds,(r,v)=>r with { ReportSeconds=v },0,int.MaxValue);
        Section("Действия");
        Setting("Действие, с",r=>r.ActionSeconds,(r,v)=>r with { ActionSeconds=v },1,int.MaxValue);
        Setting("Работа службы, с",r=>r.ServiceSeconds,(r,v)=>r with { ServiceSeconds=v },1,int.MaxValue);
        Setting("Штраф за ранение, п. п.",r=>r.WoundPenalty,(r,v)=>r with { WoundPenalty=v });
        Setting("Ранение на борту, %",r=>r.OnBoardInjuryChance,(r,v)=>r with { OnBoardInjuryChance=v });
        Setting("Сбор трофеев",r=>r.Collect?1:0,(r,v)=>r with { Collect=v==1 },choices:[0,1],format:v=>v==0?"Нет":"Да");
        Section("Наблюдение");
        Setting("Интервал, с",r=>r.IntervalSeconds,(r,v)=>r with { IntervalSeconds=v },1,int.MaxValue);
        Setting("Базовый шанс, %",r=>r.Observation,(r,v)=>r with { Observation=v });
        Setting("Движение, п. п.",r=>r.MovingBonus,(r,v)=>r with { MovingBonus=v },-100);
        Setting("Порог крупной группы",r=>r.LargeGroup,(r,v)=>r with { LargeGroup=v },1,int.MaxValue);
        Setting("Численность, п. п.",r=>r.VisibleBonus,(r,v)=>r with { VisibleBonus=v });
        Setting("Длительность, п. п.",r=>r.WatchBonus,(r,v)=>r with { WatchBonus=v });
        Setting("Время до максимума, с",r=>r.WatchSeconds,(r,v)=>r with { WatchSeconds=v },1,int.MaxValue);
        Section("Условия");
        Setting("Общая поправка, п. п.",r=>r.Conditions,(r,v)=>r with { Conditions=v },-100);
        Setting("Погода, п. п.",r=>r.Weather,(r,v)=>r with { Weather=v },-100);
        Setting("Освещение, п. п.",r=>r.Light,(r,v)=>r with { Light=v },-100);

        void Fill(RuleSet rules)
        {
            filling=true;
            try { foreach (var set in setters) set(rules); }
            finally { filling=false; }
            Refresh();
        }
        int lastSource=0;
        compare.SelectionChanged+=(_,_)=>Guard(()=>
        {
            int index=compare.SelectedIndex;
            if (index<0 || index==lastSource) return;
            try { reference=sources[index].Read(); }
            catch { compare.SelectedIndex=lastSource; throw; }
            lastSource=index;
            Refresh();
        });
        basis.TextChanged+=(_,_)=>Refresh();
        adjustment.TextChanged+=(_,_)=>Refresh();
        var borrow=Btn("Взять все параметры",()=>Fill(RuleComparison.Borrow(initial,reference)));
        var reset=Btn("Сбросить правки",()=>Fill(initial));
        var heading=Stack(Label("Правила   /   "+scenario.Id,21,Ink,true),
            Split(Field("Образец для сравнения",compare),Row(borrow,reset.Gap(7)).Gap(12,21)).Gap(0,12),
            ProjectNote("Стрелка переносит одно значение из образца. Состав, оснащение, поддержка и застройка сохранятся.").Gap(0,8,0,14));
        var footer=Split(message.Gap(0,0,12),Row(cancel,apply.Gap(8))).Gap(0,13);
        var layout=new DockPanel();
        DockPanel.SetDock(heading,Dock.Top);
        DockPanel.SetDock(footer,Dock.Bottom);
        layout.Children.Add(heading);
        layout.Children.Add(footer);
        var preview=Stack(Label("Пример проверки",17,Ink,true),
            ProjectNote("Числа примера не сохраняются в правилах.").Gap(0,5),
            Pair(Field("Шанс, %",basis).Gap(0,0,4),Field("Поправка, п. п.",adjustment).Gap(4)).Gap(0,10),
            previewMessage.Gap(0,8),chart);
        var right=PanelOf(Scroll(preview.Gap(0,0,8)),14);
        var grid=new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(1.6,GridUnitType.Star),MinWidth=462 });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(1,GridUnitType.Star),MinWidth=255 });
        Grid.SetColumn(right,1);
        grid.Children.Add(PanelOf(Scroll(form.Gap(0,0,8)),12).Gap(0,0,12));
        grid.Children.Add(right);
        layout.Children.Add(grid);
        Refresh();
        return layout;
    }
}
