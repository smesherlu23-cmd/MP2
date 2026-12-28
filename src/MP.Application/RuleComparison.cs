using MP.Domain;
using MP.Engine;

namespace MP.Application;

public sealed record FacePreview(int Face, decimal Modifier, decimal Probability);

public static class RuleComparison
{
    // Пользователь переносит механику. Все ссылки сценария на именованные
    // шаблоны, экипажи, застройку и оснащение остаются локальными.
    public static RuleSet Borrow(RuleSet current, RuleSet source) => source with
    {
        Models = current.Models, Catalogue = current.Catalogue,
        Districts = current.Districts, Support = current.Support
    };

    // Иллюстрация индивидуальной проверки при известной грани общего броска.
    // Ее расчёт не изменяет начальное число или события сценария.
    public static FacePreview[] Preview(RuleSet rules, int baseChance, int adjustment)
    {
        if (baseChance is <0 or >100) throw new ArgumentOutOfRangeException(nameof(baseChance));
        Chance.Modifier(rules.Dice, rules.Influence, 1);
        return Enumerable.Range(1, rules.Dice).Select(face =>
        {
            var modifier = Chance.Modifier(rules.Dice, rules.Influence, face);
            return new FacePreview(face, modifier, Chance.Final(baseChance, adjustment, modifier));
        }).ToArray();
    }
}
