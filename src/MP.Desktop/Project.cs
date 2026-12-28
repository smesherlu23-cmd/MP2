using Microsoft.Win32;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace MP.Desktop;

internal sealed partial class MainWindow
{
    private sealed record ArchiveRow(RunInfo Info)
    {
        public string Number => $"№{Info.Id}";
        public string Battle => Info.Battle;
        public string Duration => Time(Info.TimeMs);
        public bool Selected => Info.Selected;
        public override string ToString() => $"{Battle}  {Number}  {Duration}";
    }

    private static TextBlock ProjectNote(string text) => new()
    {
        Text = text, Foreground = ColorOf(Muted), TextWrapping = TextWrapping.Wrap, FontSize = 13,
        VerticalAlignment = VerticalAlignment.Center
    };

    private static FrameworkElement ProjectEmpty(string glyph, string title, string explanation,
        string action, Action run)
    {
        var items = Stack(Icon(glyph, Blue, 31), Space(0,14), Label(title,19,Ink,true), Space(0,6),
            ProjectNote(explanation), Space(0,19), Btn(action,run));
        items.MaxWidth = 435;
        items.HorizontalAlignment = HorizontalAlignment.Center;
        items.VerticalAlignment = VerticalAlignment.Center;
        foreach (FrameworkElement item in items.Children)
        {
            item.HorizontalAlignment = HorizontalAlignment.Center;
            if (item is TextBlock text) text.TextAlignment = TextAlignment.Center;
        }
        return items.Gap(16,22,16,22);
    }

    // При обновлении архива после выбора сохраняем фильтр и строку.
    // При новом входе из отчёта всегда показываем открытый вариант.
    private (long Id, string Query, int Filter)? archiveReturn;

    private FrameworkElement ArchivePage()
    {
        using var store = data.Store.OpenArchive();
        var rows = store.List().Reverse().Select(r => new ArchiveRow(r)).ToArray();
        var screen = new DockPanel();
        var title = Label("Бои",22,Ink,true);
        if (rows.Length == 0)
        {
            DockPanel.SetDock(title,Dock.Top);
            screen.Children.Add(title);
            screen.Children.Add(ProjectEmpty("\uE81C","Архив пока пуст",
                "После расчёта здесь появится отчёт. Каждый новый вариант боя сохранится отдельно.",
                "К сценариям",()=>ShowPage("scenarios")));
            return screen;
        }

        var state = archiveReturn;
        archiveReturn = null;
        long? focused = state?.Id ?? data.RunId;
        int filter = state?.Filter ?? 0;
        var search = Input(state?.Query ?? "",191);
        search.ToolTip = "Название боя или номер варианта";
        var list = new ProjectArchiveList();
        var inspector = new Border();
        var results = new Border();
        var pair = Pair(PanelOf(list,7).Gap(0,0,8),PanelOf(Scroll(inspector),19).Gap(8));
        var heading = Stack(
            Split(title,Row(Btn("Сравнить варианты",()=>CompareVariants(focused),false,"\uE8FD"),Space(8),Btn("Общая статистика",Statistics,false,"\uE9D2"))),
            Label($"Вариантов в архиве — {rows.Length:N0}     ·     В статистике — {rows.Count(x=>x.Selected):N0}",13,Muted).Gap(0,4),
            Split(Segments(["Все варианты","В статистике"],filter,i=>{ filter=i; Fill(); }),
                Row(Label("Название или №",13,Muted),Space(9),search)).Gap(0,21,0,14));
        DockPanel.SetDock(heading,Dock.Top);
        screen.Children.Add(heading);
        screen.Children.Add(results);

        void Fill()
        {
            string query = search.Text.Trim();
            var matches = rows.Where(x => (filter == 0 || x.Selected) &&
                (x.Battle.Contains(query,StringComparison.OrdinalIgnoreCase) || x.Number.Contains(query))).ToArray();
            if (matches.Length == 0)
            {
                if (filter != 0 && !rows.Any(x => x.Selected))
                    results.Child = ProjectEmpty("\uE9D2","Пока нет выбранных боёв",
                        "Выберите по одному варианту каждого боя для общей статистики.",
                        "Все варианты",()=>ShowPage("archive"));
                else
                    results.Child = ProjectEmpty("\uE721","Ничего не найдено",
                        "Попробуйте другое название или номер варианта.","Сбросить поиск",search.Clear);
                return;
            }
            results.Child = pair;
            var target = matches.FirstOrDefault(x => x.Info.Id == focused) ?? matches[0];
            list.ItemsSource = matches;
            list.SelectedItem = target;
            list.ScrollIntoView(target);
        }

        void OpenRow()
        {
            if (list.SelectedItem is ArchiveRow row) OpenVariant(row.Info.Id);
        }

        list.MouseDoubleClick += (_,e) =>
        {
            if (e.OriginalSource is DependencyObject origin &&
                ItemsControl.ContainerFromElement(list,origin) is ListBoxItem) Guard(OpenRow);
        };
        list.PreviewKeyDown += (_,e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            Guard(OpenRow);
        };
        list.SelectionChanged += (_,_) =>
        {
            if (list.SelectedItem is not ArchiveRow row) return;
            long id = row.Info.Id;
            focused = id;
            void Choose(bool apply)
            {
                archiveReturn = (id,search.Text,filter);
                try { ChooseVariant(id,apply); }
                finally { archiveReturn = null; }
            }
            inspector.Child = ArchiveDetails(row,Choose);
            if (inspector.Parent is ScrollViewer scroll) scroll.ScrollToTop();
        };
        search.TextChanged += (_,_) => Fill();
        Fill();
        return screen;
    }

