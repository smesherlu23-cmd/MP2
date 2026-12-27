using Microsoft.Win32;

namespace MP.Desktop;

internal sealed partial class MainWindow : Window
{
    private readonly Session data;
    private readonly Grid root = new() { Background = ColorOf(Paper) };
    private readonly DockPanel body = new();
    private readonly StackPanel menu = new();
    private readonly TextBlock notice = Label("Локальный проект", 12, Muted);
    private readonly Border page = new();
    private readonly Dictionary<string, Button> nav = [];
    private readonly string folder;
    private string current = "home";
    private Action? commitHome;
    private CancellationTokenSource? activeRun;
    private readonly Button interrupt;
    private readonly DockPanel top = new();
    private readonly TextBlock caption = Label("", 14, Ink, true);

    internal MainWindow(string folder)
    {
        this.folder = folder;
        data = new Session(folder);
        Title = "MP   /   Рабочее место ГМа";
        Width = Math.Min(1340,SystemParameters.WorkArea.Width-18);
        Height = Math.Min(870,SystemParameters.WorkArea.Height-20);
        MinWidth = Math.Min(1080, Width); MinHeight = Math.Min(690, Height);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 14;
        Foreground = ColorOf(Ink);
        UseLayoutRounding = true;
        Content = root;
        root.ColumnDefinitions.Add(new() { Width = new GridLength(204) });
        root.ColumnDefinitions.Add(new());
        var rail = new DockPanel { Background = ColorOf(Navy) };
        root.Children.Add(rail);
        var logo = Row(PanelOf(Icon("\uE81E","White",22),9,Blue,9,Blue),Space(11),
            Stack(Label("MP",22,"White",true),Label("Мастер игры",12,"#A7BBD4"))).Gap(20,25,0,32);
        var bottom = Stack(Label("MP  /  "+Battle.Version,12,"#ADC0D8",true),
            Label("Автономный режим",12,"#94A8C2").Gap(0,4)).Gap(23,0,0,22);
        DockPanel.SetDock(logo,Dock.Top); DockPanel.SetDock(bottom,Dock.Bottom);
        rail.Children.Add(logo); rail.Children.Add(bottom);
        rail.Children.Add(new ScrollViewer { Content = menu, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Section("ПОДГОТОВКА");
        Nav("home","Обзор боя","\uE80F");
        Nav("groups","Состав сил","\uE716");
        Nav("models","Оснащение","\uE7B8");
        Nav("field","Поле боя","\uE707");
        Nav("orders","Приказы","\uE8FD");
        Nav("support","Поддержка","\uE90F");
        Nav("rules","Правила","\uE713");
        Section("РЕЗУЛЬТАТЫ");
        Nav("report","Сводка","\uE9D2");
        Nav("journal","Журнал","\uE8A5");
        Nav("archive","Архив","\uE81C");
        Nav("project","Проект","\uE74E");

        Grid.SetColumn(body,1);
        root.Children.Add(body);
        var header = PanelOf(top,0,"White",0);
        top.Margin = new Thickness(26,12,26,12);
        var tools = Row(Btn("Открыть",Open,false,"\uE8E5"), Space(8), Btn("Сохранить как",SaveCopy,false,"\uE74E"));
        DockPanel.SetDock(tools,Dock.Right);
        top.Children.Add(tools);
        top.Children.Add(Row(Label("Рабочее место",13,Muted),Space(12),Icon("\uE76C",Muted,11),Space(12),caption));
        DockPanel.SetDock(header,Dock.Top);
        body.Children.Add(header);
        interrupt = Btn("Приостановить",() => activeRun?.Cancel());
        interrupt.Visibility = Visibility.Collapsed;
        var footer = Split(notice,interrupt).Gap(26,9,26,12);
        DockPanel.SetDock(footer,Dock.Bottom);
        body.Children.Add(footer);
        page.Margin = new Thickness(26,19,26,0);
        body.Children.Add(page);
        Closing += (_,e) =>
        {
            if (activeRun != null) { e.Cancel = true; activeRun.Cancel(); return; }
            if (data.Active != null && !Confirm("Закрыть программу и потерять незавершённый расчёт? Черновик останется."))
                e.Cancel = true;
            if (current == "home" && !e.Cancel)
            {
                try { commitHome?.Invoke(); }
                catch (ArgumentException) { e.Cancel = !Confirm("Поля черновика заполнены неверно. Закрыть без сохранения правок?"); }
            }
        };
        ShowPage("home");
    }

    private void Section(string title) => menu.Children.Add(Label(title,11,"#90A7C6",true).Gap(23,14,0,9));

    private void Nav(string id,string name,string glyph)
    {
        var button = Btn(name,() =>
        {
            if (current == "home") commitHome?.Invoke();
            ShowPage(id);
        });
        button.Content = Row(Icon(glyph,"#B9D2F5"),Space(13),Label(name,14,"#E7EFFA",true));
        button.Tag = name;
        button.HorizontalContentAlignment = HorizontalAlignment.Left;
        button.BorderThickness = new Thickness(0);
        button.Padding = new Thickness(12,10,6,10);
        menu.Children.Add(button.Gap(10,1,10,1));
        nav.Add(id,button);
    }

    private void ShowPage(string id)
    {
        if (id is "models" or "field" or "orders" or "support" or "rules" or "groups")
        {
            if (data.Active != null)
            {
                if (id != "orders") throw new InvalidOperationException("Сначала завершите бой. Во время паузы можно менять будущие приказы.");
                ChangeOrder();
                return;
            }
            var editor = new Editor(data.Draft, id) { Owner = this };
            if (editor.ShowDialog() == true)
            {
                data.Change(editor.Result);
                ShowPage("home");
                notice.Text = "Черновик сохранён на этом компьютере";
            }
            return;
        }
        current = id;
        caption.Text = nav[id].Tag.ToString();
        foreach (var (key,b) in nav) b.Background = key == id ? ColorOf("#294877") : Brushes.Transparent;
        notice.Text = data.Active != null ? "Расчёт приостановлен. Можно проверить журнал и изменить будущий приказ." :
            data.RunId != null ? $"Вариант №{data.RunId}   ·   {data.Result!.Report.Battle}" : "Рабочий черновик   ·   " + data.Draft.Id;
        page.Child = id switch
        {
            "home" => Scroll(Preparation()),
            "archive" => ArchivePage(),
            "project" => Scroll(ProjectPage()),
            _ when data.Last == null => Scroll(Stack(Label("Здесь появятся результаты боя",24,Ink,true),
                Label("Откройте сценарий и запустите расчёт или выберите сохранённый вариант в архиве.").Gap(0,10),
                Row(Btn("Обзор боя",()=>ShowPage("home"),true),Space(8),Btn("Архив",()=>ShowPage("archive"))).Gap(0,18))),
            "journal" => Journal(data.Last!),
            _ => Report(data.Last!)
        };
    }

    private static ScrollViewer Scroll(UIElement content) => new()
    {
        Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
    };

    private bool CanReplace() => data.Active == null || Confirm("Заменить приостановленный расчёт? Его текущее состояние будет потеряно.");

    private void Open()
    {
        var dlg = new OpenFileDialog { Filter = "Сценарии MP|*.json" };
        if (dlg.ShowDialog(this) != true || !CanReplace()) return;
        data.Change(Files.Load(dlg.FileName));
        ShowPage("home");
    }

    private void SaveCopy()
    {
        if (current == "home") commitHome?.Invoke();
        var dlg = new SaveFileDialog { Filter = "Сценарий MP|*.json", FileName = "scenario.json" };
        if (dlg.ShowDialog(this) != true) return;
        File.WriteAllText(dlg.FileName, Files.Write(current is "report" or "journal" ? data.Source : data.Draft));
        notice.Text = "Сценарий сохранён в " + dlg.FileName;
    }

    private async void Run(bool step = false, bool stop = false)
    {
        if (activeRun != null) return;
        activeRun = new CancellationTokenSource();
        var token = activeRun.Token;
        interrupt.Visibility = Visibility.Visible;
        menu.IsEnabled = top.IsEnabled = page.IsEnabled = false;
        notice.Text = "Идёт расчёт…";
        try
        {
            await Task.Run(() => data.Resume(step, stop, token));
            reportTab = 0;
            ShowPage("report");
        }
        catch (Exception ex)
        {
            notice.Text = "Проверьте условия сценария";
            MessageBox.Show(this,ex.GetBaseException().Message, "MP · Расчёт прерван");
        }
        finally
        {
            activeRun.Dispose();
            activeRun = null;
            interrupt.Visibility = Visibility.Collapsed;
            menu.IsEnabled = top.IsEnabled = page.IsEnabled = true;
        }
    }

    internal void SmokeTest(string directory)
    {
        App.Render(root,Path.Combine(directory,"home.png"));
        data.Resume(true,false,default);
        if (data.Active == null) throw new InvalidOperationException("Нет паузы");
        data.Resume(false,false,default);
        Files.Replay(data.Result!);
        foreach (var name in new[] {"report","journal","archive","project"})
        {
            ShowPage(name);
            App.Render(root,Path.Combine(directory,name+".png"));
        }
        for (reportTab = 1; reportTab <= 8; reportTab++)
        {
            ShowPage("report");
            App.Render(root,Path.Combine(directory,$"tab{reportTab}.png"));
        }
        reportTab = 0;
        foreach (var name in new[] {"models","groups","field","orders","support","rules"})
        {
            var editor = new Editor(data.Draft,name);
            if (editor.Content is FrameworkElement content)
            {
                if (content is System.Windows.Controls.Panel layout) layout.Background = ColorOf(Paper);
                App.Render(content,Path.Combine(directory,name+".png"));
            }
            if (name == "groups") editor.VerifyForms();
            editor.Close();
        }
        foreach (var scenario in data.Templates.Values.Where(s => s.Id != data.Draft.Id))
        {
            var other = new Editor(scenario, "groups");
            other.VerifyForms();
            other.Close();
        }
        data.Change(data.Draft);
        data.Resume(true,false,default);
        string target = data.Draft.Groups[0].Id;
        var future = new Order(target,Mission.Reserve,AtSeconds:1);
        data.ChangeOrders(data.Draft with { Orders = [..data.Draft.Orders, future] });
        data.Resume(true,false,default);
        data.Resume(false,true,default);
        if (!data.Result!.Report.Journal.Any(e=>e.Event=="order" && e.TimeMs==1000 && e.Subject==target))
            throw new InvalidOperationException("Вмешательство ГМа не зарегистрировано.");
        Files.Replay(data.Result);
    }
}
