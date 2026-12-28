using System.Windows.Input;

namespace MP.Desktop;

internal sealed partial class MainWindow
{
    private sealed record RosterRow(UnitResult _Unit)
    {
        public string Номер => _Unit.Id;
        public string Имя => _Unit.Name??"—";
        public string Сторона => _Unit.Side;
        public string Группа => _Unit.Group;
        public string Вид => _Unit.Model;
        public string Состояние => State(_Unit);
        public string Статус => _Unit.Reason;
        public int Боезапас => _Unit.Ammo;
        public string Оснащение => _Unit.Equipment??"—";
    }

    private FrameworkElement Roster(UnitResult[] cards)
    {
        var search=Input("",190);
        var side=Choices(new[]{"Все стороны"}.Concat(cards.Select(c=>c.Side).Distinct().Order()),0,150);
        var rows=cards.Select(u=>new RosterRow(u)).ToArray();
        var list=Table(rows,318);
        list.SelectionMode=DataGridSelectionMode.Extended;
        list.FrozenColumnCount=1;
        var history=Btn("История",ViewHistory,false,"\uE81C");
        var apply=Btn("В черновик…",Apply,true);
        var all=Btn("Выбрать найденные",SelectAll);
        var count=Label("",13,Muted);
        void SelectAll() => list.SelectAll();
        void Refresh()
        {
            int n=list.SelectedItems.Count;
            count.Text=$"Выбрано  {n:N0} из {list.Items.Count:N0}";
            apply.IsEnabled=n>0;
            history.IsEnabled=n==1;
            all.IsEnabled=list.Items.Count>0;
        }
        void Filter()
        {
            string query=search.Text.Trim();
            list.ItemsSource=rows.Where(r=>(side.SelectedIndex<=0 || r.Сторона==(string)side.SelectedItem) &&
                (query.Length==0 || new[]{r.Номер,r.Имя,r.Группа,r.Вид,r.Состояние,r.Статус,r.Оснащение}
                    .Any(text=>text.Contains(query,StringComparison.OrdinalIgnoreCase)))).ToArray();
            if (list.Items.Count>0) list.SelectedIndex=0;
            Refresh();
        }
        void ViewHistory()
        {
            if (list.SelectedItems.Count==1 && list.SelectedItem is RosterRow row) CardHistory(row._Unit);
        }
        void Apply()
        {
            if (!CanReplace() || list.SelectedItems.Count==0) return;
            var ids=list.SelectedItems.Cast<RosterRow>().Select(r=>r.Номер).ToArray();
            var preview=data.Store.PreviewCards(data.Draft,ids);
            if (preview.Changed==0)
            {
                notice.Text=preview.Matched==0 ? "В черновике нет выбранных номеров." : "Все совпавшие карточки уже применены.";
                return;
            }
            if (!Confirm($"Черновик «{data.Draft.Id}»\nСовпало номеров — {preview.Matched}. Будет обновлено — {preview.Changed}. " +
                $"Отсутствует в черновике — {preview.Missing}.\n\nЗаменить индивидуальные состояния и оснащение выбранных участников? " +
                "Группы, расстановка и приказы сохранятся. Ctrl+Z отменяет всю операцию.")) return;
            data.Change(preview.Updated);
            ShowPage("review");
            notice.Text=$"В черновике обновлено карточек — {preview.Changed}. Ctrl+Z отменяет перенос.";
        }
        list.SelectionChanged+=(_,_)=>Refresh();
        list.MouseDoubleClick+=(_,e)=>{
            if (e.OriginalSource is DependencyObject origin &&
                ItemsControl.ContainerFromElement(list,origin) is DataGridRow) Guard(ViewHistory);
        };
        list.PreviewKeyDown+=(_,e)=>{
            if (e.Key!=Key.Enter) return;
            e.Handled=true;
            Guard(ViewHistory);
        };
        side.SelectionChanged+=(_,_)=>Filter();
        search.TextChanged+=(_,_)=>Filter();
        Filter();
        return Stack(Split(Row(Label("Поиск",13,Muted),Space(9),search,Space(9),side),all),
            ProjectNote("Отбор по имени, номеру, группе, состоянию и оснащению. Выберите несколько строк с Ctrl или Shift. " +
                "Двойной щелчок открывает историю участника.").Gap(0,10,0,12),
            list,Split(count,Row(history,Space(8),apply)).Gap(0,12));
    }

