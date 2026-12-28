using MP.Application;
using MP.Domain;
using MP.Engine;

namespace MP.Infrastructure;

public sealed record CardVisit(RunInfo Run, UnitResult Participant, bool Applied, bool Latest, int Events);
public sealed record CardOverlay(Scenario Updated, int Matched, int Changed, int Missing);

public sealed partial class Workspace
{
    // Показываем каждый архивный вариант, в том числе пробный. Для каждой
    // карточки источник и текущая запись определяются реальным журналом
    // переносов, а не датой создания варианта или выбором для статистики.
    public CardVisit[] History(string number, CancellationToken token = default)
    {
        using var db = OpenArchive();
        var choices = Choices(db).Where(c => c.Unit == number).ToDictionary(c => c.Run);
        var sources = Ledger(db).Select(id => choices.TryGetValue(id, out var c) ? c.Source : id)
            .OfType<long>().ToArray();
        var applied = sources.Select((id,i)=>(id,i)).ToDictionary(pair=>pair.id,pair=>pair.i);
        int latest = -1;
        var visits = new List<CardVisit>();
        foreach (var run in db.List().Reverse())
        {
            token.ThrowIfCancellationRequested();
            var report = db.Get(run.Id).Report;
            var unit = report.Units.FirstOrDefault(u => u.Id == number && u.Status != Status.Pending);
            if (unit == null) continue;
            bool posted = applied.TryGetValue(run.Id,out var sequence);
            if (posted) latest = Math.Max(latest,sequence);
            int events = report.Journal.Count(e => e.Subject == number || e.Target == number);
            visits.Add(new(run,unit,posted,false,events));
        }
        return visits.Select(v => v with { Latest = latest >= 0 && v.Run.Id == sources[latest] }).ToArray();
    }

    public CardOverlay PreviewCards(Scenario scenario, IEnumerable<string>? selected = null)
    {
        var ids = selected?.ToHashSet(StringComparer.Ordinal);
        var battle = new Battle(scenario);
        var overrides = (scenario.Overrides ?? []).ToDictionary(x => x.Unit, StringComparer.Ordinal);
        var draft = battle.Inspect().Units.ToDictionary(u=>u.Id,StringComparer.Ordinal);
        int matched = 0, changed = 0, missing = 0;
        foreach (var u in Cards())
        {
            if (ids != null && !ids.Remove(u.Id)) continue;
            if (!draft.TryGetValue(u.Id, out var initial)) { missing++; continue; }
            if (initial.Side != u.Side || initial.Model != u.Model || initial.Kind != u.Kind)
                throw new InvalidOperationException($"Номер {u.Id} теперь относится к другой карточке. Измените префикс.");
            var prior = overrides.GetValueOrDefault(u.Id);
            var card = Settings(u, prior?.Offline ?? false);
            if (u.Equipment == null && (initial.Equipment != null || prior?.Equipment == ""))
                card = card with { Equipment = "" };
            matched++;
            if (card != prior) changed++;
            overrides[u.Id] = card;
        }
        if (ids?.Count > 0) throw new InvalidOperationException($"В проекте отсутствует карточка {ids.First()}.");
        var updated = changed == 0 ? scenario :
            scenario with { Overrides = overrides.Values.OrderBy(x => x.Unit, StringComparer.Ordinal).ToArray() };
        return new(updated, matched, changed, missing);
    }
}
