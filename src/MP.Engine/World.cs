using MP.Domain;

namespace MP.Engine;

internal sealed record Edge(Access Access, long Exit, long Entrance);

internal sealed partial class World
{
    internal Scenario Input { get; }
    internal string EngineVersion { get; }
    internal bool Legacy => EngineVersion == Battle.LegacyVersion;
    internal RuleSet Rules => Input.Rules;
    internal readonly Dictionary<string, Point> Points;
    internal readonly Dictionary<(string, string), Edge> Edges = [];
    internal readonly Dictionary<string, Formation> Groups;
    internal readonly Dictionary<string, Unit> Units = new(StringComparer.Ordinal);
    internal readonly Unit[] Actors;
    internal readonly string[] Sides;
    internal readonly List<Entry> Log = [];
    internal readonly HashSet<(string Side, string Unit)> Discovered = [];
    internal readonly HashSet<string> Completed = [];
    internal readonly HashSet<string> FailedGroups = [];
    internal readonly Dictionary<(string, string), string> Locked = [];
    internal bool Open(string a, string b) => !Locked.TryGetValue((a, b), out var work) || Completed.Contains(work);
    internal long Now;
    internal long Limit => Input.LimitSeconds * 1000L;
    internal static void Require(bool ok, string error)
    {
        if (!ok) throw new ArgumentException(error);
    }

    private static Dictionary<string, T> Index<T>(T[] values, Func<T, string> key, string kind)
    {
        var map = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (var item in values.OrderBy(key, StringComparer.Ordinal))
            Require(!string.IsNullOrWhiteSpace(key(item)) && map.TryAdd(key(item), item),
                $"Пустой или повторный идентификатор ({kind}) «{key(item)}».");
        return map;
    }

    internal World(Scenario input, string engineVersion)
    {
        EngineVersion = engineVersion;
        Input = input;
        Require(!string.IsNullOrWhiteSpace(input.Id) && input.Format == 1 && input.LimitSeconds > 0,
            "Проверьте название боя, версию формата и время.");
        Require(Rules.IntervalSeconds > 0 && Rules.ActionSeconds > 0 && Rules.LargeGroup > 0 &&
            Rules.Dice is 4 or 6 or 8 or 10 or 12 or 20 &&
            Rules.Influence is >= 0 and <= 100 && Rules.Influence % 5 == 0 &&
            Rules.Observation is >= 0 and <= 100 && Rules.Conditions is >= -100 and <= 100 &&
            Rules.MovingBonus is >= -100 and <= 100,
            "Недопустимый интервал, кубик или параметры наблюдения.");
        Points = Index(input.Points, p => p.Id, "точка");
        foreach (var p in Points.Values)
            Require(p.Length > 0 && p.SpeedLimit > 0 && p.Visibility is >= -100 and <= 100,
                $"Проверьте длину, видимость и скорость точки {p.Id}.");
        foreach (var link in input.Links)
        {
            Require(link.From != link.To && Points.ContainsKey(link.From) && Points.ContainsKey(link.To),
                $"Неизвестная точка или петля {link.From} → {link.To}.");
            long end = Points[link.From].Length * 1000L;
            Require(Edges.TryAdd((link.From, link.To), new(link.Access, end, 0)),
                "Дублирующаяся связь между точками.");
            if (!link.OneWay)
                Require(Edges.TryAdd((link.To, link.From), new(link.Reverse ?? link.Access, 0, end)),
                    "Дублирующаяся обратная связь.");
            if (link.Requires != null)
            {
                Locked[(link.From, link.To)] = link.Requires;
                if (!link.OneWay) Locked[(link.To, link.From)] = link.Requires;
            }
        }

        var models = Index(Rules.Models, m => m.Id, "образец");
        foreach (var m in models.Values)
        {
            Require(m.Speed > 0 && m.Protection >= 0 && m.Ammo >= 0 &&
                m.Chance is >= 0 and <= 100 && m.Power is >= 0 and <= 10000 &&
                m.Spread is >= 0 and <= 10000, $"Проверьте параметры {m.Id}.");
            Require(m.Kind == Kind.Person
                ? m.CrewCount == 0 && m.CrewModel == null && m.MinimumCrew == 0
                : m.CrewModel != null && models.TryGetValue(m.CrewModel, out var crew) &&
                  crew.Kind == Kind.Person && m.CrewCount >= m.MinimumCrew && m.MinimumCrew > 0,
                $"Неверный состав экипажа {m.Id}.");
        }
        Groups = Index(input.Groups, g => g.Id, "группа");
        Sides = Groups.Values.Select(g => g.Side).Distinct().Order(StringComparer.Ordinal).ToArray();
        Require(Sides.Length == 2 && Sides.All(s => !string.IsNullOrWhiteSpace(s) && !Groups.ContainsKey(s)),
            "Укажите две стороны с отдельными идентификаторами.");
        Require(Points.Values.All(p => p.RearOf == null || Sides.Contains(p.RearOf)),
            "Для тыловой точки указана неизвестная сторона.");
        foreach (var g in Groups.Values)
        {
            Require(Points.TryGetValue(g.Point, out var p) && g.Meter >= 0 && g.Meter <= p.Length &&
                g.ArrivalSeconds >= 0, $"Недопустимая позиция или время прибытия группы {g.Id}.");
            foreach (var b in g.Units)
            {
                Require(!string.IsNullOrWhiteSpace(b.Prefix) && models.ContainsKey(b.Model) && b.Count > 0,
                    $"Проверьте шаблон {b.Prefix} группы {g.Id}.");
                var m = models[b.Model];
                Require(Units.Count + b.Count * (1L + m.CrewCount) <= 10_000,
                    "Превышено 10 000 участников с учётом машин и экипажей.");
                for (int i = 1; i <= b.Count; i++)
                {
                    var unit = Add(new Unit($"{b.Prefix}-{i:D4}", m, g));
                    for (int j = 1; j <= m.CrewCount; j++)
                        unit.Crew.Add(Add(new Unit($"{unit.Id}/c{j}", models[m.CrewModel!], g, unit)));
                }
            }
        }
        Actors = Units.Values.Where(u => u.Vehicle == null).OrderBy(u => u.Id, StringComparer.Ordinal).ToArray();
        Require(Sides.All(s => Actors.Any(u => u.Side == s && u.Initial.ArrivalSeconds == 0)),
            "В начале боя каждая сторона должна иметь участников.");
        foreach (var change in Index(input.Overrides ?? [], x => x.Unit, "индивидуальная настройка").Values)
        {
            Require(Units.ContainsKey(change.Unit) && change.Ammo is not < 0 && change.Training is >= -100 and <= 100,
                $"Неверная настройка участника {change.Unit}.");
            var u = Units[change.Unit];
            u.Custom = change;
            u.Ammo = change.Ammo ?? u.Ammo;
        }
        ValidateSchedule();
        ValidateRules();
    }

