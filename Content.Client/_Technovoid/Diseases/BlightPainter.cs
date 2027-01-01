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
    private static readonly Vector3 Wing = new(185, 176, 156);
    private static readonly Vector3 WingDark = new(143, 134, 114);
    private static readonly Vector3 Body = new(77, 70, 58);
    private static readonly Vector3 Char = Hex(0x4A3524);
    private static readonly Vector3 Ember = Hex(0xB4552A);
    private static readonly Vector3 Flame = Hex(0xE39A4A);
    private static readonly Vector3 Spark = Hex(0xF3D08A);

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
                    StrainLook.Moth => PaintDust(gx, gy, field, spot.Seed),
                    StrainLook.Blood => PaintBlood(spot, gx, gy, field, frame),
                    StrainLook.Mirage => PaintMirage(gx, gy, field, spot.Seed, frame),
                    StrainLook.Gills => PaintGills(spot, gx, gy, field, frame),
                    _ => PaintNoise(gx, gy, field, spot.Seed, frame),
                };
                if (color.W > 0f)
                    Put(px, py, color);
            }
        }

        if (spot.Look == StrainLook.Mycelium)
            PaintCaps(spot);
        else if (spot.Look == StrainLook.Moth)
            PaintMoths(spot, frame);

        if (spot.Dry > 0f && spot.Look != StrainLook.Blood)
            Fade(spot);

        return _pixels;
    }

    public static void Singe(Rgba32[] pixels, BlightSpot spot, int frame)
    {
        for (var i = 0; i < pixels.Length; i++)
        {
            if (pixels[i].A == 0)
                continue;

            var heat = BlightNoise.Value((spot.X * 32 + i % Side) / 3f, (spot.Y * 32 + i / Side) / 3f - frame * 0.9f, spot.Seed + 91);
            if (heat > 0.45f)
                pixels[i] = Tone(new Vector4(heat > 0.78f ? Char : heat > 0.62f ? Ember : heat > 0.5f ? Flame : Spark, 1f));
        }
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

    private static Vector4 PaintDust(int x, int y, float field, int seed)
    {
        var edge = field * 1.08f - BlightNoise.Layered(x / 15f, y / 15f, seed + 2) * 0.95f;
        if (edge <= 0f)
            return Vector4.Zero;

        var grain = BlightNoise.Hash(x, y, seed + 3);
        var light = 0.82f + grain * 0.3f;
        return new Vector4(148f * light, 142f * light, 130f * light, Math.Clamp(edge * 2.1f, 0f, 1f) * (0.42f + grain * 0.28f));
    }

    private static Vector4 PaintBlood(BlightSpot spot, int x, int y, float field, int frame)
    {
        var seed = spot.Seed;
        var grain = BlightNoise.Hash(x, y, seed + 12);
        var edge = field * (1.12f + BlightSpot.Seam(x, y) * 0.2f) - BlightNoise.Layered(x / 14f, y / 14f, seed + 6) + (grain - 0.5f) * 0.07f;
        if (edge <= 0f)
            return edge > -0.07f && grain > 0.72f ? Soak(new Vector3(0.95f, 0.6f, 0.58f), 0.45f * (1f - spot.Dry * 0.5f)) : Vector4.Zero;

        var deep = Math.Clamp(edge * 2.4f, 0f, 1f);
        var fiber = BlightNoise.Value(x / 3f, y / 3f, seed + 7) * 0.5f + BlightNoise.Value(x / 9f, y / 9f, seed + 8) * 0.5f;
        var rim = edge < 0.045f ? 0.72f : 1f;
        var red = MathHelper.Lerp(1.02f, spot.Top ? 0.62f : 0.92f, deep) * (0.8f + fiber * 0.38f) * rim;
        var rest = MathHelper.Lerp(0.36f, spot.Wall ? 0.14f : 0.08f, deep) * (0.8f + fiber * 0.4f) * rim;
        var fresh = new Vector3(red, rest, rest);
        if (deep > 0.55f && fiber > 0.66f && grain > 0.35f)
            fresh += new Vector3(0.2f, 0.1f, 0.1f) * (1f - spot.Dry);

        if (spot.Boils && BlightNoise.Hash(x >> 1, y >> 1, seed + 40 + frame) > 0.96f)
            fresh = new Vector3(1f, 0.55f, 0.52f);

        var crust = new Vector3(0.62f, 0.42f, 0.36f) * (0.8f + fiber * 0.45f) * rim;
        return Soak(Vector3.Lerp(fresh, crust, spot.Dry), (0.74f + deep * 0.26f) * (1f - spot.Dry * 0.25f));

        Vector4 Soak(Vector3 color, float alpha)
        {
            return spot.Soaks
                ? new Vector4(Vector3.Clamp(new Vector3(1f - alpha) + color * alpha, Vector3.Zero, Vector3.One) * 255f, 1f)
                : new Vector4(color * 130f, alpha);
        }
    }

    private static Vector4 PaintMirage(int x, int y, float field, int seed, int frame)
    {
        var edge = field * 1.1f - BlightNoise.Layered(x / 18f, y / 18f, seed + 1) * 0.75f;
        if (edge <= 0f)
            return Vector4.Zero;

        var phase = BlightNoise.Layered(x / 30f, y / 22f, seed + 4) * 3.2f + edge * 1.3f + frame * 0.05f;
        return new Vector4(70f + Wave(0f) * 150f, 70f + Wave(0.33f) * 140f, 86f + Wave(0.62f) * 160f, Math.Clamp(edge * 2f, 0f, 1f) * 0.23f + (edge < 0.03f ? 0.12f : 0f));

        float Wave(float shift)
        {
            return 0.5f + 0.5f * MathF.Cos(MathF.Tau * (phase + shift));
        }
    }

    private static Vector4 PaintGills(BlightSpot spot, int x, int y, float field, int frame)
    {
        var seed = spot.Seed;
        var edge = field * 1.15f - BlightNoise.Layered(x / 12f, y / 12f, seed + 3) * 0.85f;
        if (edge <= 0f)
            return Vector4.Zero;

        if (edge < 0.05f)
            return new Vector4(74f, 34f, 36f, 0.8f);

        var middle = (FloorDiv(x, 32) + 0.5f) * 32f;
        var fold = x + MathF.Sin(y / 9f + middle) * 4f + (BlightNoise.Value(x / 10f, y / 10f, seed) - 0.5f) * 9f + (BlightNoise.Value(x / 38f, y / 38f, seed + 5) - 0.5f) * 58f;
        var side = (fold % 7f + 7f) % 7f;
        var slit = 1.1f + frame / 3f * 1.9f;
        if (side < slit)
            return new Vector4(58f, 18f, 22f, 0.95f);

        var part = (side - slit) / (7f - slit);
        return new Vector4(MathHelper.Lerp(226f, 158f, part), MathHelper.Lerp(172f, 96f, part), MathHelper.Lerp(162f, 92f, part), 0.93f);
    }

    private void PaintMoths(BlightSpot spot, int frame)
    {
        if (spot.Growth < 0.5f)
            return;

        var count = 1 + Math.Min(3, spot.Age);
        for (var i = 0; i < count; i++)
        {
            var fate = BlightNoise.Hash(spot.X * 7 + i, spot.Y, 70);
            var flies = fate > 0.55f;
            var x = Margin + 4 + (int) (BlightNoise.Hash(spot.X, spot.Y * 3 + i, 72) * 24f);
            var y = Margin + 4 + (int) (BlightNoise.Hash(spot.Y, spot.X * 3 + i, 73) * 24f);
            if (flies)
            {
                var angle = frame * MathF.PI / 2f * (fate > 0.78f ? 1f : -1f) + fate * 40f;
                x += (int) MathF.Round(MathF.Cos(angle) * 4f);
                y += (int) MathF.Round(MathF.Sin(angle) * 3f);
            }

            var wing = flies && (frame + i) % 2 == 0 ? 1 : 3;
            var color = fate > 0.3f ? Wing : WingDark;
            for (var part = -wing; part <= wing; part++)
            {
                Put(x + part, y + 2, new Vector4(0f, 0f, 0f, 0.35f));
                if (part == 0)
                    continue;

                Put(x + part, y - 1, new Vector4(color, 1f));
                Put(x + part, y, new Vector4(color * 0.86f, 1f));
            }

            for (var part = -1; part < 2; part++)
                Put(x, y + part, new Vector4(Body, 1f));
        }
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

        _pixels[y * Side + x] = Tone(color);
    }

    public static Rgba32 Tone(Vector4 color)
    {
        return new Rgba32((byte) Math.Clamp(color.X, 0f, 255f), (byte) Math.Clamp(color.Y, 0f, 255f), (byte) Math.Clamp(color.Z, 0f, 255f), (byte) (Math.Clamp(color.W, 0f, 1f) * 255f));
    }

    private static int FloorDiv(int value, int by)
    {
        return (int) MathF.Floor(value / (float) by);
    }
}
