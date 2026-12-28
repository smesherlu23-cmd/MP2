using System.Windows.Automation;
using System.Windows.Threading;

namespace MP.Desktop;

internal sealed partial class MainWindow
{
    // Просмотр не заполняет Session.Active и не изменяет выбранный архивный вариант.
    private sealed class Playback(RunRecord source, ReplayTimeline timeline, int index, BattleReport frame)
    {
        public readonly RunRecord Source = source;
        public readonly ReplayTimeline Timeline = timeline;
        public int Index = index;
        public BattleReport Frame = frame;
        public int Speed = 1;
        public string? Marker;
        public Action? Pause;
    }

    private Playback? playback;
    private CancellationTokenSource? openingReplay;
    private bool IsReplay => playback != null && ReferenceEquals(playback.Source, data.Result);
    private bool IsRunningReport => data.Active != null || IsReplay && playback!.Frame.Reasons.Length == 0;
    private BattleReport? CurrentReport => IsReplay ? playback!.Frame : data.Last;

    private void LeaveReplayView(string destination)
    {
        openingReplay?.Cancel();
        if (playback == null) return;
        playback.Pause?.Invoke();
        playback.Pause = null;
        if (!IsReplay || destination is not ("journal" or "report")) playback = null;
    }

    private void FinishReplay()
    {
        ResetReportFilters();
        ShowPage("report");
    }

    private async void OpenReplay(Entry? focus = null)
    {
        if (data.Result is not {} saved || data.Active != null || openingReplay != null) return;
        using var request = new CancellationTokenSource();
        openingReplay = request;
        var token = request.Token;
        try
        {
            var existing = IsReplay ? playback : null;
            existing?.Pause?.Invoke();
            notice.Text = existing == null ? "Проверяем точность повтора…" : "Переходим к событию…";
            var view = await Task.Run(() =>
            {
                var track = existing?.Timeline ?? new ReplayTimeline(saved,token);
                int index = track.IndexAt(focus?.TimeMs ?? 0);
                return new Playback(saved,track,index,track.Frame(index,token));
            },token);
            if (token.IsCancellationRequested || !ReferenceEquals(saved,data.Result) || !IsVisible) return;
            openingReplay = null;
            EnterReplay(view,focus);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (token.IsCancellationRequested) return;
            notice.Text = "Повтор не открыт. " + ex.GetBaseException().Message;
        }
        finally
        {
            if (openingReplay == request) openingReplay = null;
        }
    }

    private void EnterReplay(Playback view, Entry? focus)
    {
        ResetReportFilters();
        playback = view;
        boardPoint = focus?.Point;
        inspectorSelection = focus;
        if (focus != null && !Important(focus)) inspectorLevel=2;
        reportTab = -3;
        ShowPage("report");
    }

    private void VerifyReplayViewing()
    {
        var saved=data.Result!;
        var track=new ReplayTimeline(saved);
        int middle=track.Last/2;
        var frame=track.Frame(middle);
        EnterReplay(new Playback(saved,track,middle,frame),frame.Journal.LastOrDefault());
        App.Render(root,Path.Combine(folder,"replay.png"));
        App.Render(root,Path.Combine(folder,"replay-small.png"),1000,605);
        SelectReportView(1);
        ShowPage("journal");
        if (CurrentReport!=frame || !IsReplay || data.Active!=null)
            throw new InvalidOperationException("Смена представления потеряла отметку повтора.");
        ShowPage("report");
        FinishReplay();
        if (IsReplay || !ReferenceEquals(saved.Report,CurrentReport))
            throw new InvalidOperationException("При выходе из повтора не восстановлен исходный отчёт.");
    }

