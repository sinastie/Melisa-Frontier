using System.Numerics;
using Content.Shared._Technovoid.Diseases;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._Technovoid.Diseases;

public sealed class BlightPainter
{
    public const int Side = 64;
    private const int Margin = 16;

    private static readonly Vector3[] Rust = [Hex(0x2B1710), Hex(0x45251A), Hex(0x66371F), Hex(0x824A28), Hex(0x9A6238)];
    private static readonly Vector3[] Mycelium = [Hex(0x6F6A5B), Hex(0x9B947F), Hex(0xC6BEA6), Hex(0xDED7C1)];
    private static readonly Vector3[] Glass = [Hex(0x3B4F59), Hex(0x557280), Hex(0x7894A1), Hex(0xA5BBC4)];
    private static readonly Vector3 AcidRim = new(150, 158, 84);
    private static readonly Vector3 AcidHalo = new(92, 98, 58);
    private static readonly Vector3 AcidDeep = new(30, 33, 29);
    private static readonly Vector3 AcidPop = new(138, 146, 82);

    private readonly Rgba32[] _pixels = new Rgba32[Side * Side];

    public Rgba32[] Paint(BlightSpot spot, int frame)
    {
        Array.Clear(_pixels);
        for (var py = 0; py < Side; py++)
        {
            for (var px = 0; px < Side; px++)
            {
                var x = px - Margin;
                var y = py - Margin;
                if (!spot.Owns(x, y))
                    continue;

                var field = spot.Field(x + 0.5f, y + 0.5f);
                if (field <= 0.02f)
                    continue;

                var gx = spot.X * 32 + x;
                var gy = spot.Y * 32 + y;
                var color = spot.Look switch
                {
                    StrainLook.Rust => PaintRust(gx, gy, field, spot.Seed),
                    StrainLook.Acid => PaintAcid(spot, gx, gy, frame),
                    StrainLook.Mycelium => PaintMycelium(gx, gy, field, spot.Seed),
                    StrainLook.Glass => PaintGlass(spot, gx, gy),
                    _ => PaintNoise(gx, gy, field, spot.Seed, frame),
                };
                if (color.W > 0f)
                    Put(px, py, color);
            }
        }

        if (spot.Look == StrainLook.Mycelium)
            PaintCaps(spot);

        if (spot.Dry > 0f)
            Fade(spot);

        return _pixels;
    }

    public static Vector3 Hex(int value)
    {
        return new Vector3(value >> 16 & 255, value >> 8 & 255, value & 255);
    }

    private static Vector4 PaintRust(int x, int y, float field, int seed)
    {
        var edge = field * 1.15f - BlightNoise.Layered(x / 11f, y / 11f, seed);
        if (edge <= 0f)
            return Vector4.Zero;

        if (edge > 0.35f && BlightNoise.Hash(x >> 1, y >> 1, seed + 9) > 0.965f)
            return new Vector4(Rust[0] * 0.5f, 0.85f);

        var grain = BlightNoise.Hash(x >> 1, y, seed + 4) * 0.5f + BlightNoise.Value(x / 3f, y / 3f, seed + 6) * 0.7f;
        var step = (int) Math.Clamp(edge * 5f + grain * 1.6f - 0.25f, 0f, 3.99f);
        var index = edge < 0.05f ? 0 : Math.Min(4, step + (grain > 0.95f ? 1 : 0));
        return new Vector4(Rust[index] * 0.92f, edge < 0.05f ? 0.55f : 0.86f);
    }

