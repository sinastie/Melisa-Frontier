using System.Numerics;

namespace Content.Shared._Technovoid.Breach;

public static class BreachShape
{
    public const int Pixels = 32;
    public const int Cells = 8;
    public const float Away = 1000f;
    private const float Flare = 0.22f;
    private const float Margin = 30f;
    private const int MaxPits = 6;

    public static float Fraction(float value)
    {
        return value - MathF.Floor(value);
    }

    public static float Hash(float x, float y)
    {
        var a = Fraction(x * 0.1031f);
        var b = Fraction(y * 0.1031f);
        var d = a * (b + 33.33f) + b * (a + 33.33f) + a * (a + 33.33f);
        return Fraction((a + d + b + d) * (a + d));
    }

    public static float Noise(float x, float y)
    {
        var i = MathF.Floor(x);
        var j = MathF.Floor(y);
        var u = x - i;
        var v = y - j;
        u = u * u * (3f - 2f * u);
        v = v * v * (3f - 2f * v);
        var low = Mix(Hash(i, j), Hash(i + 1f, j), u);
        var high = Mix(Hash(i, j + 1f), Hash(i + 1f, j + 1f), u);
        return Mix(low, high, v);
    }

    public static float Step(float from, float to, float value)
    {
        value = Math.Clamp((value - from) / (to - from), 0f, 1f);
        return value * value * (3f - 2f * value);
    }

    private static float Mix(float a, float b, float t)
    {
        return a + (b - a) * t;
    }

    public static float Reach(in BreachHole hole)
    {
        return hole.Has(BreachFlags.Skin) || hole.Has(BreachFlags.Tiny)
            ? MathF.Max(hole.Radius * 1.6f + 0.12f, hole.Has(BreachFlags.Through) ? hole.Length * 0.5f : 0f)
            : MathF.Max(hole.Length * 0.5f + 0.2f, MathF.Max(hole.Near, hole.Far) * 1.25f + 0.55f);
    }

    public static Vector3[] Pits(in BreachHole hole)
    {
        if (hole.Has(BreachFlags.Skin) || hole.Has(BreachFlags.Tiny))
            return Array.Empty<Vector3>();

        var random = new System.Random((int) (hole.Seed * 991f) + 7);
        var pits = new List<Vector3>();
        for (var side = -1; side <= 1; side += 2)
        {
            var count = 1 + (int) (random.NextDouble() * 2.4);
            for (var i = 0; i < count && pits.Count < MaxPits; i++)
            {
                var across = ((side < 0 ? hole.Near : hole.Far) * Pixels + 17f + (float) random.NextDouble() * 15f) * side;
                var along = ((float) random.NextDouble() - 0.5f) * hole.Length * Pixels * 0.6f;
                pits.Add(new Vector3(along, across, 1.8f + (float) random.NextDouble() * 3.4f));
            }
        }

        return pits.ToArray();
    }

    private static float Lump(float a, float b, float radius, float seed, float stretch)
    {
        if (MathF.Abs(a / stretch) - radius > Margin || MathF.Abs(b) - radius > Margin)
            return Away;

        var rough = MathF.Min(6.5f, radius * 0.34f);
        var x = a
            + (Noise(a * 0.09f + seed, b * 0.09f) - 0.5f) * 2.4f * rough
            + (Noise(a * 0.24f + seed * 2f, b * 0.24f + 5f) - 0.5f) * rough;
        var y = b
            + (Noise(a * 0.09f + seed + 30f, b * 0.09f) - 0.5f) * 2.4f * rough
            + (Noise(a * 0.24f + seed * 2f + 9f, b * 0.24f) - 0.5f) * rough;
        x /= stretch;
        return MathF.Sqrt(x * x + y * y) - radius;
    }

    public static void Measure(in BreachHole hole, Vector3[] pits, Vector2 offset, out float gap, out float tear)
    {
        gap = Away;
        tear = Away;
        var along = Vector2.Dot(offset, hole.Direction);
        var across = offset.Y * hole.Direction.X - offset.X * hole.Direction.Y;
        var length = hole.Length * Pixels;
        if (hole.Has(BreachFlags.Skin) || hole.Has(BreachFlags.Tiny))
        {
            var stretch = hole.Has(BreachFlags.Big) ? 1.55f : hole.Has(BreachFlags.Tiny) ? 0.85f : 1.15f;
            tear = Lump(across, along, hole.Radius * Pixels, hole.Seed, stretch);
            if (hole.Has(BreachFlags.Tiny) && hole.Has(BreachFlags.Through) && MathF.Abs(along) < length * 0.5f + 2f)
            {
                var bore = MathF.Abs(across + (Noise(along * 0.16f + hole.Seed, hole.Seed) - 0.5f) * 3f)
                    - hole.Radius * Pixels * (0.34f + 0.22f * Noise(along * 0.21f, hole.Seed + 4f));
                gap = bore;
                tear = MathF.Min(tear, bore - 1.4f - 2.2f * Noise(along * 0.23f + hole.Seed * 3f, 8f));
            }

            return;
        }

        if (MathF.Abs(along) < length * 0.5f + 20f)
        {
            var side = across < 0f ? 0f : 1f;
            var edge = (across < 0f ? hole.Near : hole.Far) * Pixels * (1f + Flare * along / MathF.Max(length, 1f))
                + (Noise(along * 0.10f + hole.Seed, side * 7f + hole.Seed) - 0.5f) * 10f
                + (Noise(along * 0.31f + hole.Seed * 3f, side * 3f + hole.Seed) - 0.5f) * 4f;
            var distance = MathF.Abs(across) - edge;
            if (hole.Has(BreachFlags.Through))
            {
                gap = distance;
                tear = distance - (4f + Noise(along * 0.13f + hole.Seed * 5f, side * 9f + hole.Seed) * 11f);
            }
            else
            {
                tear = MathF.Max(distance, along - length * 0.5f + 7f + (Noise(across * 0.12f + hole.Seed, 3f) - 0.5f) * 8f);
            }
        }

        foreach (var pit in pits)
            tear = MathF.Min(tear, Lump(along - pit.X, across - pit.Y, pit.Z, hole.Seed + pit.Z * 11f, 1f));
    }

    public static ulong Solid(List<BreachHole> holes)
    {
        var solid = ulong.MaxValue;
        foreach (var hole in holes)
        {
            if (!hole.Cuts)
                continue;

            var center = hole.Position * Pixels;
            var none = Array.Empty<Vector3>();
            for (var row = 0; row < Cells; row++)
            {
                for (var column = 0; column < Cells; column++)
                {
                    var bit = 1UL << (row * Cells + column);
                    if ((solid & bit) == 0)
                        continue;

                    var open = 0;
                    for (var i = 0; i < 4; i++)
                    {
                        var spot = new Vector2(column * 4 + 1 + (i & 1) * 2 - Pixels / 2, row * 4 + 1 + (i >> 1) * 2 - Pixels / 2);
                        Measure(hole, none, spot - center, out var gap, out _);
                        if (gap <= 0f)
                            open++;
                    }

                    if (open >= 2)
                        solid &= ~bit;
                }
            }
        }

        return solid;
    }
}
