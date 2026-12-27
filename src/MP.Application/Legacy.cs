using System.Text.Json;
using MP.Domain;

namespace MP.Application;

public sealed record LegacyPreview(Scenario Result, string[] Warnings, int Added, string[] Unknown);

/// <summary>Читает старые деревья UnitNode. Возвращает новый сценарий без записи в проект.
/// Состав узла учитывается отдельно от его потомков.</summary>
public static class Legacy
{
    public static LegacyPreview Preview(Scenario scenario, string json, string side, string point,
        Dictionary<string, string>? mapping = null)
    {
        if (!scenario.Groups.Any(g => g.Side == side) || !scenario.Points.Any(p => p.Id == point))
            throw new ArgumentException("Выберите существующие сторону и точку для ввода группы.");
        using var doc = JsonDocument.Parse(json);
        var warnings = new List<string>();
        var unknown = new HashSet<string>(StringComparer.Ordinal);
        var models = scenario.Rules.Models.ToDictionary(m => m.Id, StringComparer.Ordinal);
        var groups = scenario.Groups.ToList();
        var overrides = (scenario.Overrides ?? []).ToList();
        var usedGroups = groups.Select(g => g.Id).Concat(groups.Select(g => g.Side)).ToHashSet(StringComparer.Ordinal);
        var prefixes = groups.SelectMany(g => g.Units).Select(b => b.Prefix).ToHashSet(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        long total = groups.SelectMany(g => g.Units).Sum(b => b.Count * (1L + models[b.Model].CrewCount));
        int added = 0, index = 0;

        void Walk(JsonElement node, string? detachment, decimal? inheritedAmmo)
        {
            if (node.ValueKind == JsonValueKind.Array)
            {
                foreach (var child in node.EnumerateArray()) Walk(child, detachment, inheritedAmmo);
                return;
            }
            if (node.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Ожидается дерево UnitNode или массив подразделений.");
            if (!node.TryGetProperty("composition", out var composition) && !node.TryGetProperty("children", out _))
            {
                foreach (string key in new[] { "forces", "formations", "templates", "unit", "force", "template" })
                {
                    if (!node.TryGetProperty(key, out var units)) continue;
                    Walk(units, detachment, inheritedAmmo);
                    return;
                }
                throw new InvalidDataException("В файле нет дерева состава. Выберите экспорт подразделения старого проекта.");
            }
            index++;
            var id = Text(node, "id") ?? $"node-{index}";
            var name = Text(node, "name") ?? id;
            if (!visited.Add(id))
            {
                warnings.Add($"Узел {id} повторяется. Повторное включение пропущено вместе с потомками.");
                return;
            }
            detachment ??= name;
            decimal? ammo = inheritedAmmo;
            if (node.TryGetProperty("state", out var state) && state.ValueKind == JsonValueKind.Object &&
                state.TryGetProperty("ammo", out var value))
            {
                if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var percent) &&
                    percent is >= 0 and <= 100) ammo = percent;
                else warnings.Add($"{name} — неизвестное значение остатка БК, оставлено наследуемое.");
            }
            List<Batch> batches = [];
            if (composition.ValueKind == JsonValueKind.Array)
            {
                int row = 0;
                foreach (var entry in composition.EnumerateArray())
                {
                    row++;
                    if (entry.ValueKind != JsonValueKind.Object || Text(entry, "typeId") is not { } type ||
                        !Count(entry, "current", out int count))
                    {
                        warnings.Add($"{name} — строка {row} пропущена. Нет типа или целого значения current.");
                        continue;
                    }
                    if (Count(entry, "authorized", out var authorized) && count != authorized)
                        warnings.Add($"{name} / {type} — в строю {count}, штат {authorized}. Учтён фактический состав.");
                    if (Count(entry, "recoverable", out var unavailable) && unavailable > 0)
                        warnings.Add($"{name} / {type} — вне строя {unavailable}. Состояние неизвестно, эти карточки не добавлены.");
                    if (count == 0) continue;
                    string target = mapping?.GetValueOrDefault(type) ?? type;
                    if (!models.TryGetValue(target, out var model))
                    {
                        unknown.Add(type);
                        warnings.Add($"{name} — для {type} не выбран образец. Пропущено {count}.");
                        continue;
                    }
                    long units = count * (1L + model.CrewCount);
                    if (total + units > 10_000)
                        throw new InvalidDataException("Вместе с экипажами состав превысит 10 000 участников.");
                    total += units;
                    added += (int)units;
                    string prefix = Unique($"MP-{id}-{row}", prefixes);
                    batches.Add(new(prefix, model.Id, count));
                    if (model.CrewCount > 0)
                        warnings.Add($"{name} — для {model.Id} создан экипаж ({units - count} чел.). Проверьте, не учтён ли он отдельно.");
                    if (ammo is decimal level && level < 100 && model.Ammo > 0)
                    {
                        long budget = (long)decimal.Floor(level * model.Ammo * count / 100);
                        for (int i = 1; i <= count; i++)
                        {
                            int personal = (int)(budget / count + (i <= budget % count ? 1 : 0));
                            overrides.Add(new($"{prefix}-{i:D4}", Ammo: personal));
                        }
                        warnings.Add($"{name} / {type} — БК {level}% распределён по {count} карточкам, всего {budget}.");
                    }
                }
            }
            else if (composition.ValueKind != JsonValueKind.Undefined)
                throw new InvalidDataException($"Узел {name} содержит некорректный состав.");
            if (batches.Count > 0)
                groups.Add(new(Unique(name, usedGroups), side, point, 0, [.. batches], Detachment: detachment));
            if (node.TryGetProperty("children", out var children))
            {
                if (children.ValueKind != JsonValueKind.Array)
                    throw new InvalidDataException($"Узел {name} содержит некорректный список потомков.");
                Walk(children, detachment, ammo);
            }
        }

        Walk(doc.RootElement, null, null);
        warnings.Add("Личная история неизвестна. Приказы, подготовку, командиров и общее состояние стоит проверить. Старые модификаторы не применяются.");
        if (added == 0) warnings.Add("Ни одной новой карточки. Проверьте соответствие типов и фактическую численность.");
        var result = scenario with
        {
            Groups = [.. groups],
            Overrides = overrides.Count == 0 ? scenario.Overrides : [.. overrides]
        };
        return new(result, [.. warnings], added, [.. unknown.Order(StringComparer.Ordinal)]);
    }

    private static string? Text(JsonElement node, string property) =>
        node.TryGetProperty(property, out var item) && item.ValueKind == JsonValueKind.String &&
        !string.IsNullOrWhiteSpace(item.GetString()) ? item.GetString() : null;

    private static bool Count(JsonElement node, string property, out int count)
    {
        count = 0;
        return node.TryGetProperty(property, out var item) && item.ValueKind == JsonValueKind.Number &&
            item.TryGetInt32(out count) && count >= 0;
    }

    private static string Unique(string name, HashSet<string> seen)
    {
        string candidate = name;
        int n = 2;
        while (!seen.Add(candidate)) candidate = $"{name}-{n++}";
        return candidate;
    }
}
