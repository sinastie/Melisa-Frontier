namespace Content.Client._Technovoid.Diseases;

public static class BlightNoise
{
    public static float Hash(int x, int y, int seed)
    {
        var h = (uint) (x * 374761393 ^ y * 668265263 ^ seed * 1442695041);
        h = (h ^ h >> 13) * 1274126177u;
        return (h ^ h >> 16) / 4294967296f;
    }

    public static int Pick(int count, int x, int y, int seed)
    {
        return Math.Min(count - 1, (int) (Hash(x, y, seed) * count));
    }

    public static float Value(float x, float y, int seed)
    {
        var a = (int) MathF.Floor(x);
        var b = (int) MathF.Floor(y);
        var u = x - a;
        var v = y - b;
        u = u * u * (3f - 2f * u);
        v = v * v * (3f - 2f * v);
        var p = Hash(a, b, seed);
        var q = Hash(a + 1, b, seed);
        var r = Hash(a, b + 1, seed);
        var t = Hash(a + 1, b + 1, seed);
        return p + (q - p) * u + (r - p) * v + (p - q - r + t) * u * v;
    }

    public static float Layered(float x, float y, int seed)
    {
        return Value(x, y, seed) * 0.55f + Value(x * 2.1f, y * 2.1f, seed + 1) * 0.3f + Value(x * 4.3f, y * 4.3f, seed + 2) * 0.15f;
    }
}
