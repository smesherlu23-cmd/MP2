namespace MP.Desktop;

internal sealed partial class MainWindow
{
    internal void SmokeTest(string directory)
    {
        void Capture(string name,bool compact=false)
        {
            App.Render(root,Path.Combine(directory,name+".png"));
            if (compact) App.Render(root,Path.Combine(directory,name+"-small.png"),1000,605);
        }
        void Go(string id)
        {
            ShowPage(id);
            if (current!=id) throw new InvalidOperationException("Не удалось открыть "+id);
        }
        Capture("welcome",true);
        void CaptureDialog(string name,FrameworkElement child)
        {
            var surface=new Border { Background=ColorOf(Paper),Child=child };
            App.Render(surface,Path.Combine(directory,name+".png"),1160,750);
            App.Render(surface,Path.Combine(directory,name+"-small.png"),860,540);
        }
        CaptureDialog("designer",DesignerPanel(new Window(),0));
        CaptureDialog("scenario-layout",MapEditorPanel(new Window()));
        CaptureDialog("rule-studio",RuleStudioPanel(new Window()).Gap(22,18,22,18));
        var form = CreateBattleForm(new Window(),data.Templates["Две дороги"]);
        App.Render(new Border { Background=ColorOf(Paper),Child=form },Path.Combine(directory,"new.png"),685,392);
        VerifyForcePicker();
        var picker=ForceForm(new Window(),"Север",()=>{});
        App.Render(new Border { Background=ColorOf(Paper),Child=picker },Path.Combine(directory,"picker.png"),680,541);
        var catalog=picker.FindName("Groups") as DataGrid;
        if (catalog?.SelectedItem is not ForceRow || catalog.Columns[0].ActualWidth<200)
            throw new InvalidOperationException("В окне добавления сил нет выбранной группы или не видно её название.");
        ((TextBox)picker.FindName("Filter")).Text="Юг";
        if (catalog.SelectedItem is not ForceRow { Сторона: "Юг" })
            throw new InvalidOperationException("Поиск по стороне не выбрал подходящую группу.");
        App.Render(new Border { Background=ColorOf(Paper),Child=SearchPanel(new Window(),_=>{}) },
            Path.Combine(directory,"palette.png"),606,466);
        Go("archive");
        Capture("empty");
        var original=Files.Write(data.Draft);
        foreach (var scenario in data.Templates.Values.Append(Starter()))
        {
            _ = new Battle(scenario);
            new Editor(scenario,"scenario").VerifyForms();
        }
        Go("scenario");
        var minutes=(TextBox)editor!.Fields.FindName("Minutes")!;
        minutes.Text="неверно";
        ShowPage("field");
        if (current!="scenario" || minutes.Text!="неверно" || data.Store.Draft!=null)
            throw new InvalidOperationException("Потерян некорректный ввод в первом шаге.");
        minutes.Text="61";
        Go("field");
        if (new Session(directory).Draft.LimitSeconds!=3660)
            throw new InvalidOperationException("Не сохранилось время при смене шага.");
        Go("scenario");
        ((TextBox)editor!.Fields.FindName("Minutes")!).Text="60";
        if (!SaveEditor(false) || Files.Write(data.Store.Draft!)!=original)
            throw new InvalidOperationException("Ручное сохранение черновика не восстановило исходные данные.");
        Go("home");
        Go("review");
        if (!startReady) throw new InvalidOperationException("Недоступен быстрый запуск.");
        Travel(false);
        if (current!="home") throw new InvalidOperationException("Не работает переход назад.");
        Travel(true);
        VerifyReviewPage();
        foreach (var key in new[]{"home","scenarios","forces","units","rulesets","help","scenario","field","groups","orders","support","review"})
        {
            Go(key);
            Capture(key,true);
            if (key=="orders")
            {
                static bool HasDebugText(DependencyObject node)
                {
                    if (node is TextBlock t && t.Text.Contains("Choice {")) return true;
                    for (int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)
                        if (HasDebugText(VisualTreeHelper.GetChild(node,i))) return true;
                    return false;
                }
                if (HasDebugText(root)) throw new InvalidOperationException("Поле приказа показывает имя класса.");
            }
            if (key=="groups")
            {
                editor!.Views.SelectedIndex=1;
                Capture("groups-table",true);
                editor.Views.SelectedIndex=2;
                Capture("groups-cards",true);
                editor.Views.SelectedIndex=0;
                foreach (var section in new[]{"models","gear","personal","transfer"})
                {
                    Go(section);
                    Capture(section);
                }
            }
        }
        ShowPage("orders","Юг");
        if (editor?.FormTitle.Text!="Юг") throw new InvalidOperationException("Открыт приказ другой стороны.");
        Go("review");
        ShowPage("groups","Юг");
        if (editor?.FormTitle.Text!=data.Draft.Groups.First(g=>g.Side=="Юг").Id)
            throw new InvalidOperationException("Выбрана группа другой стороны.");
        Go("review");
        if (original!=Files.Write(data.Draft)) throw new InvalidOperationException("Подготовка изменила исходный сценарий.");
        data.Resume(true,false,default);
        if (data.Active==null) throw new InvalidOperationException("Нет паузы");
        data.KeepPause();
        var recovered=new Session(directory);
        if (!recovered.RestorePause() || Files.Write(recovered.Last)!=Files.Write(data.Last))
            throw new InvalidOperationException("Пауза не восстановилась.");
        ResetReportFilters();
        Go("report");
        ShowPage("project");
        if (current!="report" || data.Active==null || rail.Visibility!=Visibility.Collapsed)
            throw new InvalidOperationException("На паузе открыт экран замены данных.");
        bool originalLight=Theme.Light;
        Theme.SetLight(false);
        Capture("paused",true);
        Theme.SetLight(true);
        Capture("paused-light",true);
        Theme.SetLight(originalLight);
        Go("journal");
        Go("report");
        data.Resume(false,false,default);
        Files.Replay(data.Result!);
        Go("report");
        VerifyReportNavigation();
        using (var db=data.Store.OpenArchive())
        {
            var runs=db.List().ToArray();
            var stats=BattleStatistics.FromSelected(runs.Select(r=>db.Get(r.Id)));
            App.Render(new Border { Background=ColorOf(Paper),Child=StatisticsPanel(new Window(),runs,stats) },
                Path.Combine(directory,"statistics.png"),1000,605);
        }
        ResetReportFilters();
        foreach (var name in new[] {"report","journal","archive","project","home"})
        {
            Go(name);
            Capture(name=="home"?"recent":name,true);
        }
        OpenVariant(data.RunId!.Value);
        reportTab=-2;
        Go("report");
        Capture("charts",true);
        for (int i=1;i<=8;i++)
        {
            reportTab=i;
            Go("report");
            Capture($"tab{i}");
        }
        ResetReportFilters();
        if (original!=Files.Write(data.Draft)) throw new InvalidOperationException("Архив изменил черновик.");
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
        using (var db=data.Store.OpenArchive())
        {
            var ids=db.List().Select(r=>r.Id).Take(2).ToArray();
            var comparison=VariantComparison.Load(db,ids);
            if (comparison.Runs.Length!=2) throw new InvalidOperationException("Не загружены варианты для сравнения.");
            CaptureDialog("comparison",ComparisonPanel(new Window(),comparison));
            CaptureDialog("roster",Roster(data.Result.Report.Units));
        }
        Go("scenarios");
        OpenObject(Objects().Single(x=>x.Section=="scenarios" && x.Title=="Две дороги"));
        if (current!="review" || data.Draft.Id!="Две дороги" || data.Store.OtherScenarios().Length!=1)
            throw new InvalidOperationException("Не переключился сценарий из каталога.");
        var item=Objects().First(x=>x.Section=="forces" && x.Index==1);
        OpenObject(item);
        if (editor?.FormTitle.Text!=item.Title) throw new InvalidOperationException("Каталог открыл другую группу.");
        ToggleFavorite(item);
        if (!Files.Read<Preferences>(File.ReadAllText(SettingsPath)).Stars.Contains(item.Key))
            throw new InvalidOperationException("Избранное не сохранилось.");
        Go("forces");
        Capture("favorite");
        OpenObject(Objects().Single(x=>x.Section=="scenarios" && x.Title=="Бой за деревню"));
        if (current!="review" || data.Draft.Id!="Бой за деревню" || Files.Write(data.Draft.Orders[^1])!=Files.Write(future))
            throw new InvalidOperationException("Потерян ранее изменённый сценарий.");
        Travel(false);
        if (current!="forces" || data.Draft.Id!="Две дороги")
            throw new InvalidOperationException("История открыла каталог другого сценария.");
        Travel(false);
        if (editor?.FormTitle.Text!=item.Title || data.Draft.Id!="Две дороги")
            throw new InvalidOperationException("История не вернула к группе другого сценария.");
        Go("review");
        var initial=Files.Write(data.Draft);
        data.Change(data.Draft with { LimitSeconds=130 });
        Undo(false);
        if (Files.Write(data.Draft)!=initial || !data.CanRedo) throw new InvalidOperationException("Не отменилась правка.");
        Undo(true);
        if (data.Draft.LimitSeconds!=130) throw new InvalidOperationException("Не повторилась правка.");
    }
}
