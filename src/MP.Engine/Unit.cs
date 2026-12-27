using MP.Domain;

namespace MP.Engine;

internal sealed class Unit(string id, Model model, Formation formation, Unit? vehicle = null)
{
    internal string Id => id;
    internal Model Model => model;
    internal Formation Initial => formation;
    internal string Side => Initial.Side;
    internal string Group = formation.Id;
    internal Unit? Vehicle => vehicle;
    internal readonly List<Unit> Crew = [];
    internal PersonalSettings? Custom;
    internal int Ammo = model.Ammo;
    internal int Spent;
    internal Gear? Gear;
    internal string? Equipment => Custom?.Equipment == "" ? null : Custom?.Equipment ?? Model.Equipment;
    internal int Chance => Gear?.Chance ?? Model.Chance;
    internal int Power => Gear?.Power ?? Model.Power;
    internal int Spread => Gear?.Spread ?? Model.Spread;
    internal int Protection => Model.Protection + (Gear?.Protection ?? 0);
    internal string AmmoType => Gear?.AmmoType ?? "standard";
    internal int Capacity;
    internal int Received;
    internal bool Dropped, Receiving, HelpAssigned;
    internal Order? RetreatRequested;
    internal long BlockedUntil;
    internal bool Treated, Waiting, Withdrawn, Surrendered, Evacuated;
    internal string? Captor, House, OnBoard, Work, WaitReason, LastSeen, ReportPoint;
    internal long? SeenMs, ReportMs;
    internal bool Busy => Work != null;
    internal bool Fit => Wound == Condition.Fit || Wound == Condition.Light && Treated;
    internal bool InField => Present && OnBoard == null && !Evacuated && !Withdrawn && Captor == null && !Surrendered;
    internal bool Terminal => Wound >= Condition.Medium || Lost || Evacuated || Withdrawn || Captor != null || Surrendered;
    internal Position Location => new(Point, Offset / 1000m, House);
    internal bool Accessible(Unit other) => Point == other.Point && Offset == other.Offset && House == other.House;
    internal Condition Wound;
    internal bool Immobilized, EquipmentBroken, Lost;
    internal bool Present;
    internal string Point = formation.Point;
    internal long Offset = formation.Meter * 1000L;
    internal long Distance;
    internal Order? Order;
    internal Order? ReplacedOrder;
    internal long? Approach;
    internal int Leg;
    internal bool Stopped;
    internal int Speed;
    internal long Destination;
    internal bool Officer => Custom?.Officer ?? Model.Officer;
    internal int Training => Custom?.Training ?? 0;
    internal bool Manned => Crew.Count == 0 || Crew.Count(c => c.Fit && c.InField) >= Model.MinimumCrew;
    internal bool Disabled => Model.Kind == Kind.Vehicle && (!Manned || Immobilized && EquipmentBroken);
    internal bool Active => InField && Vehicle is null && Fit && !Lost && !Disabled;
    internal bool Mobile => Active && !Immobilized;
    internal bool Equipped => !EquipmentBroken && !Dropped && Ammo > 0 && Power > 0;
    internal bool Ready => Active && !Busy && !Waiting && !Receiving && Equipped;
    internal bool Available => Mobile || Ready;
    internal string[] Route => Order?.Route ?? [];
    internal bool AtGoal => Order is not null && Leg == Route.Length &&
        (Approach is long destination ? Offset == destination : Order.Meter is null || Offset == Order.Meter * 1000L);
    internal bool Holding => Active && !Waiting && (AtGoal || Approach != null) &&
        Order!.Mission is Mission.Hold or Mission.Occupy;

    internal void FollowVehicle()
    {
        if (Vehicle is not { } v || Evacuated) return;
        Present = v.Present;
        Group = v.Group;
        Withdrawn = v.Withdrawn;
        Surrendered |= v.Surrendered;
        Point = v.Point;
        Distance = v.Distance;
        Offset = v.Offset;
        Order = v.Order;
        Leg = v.Leg;
    }

    private Machine? MachineState => Model.Kind == Kind.Person ? null :
        Lost ? Machine.Lost :
        Disabled ? Machine.Disabled :
        Immobilized || EquipmentBroken || Crew.Any(c => c.Wound != Condition.Fit)
            ? Machine.Damaged : Machine.Intact;

    private (Status, string) Describe()
    {
        if (!Present) return (Status.Pending, "Подкрепление не прибыло");
        if (OnBoard != null) return (Status.OnBoard, "На борту " + OnBoard);
        if (Captor != null) return (Status.Captured, "В плену у стороны " + Captor);
        if (Evacuated) return (Status.Evacuated, "Эвакуация завершена");
        if (Surrendered) return (Status.Surrendered, "Сдача при утрате возможности сопротивляться");
        if (Withdrawn) return (Status.Withdrawn, "Отход завершён");
        if (!Fit) return (Status.Incapacitated, "Ранение");
        if (Busy) return (Status.Working, Work!);
        if (Receiving) return (Status.Working, "Получение боеприпасов");
        if (Waiting) return (Status.Waiting, WaitReason ?? "Ожидание");
        if (House != null) return (Status.Sheltered, "В здании " + House);
        if (Vehicle != null) return (Status.OnBoard, "В экипаже");
        if (Lost) return (Status.Incapacitated, "Машина потеряна");
        if (!Manned) return (Status.Incapacitated, "Недостаточно экипажа");
        if (Disabled) return (Status.Incapacitated, "Машина временно недоступна");
        if (Holding) return (Status.Holding, "Удерживает позицию");
        if (AtGoal && Order!.Mission == Mission.Move) return (Status.Arrived, "Маршрут пройден");
        if (Stopped) return (Status.Stopped, "Остановка по приказу при обнаружении");
        if (Immobilized) return (Status.Stopped, "Повреждена ходовая часть");
        if (Speed > 0) return (Status.Moving, "В пути на момент окончания");
        return (Status.Waiting, Order is null ? "Нет полученного приказа" : "Резерв");
    }

    internal UnitResult Result()
    {
        var (status, reason) = Describe();
        return new(Id, Model.Id, Model.Kind, Side, Initial.Id, Group, Custom?.Name, Vehicle?.Id,
            Dropped ? null : Equipment, Ammo, Spent, Wound, MachineState, Mobile, Ready,
            Present && OnBoard == null ? Location : null, Distance / 1000m, status, reason,
            Order?.Target, Officer, Training, Treated, Received, Immobilized, EquipmentBroken,
            Captor, LastSeen, SeenMs, ReportMs, ReportPoint);
    }
}
