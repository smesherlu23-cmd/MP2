using MP.Domain;
using MP.Engine;

namespace MP.Application;

/// <summary>Просмотр проверенного архивного боя. Одна отметка включает все события
/// этого момента. Движок используется только для вычисления промежуточного состояния.</summary>
public sealed class ReplayTimeline
{
    private readonly RunRecord verified;
    private readonly long[] times;
    private readonly Dictionary<string, int[]> events;
    private readonly Lock gate = new();
    private Battle? cursor;

    public IReadOnlyList<long> Times { get; }
    public IEnumerable<string> EventTypes => events.Keys;
    public int Last => times.Length - 1;

    public ReplayTimeline(RunRecord source, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        // Сверяем отчёт один раз, включая прежнюю версию правил и остановку ГМа.
        verified = Files.Replay(source, token);
        var report = verified.Report;
        times = report.Journal.Select(e => e.TimeMs).Append(0).Append(report.TimeMs)
            .Distinct().Order().ToArray();
        Times = Array.AsReadOnly(times);
        var index = times.Select((ms, i) => (ms, i)).ToDictionary(x => x.ms, x => x.i);
        events = report.Journal.GroupBy(e => e.Event).ToDictionary(g => g.Key,
            g => g.Select(e => index[e.TimeMs]).Distinct().Order().ToArray());
    }

    /// <summary>Последняя известная отметка не позднее указанного времени.</summary>
    public int IndexAt(long timeMs)
    {
        int position = Array.BinarySearch(times, timeMs);
        return position >= 0 ? position : Math.Max(0, ~position - 1);
    }

    public int? Adjacent(int index, bool forward, string? eventType = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, Last);
        if (eventType == null)
        {
            int target = index + (forward ? 1 : -1);
            return target >= 0 && target <= Last ? target : null;
        }
        if (!events.TryGetValue(eventType, out var marks)) return null;
        int position = Array.BinarySearch(marks, index);
        int next = position >= 0 ? position + (forward ? 1 : -1) : ~position - (forward ? 0 : 1);
        return next >= 0 && next < marks.Length ? marks[next] : null;
    }

    // Не копируем весь бой на каждой отметке. Вперёд идём от курсора, назад
    // пересчитываем до нужного момента. UI может отменить незавершённый запрос.
    public BattleReport Frame(int index, CancellationToken token = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, Last);
        token.ThrowIfCancellationRequested();
        if (index == Last) return verified.Report;
        long time = times[index];
        lock (gate)
        {
            token.ThrowIfCancellationRequested();
            if (cursor == null || cursor.TimeMs > time)
            {
                // Решения об итоговой оценке относятся только к концу боя.
                cursor = new Battle(verified.Scenario with { Decisions = null }, verified.EngineVersion);
                cursor.Step();
            }
            while (cursor.TimeMs < time && !cursor.Finished)
            {
                token.ThrowIfCancellationRequested();
                cursor.Step();
            }
            if (cursor.TimeMs != time || cursor.Finished)
                throw new InvalidDataException("Не удалось восстановить отметку архивного боя.");
            token.ThrowIfCancellationRequested();
            return cursor.Inspect();
        }
    }
}
