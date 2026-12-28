using MP.Domain;
using MP.Engine;

namespace MP.Application;

// null оставляет прежнее значение. Для игрока и отряда пустая строка снимает назначение.
public sealed record GroupEdit(string? Point = null, int? Meter = null, int? ArrivalSeconds = null,
    string? Player = null, string? Detachment = null)
{
    public Scenario Preview(Scenario source, IEnumerable<string> selected)
    {
        var ids = selected.ToHashSet(StringComparer.Ordinal);
        if (ids.Count == 0) throw new ArgumentException("Выберите хотя бы одну группу.");
        static string? Assign(string? input, string? old) =>
            input == null ? old : string.IsNullOrWhiteSpace(input) ? null : input.Trim();

        var groups = source.Groups.Select(g => !ids.Remove(g.Id) ? g : g with
        {
            Point = Point ?? g.Point, Meter = Meter ?? g.Meter,
            ArrivalSeconds = ArrivalSeconds ?? g.ArrivalSeconds,
            Player = Assign(Player, g.Player), Detachment = Assign(Detachment, g.Detachment)
        }).ToArray();
        if (ids.Count != 0) throw new ArgumentException($"В сценарии нет группы «{ids.First()}».");
        if (source.Groups.SequenceEqual(groups))
            throw new ArgumentException("Выбранные группы уже имеют эти значения. Измените хотя бы одно поле.");
        var preview = source with { Groups = groups };
        new Battle(preview).Step();
        return preview;
    }
}
