using Microsoft.Win32;

namespace MP.Desktop;

internal sealed partial class MainWindow
{
    private FrameworkElement ArchivePage()
    {
        using var store = data.Store.OpenArchive();
        var rows = store.List().Reverse().Select(r=>new {
            Номер = r.Id, Название=r.Battle, Генератор=r.Seed, Длительность=Time(r.TimeMs),
            Статистика=r.Selected?"Сыгран":"Пробный" }).ToArray();
        var grid = Table(rows);
        grid.SelectedIndex = rows.Length>0 ? 0 : -1;
        long Selected() => grid.SelectedItem == null ? throw new ArgumentException("Выберите вариант в архиве.") :
            rows.Single(row=>row==grid.SelectedItem).Номер;
        void View(bool edit)
        {
            long id = Selected();
            if (!CanReplace()) return;
            if (edit)
            {
                if (!Confirm("Загрузить исходные условия этого расчёта вместо черновика?")) return;
                using var db = data.Store.OpenArchive();
                data.Change(db.Get(id).Scenario);
                ShowPage("home");
            }
            else
            {
                data.Variant(id);
                reportTab = 0;
                ShowPage("report");
            }
        }
        void Choose(bool apply)
        {
            long id = Selected();
            if (apply)
            {
                var p = data.Store.Preview(id);
                if (!p.CanApply)
                    throw new InvalidOperationException("Конфликт карточек. Перенос отменён.\n"+string.Join("\n",p.Conflicts.Take(10)));
                string old = p.PreviousRunId is long number ? $"Вместо №{number}" : "Первый перенос";
                if (!Confirm($"{p.Battle}   ·   №{id}\n{old}\nИзменится карточек — {p.Changed}\nРазница расхода — {p.AmmoDelta:+0;-0;0}\nИзменение числа выбывших — {p.UnavailableDelta:+0;-0;0}\n\nВыбрать результат и перенести в состав?")) return;
                if (!data.Store.Apply(id).CanApply) throw new InvalidOperationException("Карточки изменились. Проверьте конфликты.");
            }
            else
            {
                using var db = data.Store.OpenArchive();
                var variant=db.Get(id);
                var previous=db.Selected().SingleOrDefault(x=>x.Scenario.Id==variant.Scenario.Id);
                string Diff(RunRecord r) => $"выбыло {r.Report.Sides.Sum(s=>s.Unavailable)}, расход {r.Report.Sides.Sum(s=>s.Spent)}";
                var old=previous==null?"Ранее не выбран":$"Было — {Diff(previous)}";
                if (!Confirm($"{old}\nВариант №{id} — {Diff(variant)}\n\nВыбрать для статистики? Карточки останутся без изменений.")) return;
                db.Select(id);
            }
            ShowPage("archive");
            notice.Text = $"Вариант №{id} выбран" + (apply ? " и перенесён в состав" : " для статистики");
        }
        void Replay()
        {
            using var db = data.Store.OpenArchive();
            Files.Replay(db.Get(Selected()));
            notice.Text="Повтор совпал с сохранённым отчётом и журналом.";
        }
        grid.MouseDoubleClick+=(_,_)=>Guard(()=>View(false));
        var heading=Stack(Split(Label("Архив расчётов",24,Ink,true),Btn("Общая статистика",Statistics)),
            Label("Один сыгранный вариант на бой. Остальные можно открыть или сравнить позднее.",13,Muted).Gap(0,7),
            Row(Btn("Открыть",()=>View(false),true),Space(6),Btn("В черновик",()=>View(true)),Space(6),
                Btn("Повторить",Replay),Space(6),Btn("Выбрать для статистики",()=>Choose(false)),Space(6),
                Btn("Перенести в состав",()=>Choose(true))).Gap(0,16,0,14));
        var dock = new DockPanel();
        DockPanel.SetDock(heading,Dock.Top);
        dock.Children.Add(heading);
        if (rows.Length == 0) dock.Children.Add(PanelOf(Label("Рассчитайте бой, чтобы сохранить первый вариант.",15,Muted)));
        else dock.Children.Add(grid);
        return dock;
    }

