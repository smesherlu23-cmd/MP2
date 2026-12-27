using Microsoft.Win32;
using System.Windows.Input;

namespace MP.Desktop;

internal sealed partial class MainWindow : Window
{
    private static readonly Dictionary<string,string> sections = new()
    {
        ["home"]="Главное", ["scenarios"]="Сценарии", ["archive"]="Бои", ["forces"]="Силы",
        ["units"]="Шаблоны", ["rulesets"]="Наборы правил", ["help"]="Справка", ["project"]="Проект",
        ["review"]="Сценарий", ["journal"]="Журнал", ["report"]="Бой", ["roster"]="Состав проекта"
    };
    private static readonly Dictionary<string,string> forms = new()
    {
        ["scenario"]="Параметры", ["field"]="Участки боя", ["links"]="Связи", ["districts"]="Застройка",
        ["groups"]="Силы", ["models"]="Шаблоны", ["gear"]="Оснащение", ["personal"]="Личные карточки",
        ["transfer"]="Переводы", ["orders"]="Приказы", ["goals"]="Задачи", ["decisions"]="Решения ГМа",
        ["support"]="Артиллерия", ["air"]="Авиация", ["profiles"]="Профили поддержки",
        ["work"]="Работы", ["supply"]="Склады", ["rules"]="Правила"
    };
    private readonly Session data;
    private readonly Grid root = new() { Background=ColorOf(Paper) };
    private readonly TextBlock notice = Label("",13,Muted);
    private readonly Border page = new();
    private readonly string folder;
    private string current = "";
    private CancellationTokenSource? activeRun;
    private readonly Button interrupt;
    private Editor? editor;
    private readonly Border editorHost = new();
    private TextBlock saveState = Label("",13,Muted);