    private static Vector4 PaintAcid(BlightSpot spot, int x, int y, int frame)
    {
        var seed = spot.Seed;
        var best = 9f;
        for (var b = -1; b < 2; b++)
        {
            for (var a = -1; a < 2; a++)
            {
                var cx = FloorDiv(x, 15) + a;
                var cy = FloorDiv(y, 15) + b;
                var ux = (cx + 0.2f + BlightNoise.Hash(cx, cy, seed + 1) * 0.6f) * 15f;
                var uy = (cy + 0.2f + BlightNoise.Hash(cx, cy, seed + 2) * 0.6f) * 15f;
                var radius = Math.Clamp(spot.Field(ux - spot.X * 32, uy - spot.Y * 32) * 1.5f - BlightNoise.Hash(cx, cy, seed) * 0.75f, 0f, 1f) * 13.5f;
                if (radius < 1f)
                    continue;

                var distance = MathF.Sqrt((x - ux) * (x - ux) + (y - uy) * (y - uy)) - radius + (BlightNoise.Value(x / 3f, y / 3f, seed + 3) - 0.5f) * 2.4f;
                best = MathF.Min(best, distance);
            }
        }

        if (best >= 2.4f)
            return Vector4.Zero;

        if (best >= 0f)
            return new Vector4(AcidHalo, 0.5f);

        if (best > -1.6f)
            return new Vector4(AcidRim, 0.8f);

        return BlightNoise.Hash(x >> 1, y >> 1, seed + 12 + frame) > 0.985f
            ? new Vector4(AcidPop, 1f)
            : new Vector4(AcidDeep, 0.55f + Math.Clamp(-best / 5f, 0f, 1f) * 0.15f);
    }

    private static Vector4 PaintMycelium(int x, int y, float field, int seed)
    {
        var wx = x + (BlightNoise.Value(x / 9f, y / 9f, seed) - 0.5f) * 16f;
        var wy = y + (BlightNoise.Value(x / 9f, y / 9f, seed + 1) - 0.5f) * 16f;
        var thick = MathF.Abs(BlightNoise.Value(wx / 12f, wy / 12f, seed + 2) - 0.5f);
        var thin = MathF.Abs(BlightNoise.Value(wx / 6f, wy / 6f, seed + 3) - 0.5f);
        var width = field * 0.05f;
        var tone = thick < width ? 2 : thin < width * 0.8f && field > 0.35f ? 1 : -1;
        if (tone >= 0)
            return new Vector4(Mycelium[tone + (BlightNoise.Hash(x, y, seed + 7) > 0.8f ? 1 : 0)], 0.88f);

        var film = field * 1.05f - 0.42f - BlightNoise.Layered(x / 8f, y / 8f, seed + 4);
        if (film > 0f)
            return new Vector4(Mycelium[1], Math.Clamp(film * 4f, 0f, 1f) * 0.62f);

        return thick < width * 1.8f ? new Vector4(0f, 0f, 0f, 0.28f) : Vector4.Zero;
    }

    private static Vector4 PaintGlass(BlightSpot spot, int x, int y)
    {
        const float size = 9f;
        var seed = spot.Seed;
        var first = float.MaxValue;
        var second = float.MaxValue;
        var cell = 0f;
        var field = 0f;
        for (var b = -1; b < 2; b++)
        {
            for (var a = -1; a < 2; a++)
            {
                var cx = (int) MathF.Floor(x / size) + a;
                var cy = (int) MathF.Floor(y / size) + b;
                var ux = (cx + BlightNoise.Hash(cx, cy, seed)) * size;
                var uy = (cy + BlightNoise.Hash(cx, cy, seed + 1)) * size;
                var distance = MathF.Sqrt((x - ux) * (x - ux) + (y - uy) * (y - uy));
                if (distance < first)
                {
                    second = first;
                    first = distance;
                    cell = BlightNoise.Hash(cx, cy, seed + 2);
                    field = spot.Field(ux - spot.X * 32, uy - spot.Y * 32);
                }
                else if (distance < second)
                {
                    second = distance;
                }
            }
        }

        if (field < cell * 0.8f + 0.08f)
            return Vector4.Zero;

        var seam = second - first < 0.9f;
        var stripe = ((x * 2 - y) / size + cell * 7f) % 3f;
        var shine = stripe is >= 0f and < 0.5f ? 1.22f : 0.86f + cell * 0.2f;
        var color = Glass[seam ? 2 : cell > 0.7f ? 1 : 0] * shine;
        return new Vector4(Vector3.Min(color, new Vector3(255f)), seam ? 0.5f : 0.34f + field * 0.24f + cell * 0.1f);
    }