    private void Statistics()
    {
        using var db = data.Store.OpenArchive();
        var selected = db.Selected();
        var rows=selected.SelectMany(r=>
        {
            var groups=r.Scenario.Groups.ToDictionary(g=>g.Id);
            return r.Report.Units.Where(u=>u.Status!=Status.Pending).Select(u=>new {
                Unit=u,Player=groups[u.InitialGroup].Player??u.Side,Detachment=groups[u.InitialGroup].Detachment??u.InitialGroup,
                Battle=r.Scenario.Id
            });
        }).ToArray();
        var win=Dialog("Статистика сыгранных боёв");
        var search=Input("",260);
        var list=new ContentControl();
        void Fill()
        {
            var view=rows.Where(x=>new[]{x.Player,x.Detachment,x.Unit.Side,x.Battle}.Any(
                name=>name.Contains(search.Text.Trim(),StringComparison.OrdinalIgnoreCase)));
            list.Content=Table(view.GroupBy(x=>(x.Unit.Side,x.Player,x.Detachment)).Select(g=>new {
                Сторона=g.Key.Side,Игрок=g.Key.Player,Отряд=g.Key.Detachment,
                Бои=g.Select(x=>x.Battle).Distinct().Count(),Уникальных=g.Select(x=>x.Unit.Id).Distinct().Count(),
                Участий=g.Count(),Погибли=g.Count(x=>x.Unit.Wound==MP.Domain.Condition.Heavy),
                Плен=g.Count(x=>x.Unit.Captor!=null),Потеряно_машин=g.Count(x=>x.Unit.Machine==Machine.Lost),
                Расход=g.Sum(x=>(long)x.Unit.Spent)
            }).ToArray(),370);
        }
        search.TextChanged+=(_,_)=>Fill();
        Fill();
        var body=Stack(Split(Label($"Сыграно боёв   ·   {selected.Count}",19,Ink,true),
            Row(Label("Сторона, игрок, отряд или бой",13,Muted),Space(8),search)),Space(0,14),list);
        body.Width=950;
        win.Content=body.Gap(20,20,20,20);
        win.ShowDialog();
    }

    private FrameworkElement ProjectPage()
    {
        var cards=data.Store.Cards();
        var trophies=data.Store.Trophies();
        var info = Label(folder,13,Muted);
        info.ToolTip=folder;
        return Stack(Label("Проект ведущего",25,Ink,true),info.Gap(0,5,0,20),
            PanelOf(Stack(Label("Перенос проекта",17,Ink,true),
                Label("Сценарий, изображения, архив и подтверждённые карточки в одном файле.",13,Muted).Gap(0,7),
                Row(Btn("Создать ZIP",Backup,true,"\uE74E"),Space(8),Btn("Восстановить из ZIP",Restore),
                    Space(8),Btn("Импорт из старого MP",Import)).Gap(0,16))),
            Space(0,16),PanelOf(Stack(Split(Label($"Состав    ·    {cards.Length} карточек",18,Ink,true),
                Btn("Применить к черновику",()=>
                {
                    if (cards.Length==0) throw new ArgumentException("Сначала перенесите вариант из архива.");
                    if (!CanReplace() || !Confirm("Обновить состояние и оснащение участников с совпадающими номерами?")) return;
                    data.Change(data.Store.Overlay(data.Draft)); ShowPage("home");
                })),
                Label("Трофеев в подтверждённых результатах — "+trophies.Length,13,Muted).Gap(0,6,0,12),
                Table(cards.Select(u=>new { Номер=u.Id,Группа=u.Group,Имя=u.Name??"—",Вид=u.Model,
                    Состояние=State(u), Боезапас=u.Ammo, Статус=u.Reason }).ToArray(),240),
                Label("Трофеи",16,Ink,true).Gap(0,14,0,10),
                Table(trophies.Select(i=>new { Номер=i.Id,Предмет=i.Equipment,Ранее=i.Origin,Владелец=i.Owner,Остаток=i.Ammo }).ToArray(),150))),
            Space(0,15));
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
        if (dlg.ShowDialog(this)!=true) return;
        if (!Confirm(data.Store.Inspect(dlg.FileName)+"\n\nЗаменить текущий проект? Перед заменой будет создана резервная копия.")) return;
        data.Store.Restore(dlg.FileName);
        data.Change(data.Store.Draft??data.Templates.Values.First());
        ShowPage("home");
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