    private FrameworkElement ArchiveDetails(ArchiveRow row, Action<bool> choose)
    {
        long id = row.Info.Id;
        void MakeDraft()
        {
            using var db = data.Store.OpenArchive();
            if (ReplaceDraft(db.Get(id).Scenario)) ShowPage("review");
        }
        void Replay()
        {
            using var db = data.Store.OpenArchive();
            Files.Replay(db.Get(id));
            notice.Text = $"Повтор №{id} совпал с сохранённым отчётом и журналом.";
        }

        var menu = new ContextMenu();
        var more = Btn("Ещё",()=>menu.IsOpen=true);
        menu.PlacementTarget = more;
        menu.Placement = PlacementMode.Bottom;
        void Command(string title, Action run)
        {
            var item = new MenuItem { Header=title };
            item.Click += (_,_)=>Guard(run);
            menu.Items.Add(item);
        }
        Command("Загрузить условия в черновик…",MakeDraft);
        Command("Проверить точный повтор",Replay);
        var name = Label(row.Battle,21,Ink,true);
        name.ToolTip = row.Battle;
        var stats = row.Selected
            ? (FrameworkElement)Row(Icon("\uE73E",Teal),Space(7),Label("Уже в статистике",14,Teal,true))
            : Btn("Только статистика",()=>choose(false));
        return Stack(
            Label($"Вариант №{id}",13,Muted,true), name.Gap(0,4),
            Label($"{row.Duration}   ·   Начальное число {row.Info.Seed}",13,Muted).Gap(0,7),
            Row(Btn("Открыть отчёт",()=>OpenVariant(id),true),Space(8),more).Gap(0,16),
            new Border { Background=ColorOf(Line), Height=1 }.Gap(0,20,0,17),
            stats,
            ProjectNote("В статистику входит один вариант каждого боя. Карточки участников останутся прежними.").Gap(0,7,0,17),
            Btn("Статистика и карточки",()=>choose(true)),
            ProjectNote("Вариант войдёт в статистику и обновит карточки в проекте. Перед переносом вы увидите сводку изменений.").Gap(0,7));
    }

    private void ChooseVariant(long id, bool apply=false)
    {
        if (apply)
        {
            var p = data.Store.Preview(id);
            string[]? replace = p.CanApply ? [] : ResolveConflicts(p);
            if (replace == null) return;
            int changed = p.ChangedAfter(replace.ToHashSet(StringComparer.Ordinal));
            string resolution = p.CanApply ? "" :
                $"\nКонфликты   ·   заменить {replace.Length}, сохранить прежние {p.Cards.Length - replace.Length}";
            string old = p.PreviousRunId switch
            {
                null => "Первый перенос",
                long number when number == id => "Этот вариант уже перенесён. Карточки останутся прежними.",
                long number => $"Вместо варианта №{number}"
            };
            if (!Confirm($"«{p.Battle}»   ·   Вариант №{id}\n{old}\n\nИзменится карточек — {changed}{resolution}\n" +
                $"Разница расхода между вариантами — {p.AmmoDelta:+0;-0;0}\n" +
                $"Изменение числа выбывших в отчётах — {p.UnavailableDelta:+0;-0;0}\n\n" +
                "Выбрать весь вариант для статистики и перенести указанные изменения в состав проекта? Черновик останется прежним.")) return;
            data.Store.Apply(id, p, replace);
        }
        else
        {
            using var db = data.Store.OpenArchive();
            var variant = db.Get(id);
            var prior = db.List().SingleOrDefault(x => x.Selected && x.Battle == variant.Scenario.Id);
            if (prior?.Id == id)
            {
                notice.Text = $"Вариант №{id} уже выбран для статистики";
                return;
            }
            static string Diff(RunRecord r) => $"выбыло {r.Report.Sides.Sum(s=>s.Unavailable)}, расход {r.Report.Sides.Sum(s=>s.Spent)}";
            string old = prior == null ? "Для этого боя ещё нет выбранного варианта." :
                $"Сейчас №{prior.Id} — {Diff(db.Get(prior.Id))}";
            if (!Confirm($"«{variant.Scenario.Id}»\n\n{old}\nВариант №{id} — {Diff(variant)}\n\nВыбрать вариант №{id} для статистики? Карточки останутся без изменений.")) return;
            db.Select(id);
        }
        ShowPage(current);
        notice.Text = $"Вариант №{id} выбран для статистики" + (apply ? " и перенесён в состав" : "");
    }

