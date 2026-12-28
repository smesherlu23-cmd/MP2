namespace MP.Domain;

// Сценарий и правила — входные данные. Экземпляры с меняющимся состоянием создаёт Engine.
public sealed record Scenario(
    string Id, int LimitSeconds, int Seed, RuleSet Rules, Point[] Points, Link[] Links,
    Formation[] Groups, Order[] Orders, Objective[] Objectives,
    Transfer[]? Transfers = null, PersonalSettings[]? Overrides = null, int Format = 1,
    Barrage[]? Barrages = null, Flight[]? Flights = null, Depot[]? Depots = null,
    Work[]? Works = null, Decision[]? Decisions = null);

public sealed record RuleSet(
    Model[] Models, int IntervalSeconds = 10, int ActionSeconds = 5,
    int Dice = 6, int Influence = 10, int Observation = 60,
    int MovingBonus = 10, int LargeGroup = 37, int Conditions = 0,
    Radio Radio = Radio.Everyone, Gear[]? Catalogue = null, SupportProfile[]? Support = null,
    District[]? Districts = null, int ServiceSeconds = 15, int ReportSeconds = 0,
    int Weather = 0, int Light = 0, int WoundPenalty = 15, bool Collect = false,
    // Условные тестовые настройки игры. Числа задаёт ведущий в редакторе правил.
    int VisibleBonus = 12, int WatchBonus = 6, int WatchSeconds = 60,
    int OnBoardInjuryChance = 20);

public enum Radio { Everyone, Officers }
public enum Kind { Person, Vehicle }
public enum Access { Passage, Observe, Direct }
public enum Mission { Hold, Move, Occupy, Reserve, Withdraw }
public enum Contact { Continue, Stop, Withdraw }
public enum Goal { Control, Hold, Arrive, Preserve, Narrative }

// Целочисленная скорость в м/с. Все коэффициенты — условные игровые единицы.
public sealed record Model(
    string Id, Kind Kind, int Speed, int Protection = 0, int Ammo = 0,
    int Chance = 0, int Power = 0, int Spread = 0, string? Equipment = null,
    string? CrewModel = null, int CrewCount = 0, int MinimumCrew = 0, bool Officer = false,
    Service Service = Service.None, string? Picture = null, int AirDefense = 0);

public sealed record Point(string Id, int Length, string Terrain, int SpeedLimit,
    bool Open = false, int Visibility = 0, string? RearOf = null,
    string? District = null, int? VisibleLimit = null);

// Конец From соприкасается с началом To. Обратная связь использует ту же границу.
public sealed record Link(string From, string To, Access Access = Access.Passage,
    Access? Reverse = null, bool OneWay = false, string? Requires = null);

public sealed record Formation(
    string Id, string Side, string Point, int Meter, Batch[] Units, int ArrivalSeconds = 0,
    string? Player = null, string? Detachment = null);
public sealed record Batch(string Prefix, string Model, int Count);
public sealed record PersonalSettings(string Unit, string? Name = null, int? Ammo = null,
    int Training = 0, bool? Officer = null, string? Equipment = null,
    Condition Wound = Condition.Fit, bool Treated = false, Machine? Machine = null, bool Offline = false,
    bool Immobilized = false, bool Broken = false, string? Captor = null, bool Surrendered = false);

// Target — сторона, группа или личный номер. Маршрут не включает исходную точку.
public sealed record Order(
    string Target, Mission Mission, string[]? Route = null, int? Meter = null,
    Contact OnContact = Contact.Continue, int AtSeconds = 0, bool Delivered = true,
    string? Text = null, string? After = null, bool Together = false, int? WaitSeconds = null,
    string[]? Fallback = null, int? BreakBelow = null);

public sealed record Transfer(int AtSeconds, string[] Units, string ToGroup);
public sealed record Objective(
    string Id, string Side, Goal Goal, string[]? Points = null, string? Group = null,
    int? Required = null, int? UntilSeconds = null, bool Strict = false);

public enum Service { None, Medic, Evacuation, Repair, Recovery, Engineer, Supply }
public sealed record Gear(string Id, string AmmoType, int Chance, int Power, int Spread = 0,
    int Protection = 0, int AirDefense = 0, string? Picture = null, int ObservationBonus = 0);
public sealed record SupportProfile(string Id, int IntervalSeconds, int Accuracy, int Power,
    int Spread = 0, int BuildingDamage = 0);
public sealed record Barrage(string Id, string Side, string Point, string Profile, int Count,
    int AtSeconds = 0, bool Cancelled = false);
public sealed record Flight(string Id, string Side, string Point, int AtSeconds, string Aircraft,
    string Crew, string? Passengers = null, string? Profile = null, int DelaySeconds = 10);
public sealed record District(string Id, int Houses, int EntrySeconds, int Durability);
public sealed record Depot(string Id, string Side, string Point, int Meter, string AmmoType, int Amount,
    int AtSeconds = 0);
public sealed record Work(string Id, string Engineer, int AtSeconds, int DurationSeconds);
public sealed record Decision(string Objective, Outcome Outcome, string Reason);
