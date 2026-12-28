using MP.Domain;

namespace MP.Application;

// На одного участника приходится одна запись за бой. Принадлежность определяется
// исходным составом, поэтому временный перевод не переносит потери между игроками.
public sealed record Team(string Side, string Player, string Detachment);
public sealed record Participation(string Battle, Team Team, UnitResult Unit);
public sealed record PlayedGoal(string Battle, GoalResult Result, string? Group, string[] KeyPoints);
public sealed record ControlChange(string Battle, long TimeMs, PointResult Before, PointResult After);
public sealed record Occurrences(int Unique, int Cases);

public sealed class ParticipationTotals
{
    public int Battles { get; }
    public long Spent { get; }
    public Occurrences Participants { get; }
    public Occurrences Unavailable { get; }
    public Occurrences Wounded { get; }
    public Occurrences Dead { get; }
    public Occurrences LostVehicles { get; }
    public Occurrences Captured { get; }
    public Occurrences Surrendered { get; }
    public Occurrences Evacuated { get; }
    public Occurrences Withdrawn { get; }

    public ParticipationTotals(IEnumerable<Participation> rows)
    {
        var entries = rows.ToArray();
        Battles = entries.Select(x => x.Battle).Distinct().Count();
        Spent = entries.Sum(x => (long)x.Unit.Spent);
        Occurrences Count(Func<UnitResult, bool> matches)
        {
            HashSet<string> ids = [];
            int cases = 0;
            foreach (var row in entries)
            {
                if (!matches(row.Unit)) continue;
                ids.Add(row.Unit.Id);
                cases++;
            }
            return new(ids.Count, cases);
        }

        Participants = Count(_ => true);
        // Совпадает с Summary.Unavailable. В частности, раненый пленный выбыл один раз.
        Unavailable = Count(u => u.Status is Status.Incapacitated or Status.Captured or Status.Surrendered or Status.Evacuated);
        Wounded = Count(u => u.Wound is Condition.Light or Condition.Medium);
        Dead = Count(u => u.Wound == Condition.Heavy);
        LostVehicles = Count(u => u.Machine == Machine.Lost);
        Captured = Count(u => u.Status == Status.Captured);
        Surrendered = Count(u => u.Status == Status.Surrendered);
        Evacuated = Count(u => u.Status == Status.Evacuated);
        Withdrawn = Count(u => u.Status == Status.Withdrawn);
    }
}

public sealed record BattleStatistics(Participation[] Entries, PlayedGoal[] Goals, ControlChange[] Changes)
{
    public static BattleStatistics FromSelected(IEnumerable<RunRecord> selected)
    {
        List<Participation> entries = [];
        List<PlayedGoal> goals = [];
        List<ControlChange> changes = [];
        foreach (var run in selected)
        {
            var name = run.Report.Battle;
            var teams = run.Scenario.Groups.ToDictionary(g => g.Id,
                g => new Team(g.Side, string.IsNullOrWhiteSpace(g.Player) ? "Без игрока" : g.Player,
                    string.IsNullOrWhiteSpace(g.Detachment) ? g.Id : g.Detachment));
            foreach (var unit in run.Report.Units)
                if (unit.Status != Status.Pending)
                    entries.Add(new(name, teams[unit.InitialGroup], unit));

            var tasks = run.Scenario.Objectives.ToDictionary(t => t.Id);
            HashSet<string> points = [];
            foreach (var result in run.Report.Objectives)
            {
                var task = tasks[result.Id];
                string[] keys = task.Goal is Goal.Hold or Goal.Control ? task.Points ?? [] : [];
                points.UnionWith(keys);
                goals.Add(new(name, result, task.Group, keys));
            }

            // Базовая запись по точке не является сменой контроля. Храним переходы
            // через спорное и нейтральное состояния, в том числе без нового владельца.
            Dictionary<string, PointResult> previous = [];
            foreach (var e in run.Report.Journal)
            {
                if (e.Event != "control" || !points.Contains(e.Subject) ||
                    !Enum.TryParse<Control>(e.Detail, out var state)) continue;
                var after = new PointResult(e.Subject, state, e.Target);
                if (previous.TryGetValue(e.Subject, out var before) && before != after)
                    changes.Add(new(name, e.TimeMs, before, after));
                previous[e.Subject] = after;
            }
        }
        return new([.. entries], [.. goals], [.. changes]);
    }

    public BattleStatistics Filter(string? side = null, string? player = null, string? detachment = null, string? battle = null)
    {
        var entries = Entries.Where(x => (side == null || x.Team.Side == side) &&
            (player == null || x.Team.Player == player) && (detachment == null || x.Team.Detachment == detachment) &&
            (battle == null || x.Battle == battle)).ToArray();
        if (side == null && player == null && detachment == null)
            return new(entries, Goals.Where(g => battle == null || g.Battle == battle).ToArray(),
                Changes.Where(c => battle == null || c.Battle == battle).ToArray());

        // Общую задачу показываем один раз в контексте её стороны. Фильтры игрока
        // и отряда исключают задачи, прямо назначенные другим группам.
        var sides = entries.Select(x => (x.Battle, x.Team.Side)).ToHashSet();
        var groups = entries.Select(x => (x.Battle, x.Unit.InitialGroup)).ToHashSet();
        var goals = Goals.Where(g => sides.Contains((g.Battle, g.Result.Side)) &&
            (g.Group == null || player == null && detachment == null || groups.Contains((g.Battle, g.Group)))).ToArray();
        var points = goals.SelectMany(g => g.KeyPoints.Select(p => (g.Battle, p))).ToHashSet();
        return new(entries, goals, Changes.Where(c => points.Contains((c.Battle, c.After.Point))).ToArray());
    }
}