    private void Statistics()
    {
        var win = Dialog("Статистика сыгранных боёв");
        win.SizeToContent = SizeToContent.Manual;
        win.ResizeMode = ResizeMode.CanResize;
        win.Width = Math.Min(1090, SystemParameters.WorkArea.Width - 48);
        win.Height = Math.Min(710, SystemParameters.WorkArea.Height - 48);
        win.MinWidth = Math.Min(760, win.Width);
        win.MinHeight = Math.Min(460, win.Height);
        win.Content = Label("Собираем результаты выбранных боёв…", 16, Muted).Gap(24);
        using var cancel = new CancellationTokenSource();
        win.Closed += (_, _) => cancel.Cancel();
        win.Loaded += async (_, _) =>
        {
            try
            {
                var token = cancel.Token;
                var (runs, stats) = await Task.Run(() =>
                {
                    using var db = data.Store.OpenArchive();
                    var selected = db.List().Where(r => r.Selected).ToArray();
                    var stats = BattleStatistics.FromSelected(selected.Select(r =>
                    {
                        token.ThrowIfCancellationRequested();
                        return db.Get(r.Id);
                    }));
                    return (selected, stats);
                }, token);
                if (!token.IsCancellationRequested)
                    win.Content = StatisticsPanel(win, runs, stats).Gap(20,18,20,18);
            }
            catch (OperationCanceledException) when (!win.IsVisible) { }
            catch (Exception ex)
            {
                if (win.IsVisible) win.Content = ProjectNote(ex.GetBaseException().Message).Gap(24);
            }
        };
        win.ShowDialog();
    }

    private FrameworkElement ProjectPage(bool showRoster)
    {
        var cards = data.Store.Cards();
        var trophies = data.Store.Trophies();
        var content = new Border();

        FrameworkElement FileActions()
        {
            static FrameworkElement FileRow(string glyph,string accent,string tint,string name,string note,
                string command,Action run,bool primary=false)
            {
                var layout = new DockPanel();
                var symbol = PanelOf(Icon(glyph,accent,20),10,tint,11,tint);
                symbol.VerticalAlignment = VerticalAlignment.Center;
                var button = Btn(command,run,primary);
                button.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(symbol,Dock.Left);
                DockPanel.SetDock(button,Dock.Right);
                layout.Children.Add(symbol);
                layout.Children.Add(button);
                layout.Children.Add(Stack(Label(name,16,Ink,true),ProjectNote(note).Gap(0,5)).Gap(15,0,20));
                return layout.Gap(0,18,0,18);
            }

            var files = PanelOf(Stack(
                FileRow("\uE74E",Blue,Selected,"Резервная копия",
                    "Сохраните сценарии, изображения, историю расчётов и карточки участников в одном файле.",
                    "Создать ZIP",Backup,true),
                new Border { Height=1, Background=ColorOf(Line) }.Gap(57),
                FileRow("\uE777",Violet,VioletWash,"Восстановление проекта",
                    "Копия заменит весь проект. Перед заменой программа сохранит текущие данные.",
                    "Восстановить из ZIP…",Restore),
                new Border { Height=1, Background=ColorOf(Line) }.Gap(57),
                FileRow("\uE8B5",Teal,GreenWash,"Импорт из старого MP",
                    "Сопоставьте типы бойцов и машин. Новые группы добавятся к текущему черновику.",
                    "Выбрать JSON…",Import)),0);
            files.Padding = new Thickness(20,3,20,3);
            var info = Label(folder,13,Muted);
            info.ToolTip = folder;
            return Stack(files,Label("Папка проекта",14,Ink,true).Gap(0,24),info.Gap(0,6));
        }

        FrameworkElement Inventory(bool items)
        {
            if (items && trophies.Length == 0 || !items && cards.Length == 0)
                return ProjectEmpty(items ? "\uE7B8" : "\uE716",
                    items ? "Трофеев пока нет" : "Карточки пока не перенесены",
                    items ? "Здесь появятся трофеи из вариантов, которые вы перенесли в состав проекта." :
                        "В разделе «Бои» выберите нужный вариант и нажмите «Статистика и карточки».",
                    "Открыть бои",()=>ShowPage("archive"));

            if (!items) return Roster(cards);
            var search = Input("",200);
            var view = new Border();
            void Filter()
            {
                bool Match(params string?[] values) => values.Any(x =>
                    x?.Contains(search.Text.Trim(),StringComparison.OrdinalIgnoreCase) == true);
                var grid = Table(trophies.Where(i=>Match(i.Id,i.Equipment,i.Owner,i.Origin)).Select(i=>new {
                    Номер=i.Id,Предмет=i.Equipment,Ранее=i.Origin,Владелец=i.Owner,Остаток=i.Ammo }).ToArray(),320);
                view.Child = grid.Items.Count == 0
                    ? ProjectEmpty("\uE721","Ничего не найдено","Уточните запрос или очистите строку поиска.",
                        "Сбросить поиск",search.Clear)
                    : grid;
            }
            search.TextChanged += (_,_)=>Filter();
            Filter();
            return Stack(Row(Label("Предмет, № или владелец",13,Muted),Space(9),search),
                ProjectNote("Трофеи из перенесённых вариантов.").Gap(0,10,0,14),view);
        }

        var tabs = Segments(["Файлы",$"Состав · {cards.Length:N0}",$"Трофеи · {trophies.Length:N0}"],showRoster?1:0,
            i => content.Child = i == 0 ? FileActions() : Inventory(i == 2));
        content.Child = showRoster?Inventory(false):FileActions();
        return Stack(Label("Проект",22,Ink,true),tabs.Gap(0,19,0,16),content,Space(0,14));
    }