    private static Vector4 PaintNoise(int x, int y, float field, int seed, int frame)
    {
        var tx = FloorDiv(x, 32);
        var ty = FloorDiv(y, 32);
        if (BlightNoise.Hash(tx, ty * 9 + (y >> 3), seed + (frame >> 1)) < field * 0.12f && BlightNoise.Hash(x >> 1, y >> 1, frame) > 0.45f)
        {
            var bright = BlightNoise.Hash(x >> 1, y, frame + 3) * 150f + 30f;
            return new Vector4(bright, bright * 1.03f, bright * 1.05f, 0.95f);
        }

        var torn = BlightNoise.Hash(x >> 4, y >> 2, seed + frame);
        var alpha = field * 0.34f;
        var tone = 78f;
        if (torn < field * 0.5f)
        {
            tone = BlightNoise.Hash(y >> 2, frame, seed + 2) > 0.5f ? 120f : 34f;
            alpha = field * 0.5f;
        }

        if (((y % 3) + 3) % 3 == 0)
        {
            tone *= 0.55f;
            alpha += field * 0.14f;
        }

        if (BlightNoise.Hash(tx, ty, seed + (frame >> 1)) > 0.55f)
            tone *= 0.7f;

        return new Vector4(tone, tone * 1.03f, tone * 1.06f, alpha);
    }

    private void PaintCaps(BlightSpot spot)
    {
        if (spot.Growth < 0.8f)
            return;

        var id = spot.X * 92821 + spot.Y * 68917;
        var count = 1 + (int) (BlightNoise.Hash(id, 1, 6) * 4f);
        for (var i = 0; i < count && spot.Age >= i; i++)
        {
            var cx = Margin + 5 + (int) (BlightNoise.Hash(id, i, 61) * 22f);
            var cy = Margin + 6 + (int) (BlightNoise.Hash(id, i, 62) * 21f);
            var radius = 2f + BlightNoise.Hash(id, i, 63) * 2.6f;
            for (var y = -6; y < 8; y++)
            {
                for (var x = -6; x < 8; x++)
                {
                    var distance = MathF.Sqrt(x * x + y * 1.35f * y * 1.35f);
                    if (distance <= radius)
                        Put(cx + x, cy + y, new Vector4(Mycelium[distance > radius - 1f ? 0 : x + y < -1 ? 3 : x + y < 2 ? 2 : 1], 1f));
                    else if (MathF.Sqrt((x - 1.5f) * (x - 1.5f) + (y - 2f) * 1.35f * (y - 2f) * 1.35f) <= radius)
                        Put(cx + x, cy + y, new Vector4(0f, 0f, 0f, 0.45f));
                }
            }
        }
    }

    private void Fade(BlightSpot spot)
    {
        for (var y = 0; y < Side; y++)
        {
            for (var x = 0; x < Side; x++)
            {
                if (BlightNoise.Value((spot.X * 32 + x) / 4f, (spot.Y * 32 + y) / 4f, spot.Seed + 90) < spot.Dry)
                    _pixels[y * Side + x] = default;
            }
        }
    }

    private void Put(int x, int y, Vector4 color)
    {
        if (x < 0 || y < 0 || x >= Side || y >= Side)
            return;

        _pixels[y * Side + x] = new Rgba32((byte) Math.Clamp(color.X, 0f, 255f), (byte) Math.Clamp(color.Y, 0f, 255f), (byte) Math.Clamp(color.Z, 0f, 255f), (byte) (Math.Clamp(color.W, 0f, 1f) * 255f));
    }

    private static int FloorDiv(int value, int by)
    {
        return (int) MathF.Floor(value / (float) by);
    }
}
