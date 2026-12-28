using MP.Domain;

namespace MP.Engine;

internal sealed partial class World
{
    private readonly HashSet<string> AirGroups = [];

    private void ValidateRules()
    {
        Require(Rules.ServiceSeconds > 0 && Rules.ReportSeconds >= 0 &&
            Rules.WoundPenalty is >= 0 and <= 100 && Rules.Light is >= -100 and <= 100 &&
            Rules.Weather is >= -100 and <= 100, "Неверные условия боя или длительность помощи.");
        Require(Rules.VisibleBonus is >= 0 and <= 100 && Rules.WatchBonus is >= 0 and <= 100 &&
            Rules.WatchSeconds > 0, "Проверьте поправки за число видимых участников и время наблюдения.");
        Require(Rules.OnBoardInjuryChance is >= 0 and <= 100,
            "Вероятность ранения на борту должна быть от 0 до 100%.");
        var gear = Index(Rules.Catalogue ?? [], g => g.Id, "комплект");
        foreach (var g in gear.Values)
            Require(g.Chance is >= 0 and <= 100 && g.Power is >= 0 and <= 10000 &&
                g.Protection is >= 0 and <= 10000 && g.Spread is >= 0 and <= 10000 &&
                !string.IsNullOrWhiteSpace(g.AmmoType) && g.AirDefense is >= 0 and <= 100 &&
                g.ObservationBonus is >= -100 and <= 100, $"Параметры {g.Id}.");
        foreach (var u in Units.Values)
        {
            if (u.Equipment is { } id) u.Gear = gear.GetValueOrDefault(id);
            u.Capacity = Math.Max(u.Ammo, u.Model.Ammo);
            Require(u.Model.AirDefense is >= 0 and <= 100, $"ПВО {u.Model.Id}.");
            if (u.Custom is not { } x) continue;
            Require(x.Captor == null || !string.IsNullOrWhiteSpace(x.Captor) && x.Captor != u.Side,
                $"Неверная сторона плена для {u.Id}.");
            u.Captor = x.Captor;
            u.Surrendered = x.Surrendered;
            u.Dropped = x.Equipment == "";
            Require(u.Model.Kind == Kind.Person ? x.Machine == null && !x.Immobilized :
                x.Wound == Condition.Fit, $"Состояние не соответствует виду {u.Id}.");
            u.Wound = x.Wound;
            u.Treated = x.Treated;
            u.Lost = x.Machine == Machine.Lost;
            u.Immobilized = x.Immobilized || x.Machine is Machine.Disabled or Machine.Lost;
            u.EquipmentBroken = x.Broken || x.Machine is Machine.Disabled or Machine.Lost ||
                x.Machine == Machine.Damaged && !x.Immobilized;
        }
        var districts = Index(Rules.Districts ?? [], x => x.Id, "застройка");
        foreach (var d in districts.Values)
            Require(d.Houses is > 0 and <= 10000 && d.EntrySeconds > 0 && d.Durability > 0, $"Параметры {d.Id}.");
        foreach (var p in Points.Values)
            Require((p.District == null || districts.ContainsKey(p.District)) && p.VisibleLimit is not <= 0,
                $"Застройка или видимость точки {p.Id}.");
        var profiles = Index(Rules.Support ?? [], x => x.Id, "поддержка");
        foreach (var p in profiles.Values)
            Require(p.IntervalSeconds > 0 && p.Power is >= 0 and <= 10000 && p.Spread is >= 0 and <= 10000 &&
                p.Accuracy is >= 0 and <= 100 && p.BuildingDamage >= 0, $"Шаблон {p.Id}.");
        var eventIds = new HashSet<string>();
        foreach (var b in Input.Barrages ?? [])
            Require(!string.IsNullOrWhiteSpace(b.Id) && eventIds.Add(b.Id) && Sides.Contains(b.Side) &&
                Points.ContainsKey(b.Point) && profiles.ContainsKey(b.Profile) && b.Count > 0 && b.AtSeconds >= 0,
                $"Серия {b.Id}.");
        foreach (var f in Input.Flights ?? [])
        {
            Require(!string.IsNullOrWhiteSpace(f.Id) && eventIds.Add(f.Id) && Sides.Contains(f.Side) &&
                Points.ContainsKey(f.Point) && f.AtSeconds >= 0 && f.DelaySeconds > 0 &&
                (f.Profile == null || profiles.ContainsKey(f.Profile)) && !string.IsNullOrWhiteSpace(f.Aircraft),
                $"Рейс {f.Id}.");
            foreach (var id in new[] { f.Crew, f.Passengers }.OfType<string>())
            {
                Require(Groups.TryGetValue(id, out var group) && group.Side == f.Side && AirGroups.Add(id) &&
                    group.ArrivalSeconds == 0 && group.Units.Length > 0, $"Группа рейса {id}.");
                foreach (var u in Actors.Where(u => u.Group == id))
                {
                    Require(u.Model.Kind == Kind.Person, $"В рейсе {f.Id} допускаются только люди.");
                    u.OnBoard = f.Id;
                }
            }
        }
        Require(Sides.All(s => Actors.Any(u => u.Side == s && u.OnBoard == null && u.Initial.ArrivalSeconds == 0)),
            "В начале нужны наземные участники обеих сторон.");
        var works = Index(Input.Works ?? [], w => w.Id, "работа");
        foreach (var w in works.Values)
            Require(eventIds.Add(w.Id) && Units.TryGetValue(w.Engineer, out var engineer) &&
                engineer.Model.Service == Service.Engineer && w.DurationSeconds > 0 &&
                w.AtSeconds >= engineer.Initial.ArrivalSeconds, $"Инженерная работа {w.Id}.");
        Require(Locked.Values.All(works.ContainsKey), "Не указана работа для открытия перехода.");
        foreach (var o in Input.Orders)
            Require((o.After == null || eventIds.Contains(o.After)) &&
                (o.Fallback ?? []).All(Points.ContainsKey) && o.WaitSeconds is not <= 0 &&
                o.BreakBelow is not (< 1 or > 100), $"Условия приказа {o.Target}.");
        foreach (var d in Index(Input.Depots ?? [], d => d.Id, "запас").Values)
            Require(Sides.Contains(d.Side) && Points.TryGetValue(d.Point, out var p) &&
                d.Meter >= 0 && d.Meter <= p.Length && d.Amount >= 0 && d.AtSeconds >= 0 &&
                !string.IsNullOrWhiteSpace(d.AmmoType), $"Запасы {d.Id}.");
        foreach (var d in Index(Input.Decisions ?? [], d => d.Objective, "решение ГМа").Values)
            Require(Input.Objectives.Any(o => o.Id == d.Objective) && !string.IsNullOrWhiteSpace(d.Reason),
                $"Укажите задачу и причину корректировки {d.Objective}.");
    }
}