    private void Backup()
    {
        var dlg=new SaveFileDialog { Filter="Проект MP|*.zip",FileName=$"MP-{DateTime.Now:yyyyMMdd-HHmmss}.zip" };
        if (dlg.ShowDialog(this)!=true) return;
        if (data.Store.Draft==null) data.Store.SaveDraft(data.Draft);
        data.Store.Backup(dlg.FileName);
        notice.Text="Резервная копия сохранена";
    }

    private void Restore()
    {
        var dlg=new OpenFileDialog { Filter="Проект MP|*.zip" };
        if (dlg.ShowDialog(this)!=true || !CanReplace()) return;
        if (!Confirm(data.Store.Inspect(dlg.FileName)+"\n\nЗаменить текущий проект? Перед заменой будет создана резервная копия.")) return;
        data.Store.Restore(dlg.FileName);
        data.Change(data.Store.Draft??data.Templates.Values.First(),true);
        ResetNavigation();
        if (!RecoverBattle()) ShowPage("home");
    }

    private void Import()
    {
        var dlg=new OpenFileDialog { Filter="Состав MP|*.json" };
        if (dlg.ShowDialog(this)!=true || !CanReplace()) return;
        var json=File.ReadAllText(dlg.FileName);
        var draft=data.Draft;
        var win=Dialog("Импорт состава из старого MP");
        var side=Choices(draft.Groups.Select(x=>x.Side).Distinct());
        var point=Choices(draft.Points.Select(x=>x.Id));
        var fields=Stack();
        var summary=Label("",13,Muted);
        summary.Width=560;
        summary.TextWrapping=TextWrapping.Wrap;
        var mappings=new Dictionary<string,ComboBox>();
        LegacyPreview Preview()
        {
            var map=mappings.Where(x=>x.Value.SelectedIndex>0)
                .ToDictionary(x=>x.Key,x=>(string)x.Value.SelectedItem);
            var result=Legacy.Preview(draft,json,(string)side.SelectedItem,(string)point.SelectedItem,map);
            summary.Text=$"Будет добавлено участников — {result.Added}. Без соответствия — {result.Unknown.Length}.\n"+
                string.Join("\n",result.Warnings);
            return result;
        }
        foreach (var id in Preview().Unknown)
        {
            var choices=Choices(new[]{"Пропустить"}.Concat(draft.Rules.Models.Select(m=>m.Id)),0,235);
            mappings[id]=choices;
            fields.Children.Add(Split(Label(id),choices).Gap(0,7));
            choices.SelectionChanged+=(_,_)=>Guard(()=>Preview());
        }
        side.SelectionChanged+=(_,_)=>Guard(()=>Preview());
        point.SelectionChanged+=(_,_)=>Guard(()=>Preview());
        var content=Stack(Row(Field("Сторона",side),Space(14),Field("Разместить в точке",point)),
            fields,summary.Gap(0,14));
        var scroll=Scroll(content);
        scroll.Height=390;
        scroll.Width=605;
        win.Content=Stack(scroll,Btn("Подтвердить перенос в черновик",()=>
        {
            var result=Preview();
            if (result.Added==0) throw new ArgumentException("Сопоставьте хотя бы один тип.");
            if (!Confirm($"Добавить {result.Added} участников? Несопоставленные записи будут пропущены.")) return;
            data.Change(result.Result);
            win.DialogResult=true;
        },true).Gap(0,16)).Gap(20,20,20,20);
        if (win.ShowDialog()==true) ShowPage("home");
    }
}