    private FrameworkElement ReplayControls(Playback view, Action<BattleReport> refresh)
    {
        var track = view.Timeline;
        int target = view.Index;
        var clock = ReportLabel("",14,Accent,true);
        var count = ReportLabel("");
        var slider = new Slider
        {
            Minimum=0, Maximum=track.Last, Value=view.Index, TickFrequency=1,
            IsSnapToTickEnabled=true, IsMoveToPointEnabled=true, IsEnabled=track.Last>0,
            SmallChange=1, LargeChange=Math.Max(1,track.Last/10), VerticalAlignment=VerticalAlignment.Center,
            ToolTip="Перемотка по отметкам событий"
        };
        AutomationProperties.SetName(slider,"Отметка повтора");
        var types = track.EventTypes.OrderBy(Translate).ToList();
        var marker = Choices(new[] { "Любое событие" }.Concat(types.Select(Translate)),
            view.Marker == null ? 0 : types.IndexOf(view.Marker)+1,168);
        marker.ToolTip = "Какие события искать кнопками «Назад» и «Вперёд»";
        var speed = Choices(["0,5×","1×","2×","4×"],view.Speed,78);
        speed.ToolTip = "Темп просмотра по отметкам. При 1× показывается одна отметка в секунду.";
        var timer = new DispatcherTimer(DispatcherPriority.Background);
        bool playing=false, syncing=false;
        CancellationTokenSource? seek=null;
        Button first=null!,back=null!,play=null!,forward=null!,last=null!;
        first=Btn("В начало",()=>Go(0));
        back=Btn("Назад",()=>Jump(false));
        play=Btn("Пуск",TogglePlay,true);
        play.MinWidth=84;
        forward=Btn("Вперёд",()=>Jump(true));
        last=Btn("В конец",()=>Go(track.Last));
        var buttons=Row(first,back.Gap(5),play.Gap(5),forward.Gap(5),last.Gap(5));
        foreach (Button b in buttons.Children) b.Padding=new Thickness(9,5,9,5);
        var line=Split(buttons,Row(marker,Space(8),speed));
        var ruler=Split(slider.Gap(13,0,13),count);
        DockPanel.SetDock(clock,Dock.Left);
        ruler.Children.Insert(0,clock);
        var strip=Stack(ruler,line.Gap(0,6));

        void Sync()
        {
            syncing=true;
            slider.Value=target;
            syncing=false;
            clock.Text=$"{Time(track.Times[target])}  /  {Time(track.Times[^1])}";
            clock.ToolTip=clock.Text;
            count.Text=$"{target+1:N0} из {track.Times.Count:N0}"+(target==view.Index?"":"  ·  Загрузка…");
            count.ToolTip="Отметки журнала";
            first.IsEnabled=target>0;
            last.IsEnabled=target<track.Last;
            back.IsEnabled=track.Adjacent(target,false,view.Marker)!=null;
            forward.IsEnabled=track.Adjacent(target,true,view.Marker)!=null;
            play.Content=playing?"Пауза":target==track.Last?"Сначала":"Пуск";
            play.IsEnabled=track.Last>0;
            AutomationProperties.SetName(play,(string)play.Content);
        }

        void Stop()
        {
            timer.Stop();
            playing=false;
            seek?.Cancel();
            target=view.Index;
            Sync();
        }

        void Jump(bool next)
        {
            if (track.Adjacent(target,next,view.Marker) is int index) Go(index);
        }

        void TogglePlay()
        {
            if (playing) { Stop(); return; }
            playing=true;
            Go(target==track.Last?0:target+1,automatic:true);
        }

        // Не блокируем оконный поток на пересчёте. Во время перетаскивания
        // курсора пропускаем промежуточные запросы и оставляем последний.
        async void Go(int index, bool automatic=false, bool drag=false)
        {
            timer.Stop();
            seek?.Cancel();
            using var request = new CancellationTokenSource();
            seek=request;
            var token=request.Token;
            playing=automatic;
            target=index;
            Sync();
            try
            {
                if (drag) await Task.Delay(100,token);
                var frame = await Task.Run(()=>track.Frame(index,token),token);
                if (token.IsCancellationRequested || playback!=view || !IsVisible) return;
                view.Index=index;
                view.Frame=frame;
                inspectorSelection=null;
                refresh(frame);
                if (target==track.Last) playing=false;
                Sync();
                if (playing) timer.Start();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (token.IsCancellationRequested) return;
                Stop();
                notice.Text="Повтор остановлен. "+ex.GetBaseException().Message;
            }
            finally
            {
                if (seek==request) seek=null;
            }
        }

        void SetSpeed() => timer.Interval=TimeSpan.FromMilliseconds(2000 >> view.Speed);
        SetSpeed();
        speed.SelectionChanged+=(_,_)=>{ if (speed.SelectedIndex>=0) { view.Speed=speed.SelectedIndex; SetSpeed(); } };
        marker.SelectionChanged+=(_,_)=>{ view.Marker=marker.SelectedIndex<=0?null:types[marker.SelectedIndex-1]; Sync(); };
        timer.Tick+=(_,_)=>{ if (playing && target<track.Last) Go(target+1,automatic:true); else Stop(); };
        slider.ValueChanged+=(_,_)=>{ if (!syncing) Go((int)Math.Round(slider.Value),drag:true); };
        view.Pause=Stop;
        strip.Unloaded+=(_,_)=>Stop();
        Sync();
        return PanelOf(strip,10,radius:8);
    }
}
