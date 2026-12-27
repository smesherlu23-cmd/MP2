using MP.Domain;

namespace MP.Engine;

public static class Chance
{
    public static decimal Modifier(int dice, int influence, int face)
    {
        if (dice is not (4 or 6 or 8 or 10 or 12 or 20) || face < 1 || face > dice ||
            influence < 0 || influence > 100 || influence % 5 != 0)
            throw new ArgumentOutOfRangeException(nameof(face), "Проверьте кубик, влияние и грань.");
        int half = dice / 2;
        int offset = face <= half ? face - half : face - half - 1;
        return (decimal)offset * influence / (half - 1);
    }

    public static decimal Final(int basis, int adjustment, decimal modifier) =>
        Math.Clamp(Math.Clamp((decimal)basis + adjustment, 0, 100) * (1m + modifier / 100m), 0, 100);

    // Свой поток для каждого игрового события. Порядок обхода коллекций не расходует чужие броски.
    internal static ulong Key(int seed, long time, params ReadOnlySpan<string> parts)
    {
        ulong hash = Mix((ulong)time ^ ((ulong)(uint)seed << 32));
        foreach (var part in parts)
        {
            hash = Mix(hash ^ (uint)part.Length);
            foreach (char c in part) hash = (hash ^ c) * 1099511628211UL;
        }
        return Mix(hash);
    }

    private static ulong Mix(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }

    internal static int Pick(ulong key, int count) => (int)(((UInt128)key * (uint)count) >> 64);

    internal static Check Test(RuleSet rules, int basis, int adjustment, ulong key, int? face = null)
    {
        var modifier = face is int f ? Modifier(rules.Dice, rules.Influence, f) : 0m;
        var chance = Final(basis, adjustment, modifier);
        var sample = Pick(key, 1_000_000) / 10_000m;
        return new(basis, adjustment, face, modifier, chance, sample, sample < chance);
    }
}