    private Unit Add(Unit unit)
    {
        Require(!Groups.ContainsKey(unit.Id) && !Sides.Contains(unit.Id) && Units.TryAdd(unit.Id, unit),
            $"Номер {unit.Id} уже занят.");
        return unit;
    }

    private void ValidateSchedule()
    {
        HashSet<(int, string)> seen = [];
        foreach (var o in Input.Orders)
        {
            Require(seen.Add((o.AtSeconds, o.Target)) && o.AtSeconds >= 0 &&
                (Sides.Contains(o.Target) || Groups.ContainsKey(o.Target) ||
                    Units.TryGetValue(o.Target, out var u) && u.Vehicle == null),
                $"Неизвестный адресат или конфликт приказов для {o.Target}.");
            Require((o.Route ?? []).All(Points.ContainsKey) && o.Meter is not < 0 &&
                (o.Mission is Mission.Move or Mission.Occupy or Mission.Withdraw || (o.Route ?? []).Length == 0 && o.Meter == null),
                $"Некорректный маршрут приказа {o.Target}.");
        }
        seen.Clear();
        foreach (var t in Input.Transfers ?? [])
        {
            Require(t.AtSeconds >= 0 && Groups.ContainsKey(t.ToGroup) && t.Units.Length > 0,
                $"Проверьте перевод в {t.ToGroup}.");
            foreach (var id in t.Units)
                Require(seen.Add((t.AtSeconds, id)) && Units.TryGetValue(id, out var u) &&
                    u.Vehicle == null && u.Side == Groups[t.ToGroup].Side &&
                    u.Initial.ArrivalSeconds <= t.AtSeconds, $"Перевод {id} невозможен.");
        }
        foreach (var goal in Index(Input.Objectives, g => g.Id, "задача").Values)
        {
            var points = goal.Points ?? [];
            Require(Sides.Contains(goal.Side) && points.All(Points.ContainsKey) &&
                points.Distinct().Count() == points.Length && goal.Required is not <= 0 &&
                goal.UntilSeconds is not <= 0 && (goal.Group is null ||
                    Groups.TryGetValue(goal.Group, out var group) && group.Side == goal.Side) &&
                (goal.Goal switch {
                    Goal.Control => points.Length > 0,
                    Goal.Hold => points.Length == 1,
                    Goal.Arrive => points.Length == 1 && goal.Group != null,
                    _ => true
                }), $"Неверные условия задачи {goal.Id}.");
        }
    }

    internal Access AccessBetween(string a, string b) => a == b ? Access.Direct :
        Edges.TryGetValue((a, b), out var link) ? link.Access : Access.Passage;
}
