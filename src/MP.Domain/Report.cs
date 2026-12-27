namespace MP.Domain;

public enum Condition { Fit, Light, Medium, Heavy }
public enum Machine { Intact, Damaged, Disabled, Lost }
public enum Status { Pending, Moving, Holding, Waiting, Stopped, Incapacitated, OnBoard, Arrived,
    Evacuated, Captured, Surrendered, Withdrawn, Working, Sheltered }
public enum Control { Free, Held, Disputed, Grey, Protected }
public enum Outcome { Success, Partial, Failure, ForGM }
public enum EndReason { TimeLimit, SideOut, GameMaster, ObjectivesFinal }

public sealed record Position(string Point, decimal Meter, string? House = null);
public sealed record UnitResult(
    string Id, string Model, Kind Kind, string Side, string InitialGroup, string Group,
    string? Name, string? Vehicle, string? Equipment, int Ammo, int Spent,
    Condition Wound, Machine? Machine, bool CanMove, bool CanAct,
    Position? Position, decimal Distance, Status Status, string Reason,
    string? OrderTarget, bool Officer, int Training, bool Treated = false, int Received = 0,
    bool Immobilized = false, bool Broken = false, string? Captor = null, string? LastSeen = null,
    long? SeenMs = null, long? ReportMs = null, string? ReportPoint = null);

public sealed record PointResult(string Point, Control Control, string? Owner);
public sealed record GoalResult(string Id, string Side, Goal Goal, int Actual, int Required, Outcome Outcome);
public sealed record Summary(string Side, int People, int Vehicles, int Wounded,
    int Dead, int VehiclesLost, int Spent, int Pending, int Evacuated = 0, int Captured = 0,
    int Surrendered = 0, int Withdrawn = 0, int Unavailable = 0);

// Отметка игрового времени целая, в миллисекундах. Ссылки — постоянные номера.
public sealed record Check(int Base, int Adjustment, int? Face, decimal Influence,
    decimal Chance, decimal Sample, bool Success);
public sealed record Entry(long TimeMs, string Event, string Subject,
    string? Target = null, string? Point = null, string? Detail = null,
    int? Value = null, Check? Check = null);

public sealed record BattleReport(
    string Battle, int Seed, long TimeMs, EndReason[] Reasons, Summary[] Sides,
    GoalResult[] Objectives, PointResult[] Points, UnitResult[] Units, Entry[] Journal,
    SupportResult[]? Support = null, HouseResult[]? Houses = null, Stock[]? Stores = null,
    Item[]? Items = null, ObservationResult[]? Observations = null);

public sealed record ObservationResult(long TimeMs, string Side, string Point,
    string[] Observers, string[] Identified, bool Presence, Check? Check);

public sealed record SupportResult(string Id, string State, int Completed, int Remaining,
    Machine? Aircraft = null, string[]? OnBoard = null);
public sealed record HouseResult(string Id, string Point, decimal Meter, int Durability, string? Owner);
public sealed record Stock(string Id, int Remaining, int Delivered, bool Present);
public sealed record Item(string Id, string Origin, string Equipment, string? Owner, Position? Location,
    int Ammo, bool Trophy, bool Broken);

public sealed record RunRecord(string EngineVersion, Scenario Scenario, BattleReport Report);
