using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using MP.Domain;
using MP.Engine;

namespace MP.Application;

public static class Files
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        NumberHandling = JsonNumberHandling.Strict,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.BasicLatin, UnicodeRanges.Cyrillic),
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static T Read<T>(string text) where T : class =>
        JsonSerializer.Deserialize<T>(text, Options) ?? throw new JsonException("Получен пустой документ.");

    public static Scenario Load(string path)
    {
        var scenario = Read<Scenario>(File.ReadAllText(path));
        // System.Text.Json проверяет свойства, но допускает null внутри массивов.
        static void Validate<T>(IEnumerable<T>? array)
        {
            if (array != null && array.Any(x => x is null))
                throw new JsonException("В массиве сценария есть пустой элемент.");
        }
        Validate(scenario.Rules.Models);
        Validate(scenario.Points);
        Validate(scenario.Links);
        Validate(scenario.Groups);
        Validate(scenario.Transfers);
        Validate(scenario.Orders);
        Validate(scenario.Overrides);
        Validate(scenario.Objectives);
        Validate(scenario.Decisions);
        Validate(scenario.Flights);
        Validate(scenario.Depots);
        Validate(scenario.Barrages);
        Validate(scenario.Works);
        Validate(scenario.Rules.Catalogue);
        Validate(scenario.Rules.Districts);
        Validate(scenario.Rules.Support);
        foreach (var group in scenario.Groups) Validate(group.Units);
        foreach (var order in scenario.Orders) { Validate(order.Route); Validate(order.Fallback); }
        foreach (var goal in scenario.Objectives) Validate(goal.Points);
        foreach (var change in scenario.Transfers ?? []) Validate(change.Units);
        return scenario;
    }

    public static RunRecord Replay(RunRecord saved) => Replay(saved, default);

    public static RunRecord Replay(RunRecord saved, CancellationToken token)
    {
        var battle = new Battle(saved.Scenario, saved.EngineVersion);
        RunRecord repeat;
        if (saved.Report.Reasons.Contains(EndReason.GameMaster))
        {
            do { token.ThrowIfCancellationRequested(); battle.Step(); } while (!battle.Finished && battle.TimeMs < saved.Report.TimeMs);
            repeat = battle.Stop();
        }
        else repeat = battle.Run(token);
        token.ThrowIfCancellationRequested();

        if (Write(repeat.Report) != Write(saved.Report))
            throw new InvalidDataException("Сохранённый отчёт не совпал с повторным расчётом.");
        return repeat;
    }
}