    private void CardHistory(UnitResult card)
    {
        var win=ArchiveWindow("История участника");
        using var cancel=new CancellationTokenSource();
        win.Closed+=(_,_)=>cancel.Cancel();
        win.Content=Label("Читаем историю из архива…",15,Muted).Gap(22);
        win.Loaded+=async (_,_)=>{
            var token=cancel.Token;
            try
            {
                var history=await Task.Run(()=>data.Store.History(card.Id,token),token);
                if (!token.IsCancellationRequested)
                    win.Content=CardHistoryPanel(win,card,history).Gap(20,18,20,18);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) { win.Content=ProjectNote(ex.GetBaseException().Message).Gap(22); }
        };
        win.ShowDialog();
    }

    private FrameworkElement CardHistoryPanel(Window win,UnitResult card,CardVisit[] history)
    {
        var trials=new CheckBox { Content="Также пробные варианты", VerticalAlignment=VerticalAlignment.Center };
        var source=history.SingleOrDefault(h=>h.Latest);
        var body=new DockPanel();
        var table=new Border();
        var facts=ProjectNote("");
        CardVisit? selected=null;
        void Open(bool events)
        {
            if (selected is not {} visit) return;
            win.Close();
            OpenVariant(visit.Run.Id);
            if (data.RunId!=visit.Run.Id || !events) return;
            var u=visit.Participant;
            ViewEvents(new(1,u.Id,u.Name??u.Id,State(u)+" · "+u.Group));
        }
        var events=Btn("События участника",()=>Open(true),true,"\uE8A5");
        var report=Btn("Открыть отчёт",()=>Open(false));
        var heading=Stack(Split(Label(card.Name==null?card.Id:$"{card.Name}   ·   {card.Id}",22,Ink,true),trials),
            Label($"{card.Model}   ·   {State(card)}   ·   {card.Group}   ·   Боезапас {card.Ammo}",14).Gap(0,6),
            ProjectNote($"Сыграно боёв — {history.Count(v=>v.Run.Selected)}. " +
                (source==null?"":$"Текущая карточка из варианта №{source.Run.Id}. ")+
                "Записи сопоставлены по личному номеру. Вариант в статистике и источник карточки могут отличаться.").Gap(0,8,0,14));
        DockPanel.SetDock(heading,Dock.Top);
        var footer=Stack(facts.Gap(0,10,0,12),Split(Btn("Закрыть",win.Close),Row(report,Space(8),events)));
        DockPanel.SetDock(footer,Dock.Bottom);
        body.Children.Add(heading);
        body.Children.Add(footer);
        body.Children.Add(table);
        void Fill()
        {
            var rows=history.Where(h=>h.Applied || h.Run.Selected || trials.IsChecked==true).Select(v=>new
            {
                Вариант=v.Run.Id, Бой=v.Run.Battle, Статистика=v.Run.Selected?"Да":"—",
                Карточка=v.Latest?"Текущая":v.Applied?"Перенесена":"—",
                Состояние=State(v.Participant),Группа=v.Participant.Group,
                Расход=v.Participant.Spent, Остаток=v.Participant.Ammo, Событий=v.Events, _visit=v
            }).ToArray();
            var grid=Table(rows);
            void Select()
            {
                selected=rows.FirstOrDefault(r=>ReferenceEquals(r,grid.SelectedItem))?._visit;
                report.IsEnabled=selected!=null;
                events.IsEnabled=selected?.Events>0;
                facts.Text=selected is {} v?ComparisonText(v.Participant):"Выберите запись.";
            }
            grid.SelectionChanged+=(_,_)=>Select();
            grid.MouseDoubleClick+=(_,e)=>{
                if (e.OriginalSource is DependencyObject origin &&
                    ItemsControl.ContainerFromElement(grid,origin) is DataGridRow) Guard(()=>Open(true));
            };
            table.Child=grid;
            grid.SelectedItem=rows.FirstOrDefault(r=>r._visit==selected)??rows.FirstOrDefault(r=>r._visit.Latest)??rows.FirstOrDefault();
            Select();
        }
        trials.Click+=(_,_)=>Fill();
        Fill();
        return body;
    }
}