    internal MainWindow(string folder)
    {
        this.folder = folder;
        data = new Session(folder);
        Title = "Echelon Commander  ·  MP";
        Width = Math.Min(1340,SystemParameters.WorkArea.Width-18);
        Height = Math.Min(870,SystemParameters.WorkArea.Height-20);
        MinWidth = Math.Min(1000,Width);
        MinHeight = Math.Min(605,Height);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        Foreground = ColorOf(Ink);
        Background = ColorOf(Paper);
        UseLayoutRounding = true;
        Content = root;
        interrupt = Btn("Приостановить",() => activeRun?.Cancel());
        interrupt.Visibility = Visibility.Collapsed;
        BuildChrome();
        PreviewKeyDown += Shortcuts;
        PreviewMouseDown += (_,e) =>
        {
            if (e.ChangedButton is not (MouseButton.XButton1 or MouseButton.XButton2)) return;
            e.Handled=true;
            Guard(()=>Travel(e.ChangedButton==MouseButton.XButton2));
        };
        AllowDrop = true;
        PreviewDragOver += (_,e) =>
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            e.Effects=CanImport(e) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled=true;
        };
        PreviewDrop += (_,e) =>
        {
            if (!CanImport(e)) return;
            e.Handled=true;
            Guard(()=>OpenFile(((string[])e.Data.GetData(DataFormats.FileDrop))[0]));
        };
        Closing += (_,e) =>
        {
            if (activeRun != null) { e.Cancel = true; activeRun.Cancel(); return; }
            if (data.Active != null && !Confirm("Закрыть программу и потерять незавершённый расчёт? Черновик останется."))
            { e.Cancel=true; return; }
            if (!CommitCurrent())
                e.Cancel = !Confirm("В сценарии есть ошибки. Закрыть программу и потерять несохранённые изменения?");
        };
        ShowPage("home");
    }

    private bool CanImport(DragEventArgs e) => activeRun == null && data.Active == null &&
        e.Data.GetData(DataFormats.FileDrop) is string[] { Length:1 } files &&
        string.Equals(Path.GetExtension(files[0]),".json",StringComparison.OrdinalIgnoreCase);

    private bool CommitCurrent() => (current!="review" || CommitReview()) && SaveEditor(false);

    private void ReleaseEditor()
    {
        editorHost.Child=null;
        editor=null;
    }

    private void ShowPage(string id,string? side=null,int? index=null,bool add=false)
    {
        if (data.Active != null && id is not ("report" or "journal")) id="report";
        bool editing=forms.ContainsKey(id);
        notice.Text="";
        if (current=="review" && !CommitReview()) return;
        if (editor != null)
        {
            var previousResult = data.RunId;
            if (!SaveEditor(editing)) return;
            if (id is "report" or "journal" && data.RunId==null && previousResult is long previous)
                data.Variant(previous);
            if (!editing) ReleaseEditor();
        }
        if (editing)
        {
            if (editor == null)
            {
                editor=new Editor(data.Draft,id);
                editor.RecordSelected+=()=>
                {
                    if (editor==null || current!=editor.SectionKey) return;
                    Remember();
                    UpdateRail();
                };
                editor.SectionNavigated+=section=>
                {
                    current=section;
                    SaveEditor(true);
                    Remember();
                    UpdateRail();
                };
            }
            else if (!editor.NavigateTo(id)) return;
            if (index is int row) editor.SelectRecord(row);
            else if (side!=null) editor.FocusSide(side);
            if (add) editor.AddRecord(side:side);
        }
        current=id;
        Remember();
        UpdateRail();
        if (editing && editorHost.Child==editor) return;
        page.Child = id switch
        {
            "home" => Scroll(HomePage()),
            "scenarios" or "forces" or "units" or "rulesets" => Catalogue(id),
            "review" => Review(),
            "archive" => ArchivePage(),
            "project" or "roster" => Scroll(ProjectPage(id=="roster")),
            "help" => Scroll(HelpPage()),
            "journal" when data.Last is {} journal => Journal(journal),
            "report" when data.Last is {} report => Report(report),
            _ when editing => EditStage(),
            _ => ProjectEmpty("\uE81C","Нет выбранного боя","Начните бой из сценария или откройте результат из каталога.","К боям",()=>ShowPage("archive"))
        };
    }

    private bool SaveEditor(bool allowIncomplete)
    {
        if (editor == null) return true;
        if (!editor.TryRead(out var draft)) return false;
        try
        {
            if (Files.Write(draft) != Files.Write(data.Draft))
            {
                new Battle(draft).Step();
                data.Change(draft);
                UpdateRail();
            }
            saveState.Text="Сохранено";
            saveState.Foreground=ColorOf(Muted);
            notice.Text="";
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or InvalidDataException)
        {
            saveState.Text="Есть несохранённые изменения";
            saveState.Foreground=ColorOf(Clay);
            notice.Text="Проверьте данные. "+ex.GetBaseException().Message;
            if (!allowIncomplete) MessageBox.Show(this,notice.Text+"\nМожно перейти к другому разделу редактора и исправить связанные поля.",
                "MP · Черновик не сохранён",MessageBoxButton.OK,MessageBoxImage.Warning);
            return allowIncomplete;
        }
    }

    private FrameworkElement EditStage()
    {
        var pane = new DockPanel();
        saveState = Label("Изменения сохраняются при переходе",12,Muted);
        var discard=LinkButton("Отменить правки",()=>
        {
            if (!Confirm("Отменить изменения с последнего сохранения этого сценария?")) return;
            ReleaseEditor();
            ShowPage(current);
        });
        var foot=Split(Row(discard,Space(10),saveState),
            Row(Btn("Сохранить",()=>SaveEditor(false)),Space(7),Btn("К сценарию",()=>ShowPage("review"),true))).Gap(0,10);
        DockPanel.SetDock(foot,Dock.Bottom);
        pane.Children.Add(foot);
        if (editorHost.Parent is Panel old) old.Children.Remove(editorHost);
        editorHost.Child=editor;
        pane.Children.Add(editorHost);
        return pane;
    }

    private void Shortcuts(object sender,KeyEventArgs e)
    {
        if (activeRun != null) return;
        var key=e.Key==Key.System ? e.SystemKey : e.Key;
        var mods=Keyboard.Modifiers;
        if (mods==ModifierKeys.Alt && key is Key.Left or Key.Right)
        {
            e.Handled=true;
            Guard(()=>Travel(key==Key.Right));
            return;
        }
        if (current=="report" && key==Key.I && mods==(ModifierKeys.Control|ModifierKeys.Alt))
        { e.Handled=true; toggleBattleJournal?.Invoke(); return; }
        if (mods!=ModifierKeys.Control) return;
        Action? action=key switch
        {
            Key.B=>ToggleRail,
            Key.K=>SearchAll,
            Key.S when editor!=null || current=="review" => ()=>
            {
                if (!CommitCurrent()) return;
                if (data.Store.Draft==null) data.Store.SaveDraft(data.Draft);
                notice.Text="Сценарий сохранён в проекте";
                UpdateRail();
            },
            Key.S=>SaveCopy,
            Key.O when data.Active==null=>Open,
            Key.N when data.Active==null=>()=>NewBattle(),
            Key.Enter when current=="review" && startReady=>()=>Run(),
            Key.Z or Key.Y when Keyboard.FocusedElement is not TextBox && !IsBattle =>()=>Undo(key==Key.Y),
            Key.Add or Key.OemPlus=>()=>Zoom(.1),
            Key.Subtract or Key.OemMinus=>()=>Zoom(-.1),
            Key.D0 or Key.NumPad0=>()=>Zoom(0),
            _=>null
        };
        if (action!=null) { e.Handled=true; Guard(action); }
    }

    private void Undo(bool forward)
    {
        if (data.Active!=null || activeRun!=null || IsBattle || !CommitCurrent()) return;
        if (!(forward ? data.CanRedo : data.CanUndo)) return;
        ReleaseEditor();
        data.Undo(forward);
        ShowPage(current);
        notice.Text=forward?"Правка повторена":"Последняя сохранённая правка отменена";
    }

    private static ScrollViewer Scroll(UIElement content) => new()
    {
        Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
    };

    private bool CanReplace() => data.Active == null || Confirm("Заменить приостановленный расчёт? Его текущее состояние будет потеряно.");

    private void OpenVariant(long id)
    {
        if (!CanReplace() || !CommitCurrent()) return;
        ReleaseEditor();
        data.Variant(id);
        ResetReportFilters();
        ShowPage("report");
    }

    private void Open()
    {
        var dlg = new OpenFileDialog { Filter = "Сценарии MP|*.json" };
        if (dlg.ShowDialog(this) != true) return;
        OpenFile(dlg.FileName);
    }

    private void OpenFile(string fileName)
    {
        if (ReplaceDraft(Files.Load(fileName))) ShowPage("review");
    }

    private void SaveCopy()
    {
        if (!CommitCurrent()) return;
        var dlg = new SaveFileDialog { Filter = "Сценарий MP|*.json", FileName = "scenario.json" };
        if (dlg.ShowDialog(this) != true) return;
        File.WriteAllText(dlg.FileName, Files.Write(current is "report" or "journal" ? data.Source : data.Draft));
        notice.Text = "Сценарий сохранён в " + dlg.FileName;
    }

    private async void Run(bool step = false, bool stop = false, int steps = 1)
    {
        if (activeRun != null || !CommitCurrent()) return;
        activeRun = new CancellationTokenSource();
        var token = activeRun.Token;
        interrupt.Visibility = Visibility.Visible;
        rail.IsEnabled = toolsBar.IsEnabled = page.IsEnabled = false;
        notice.Text = "Идёт расчёт…";
        try
        {
            await Task.Run(() =>
            {
                for (int i=0; i<steps; i++)
                {
                    data.Resume(step || steps>1, stop, token);
                    if (token.IsCancellationRequested || data.Active==null) break;
                }
            });
            ResetReportFilters();
            ShowPage("report");
        }
        catch (Exception ex)
        {
            data.ClearFailedRun();
            ShowPage("review");
            notice.Text = "Проверьте условия сценария";
            MessageBox.Show(this,ex.GetBaseException().Message, "MP · Расчёт прерван");
        }
        finally
        {
            activeRun.Dispose();
            activeRun = null;
            interrupt.Visibility = Visibility.Collapsed;
            rail.IsEnabled = toolsBar.IsEnabled = page.IsEnabled = true;
        }
    }

}
