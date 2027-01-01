using System.Numerics;
using Content.Shared._Technovoid.Diseases;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._Technovoid.Diseases;

public sealed class BlobPainter
{
    private const int Side = BlightPainter.Side;
    private const int Margin = 16;

    private readonly Rgba32[] _pixels = new Rgba32[Side * Side];
    private readonly float[] _near = new float[Side * Side];
    private readonly float[] _sum = new float[Side * Side];
    private readonly Vector2[] _slope = new Vector2[Side * Side];
    private readonly Blob[] _blobs = new Blob[Side * Side];

    public static bool Paints(StrainLook look)
    {
        return look is StrainLook.Leech or StrainLook.Swap or StrainLook.Iron or StrainLook.Brood;
    }

    public Rgba32[] Paint(BlightSpot spot, int frame)
    {
        Array.Clear(_pixels);
        if (spot.Look == StrainLook.Swap)
            Pool(spot);
        else
            Drop(spot, frame);

        for (var py = 0; py < Side; py++)
        {
            for (var px = 0; px < Side; px++)
            {
                var x = px - Margin;
                var y = py - Margin;
                if (!spot.Owns(x, y))
                    continue;

                var gx = spot.X * 32 + x;
                var gy = spot.Y * 32 + y;
                if (spot.Dry > 0f && BlightNoise.Value(gx / 4f, gy / 4f, spot.Seed + 90) < spot.Dry)
                    continue;

                var index = py * Side + px;
                var color = spot.Look switch
                {
                    StrainLook.Leech => PaintLeech(spot, x, y, index, frame),
                    StrainLook.Swap => PaintSwap(gx, gy, index, spot.Seed, frame),
                    StrainLook.Iron => PaintIron(index),
                    _ => PaintBrood(spot, x, y, index, frame),
                };
                if (color.W > 0f)
                    _pixels[index] = BlightPainter.Tone(color);
            }
        }

        return _pixels;
    }

    private void Drop(BlightSpot spot, int frame)
    {
        Array.Fill(_near, 9f);
        var seed = spot.Look switch
        {
            StrainLook.Iron => spot.Seed + 1,
            StrainLook.Brood => spot.Seed + 2,
            _ => spot.Seed,
        };
        var step = spot.Look switch
        {
            StrainLook.Iron => 8,
            StrainLook.Brood => 11,
            _ => 13,
        };
        var left = spot.X * 32 - Margin;
        var top = spot.Y * 32 - Margin;
        for (var cy = FloorDiv(top, step) - 1; cy <= FloorDiv(top + Side, step) + 1; cy++)
        {
            for (var cx = FloorDiv(left, step) - 1; cx <= FloorDiv(left + Side, step) + 1; cx++)
            {
                var ux = (cx + 0.22f + BlightNoise.Hash(cx, cy, seed + 1) * 0.56f) * step;
                var uy = (cy + 0.22f + BlightNoise.Hash(cx, cy, seed + 2) * 0.56f) * step;
                var fate = BlightNoise.Hash(cx, cy, seed);
                var radius = GetRadius(spot, spot.Field(ux - spot.X * 32, uy - spot.Y * 32), fate, ux, uy, frame);
                if (radius < 1f)
                    continue;

                Splat(new Blob(new Vector2(ux - left, uy - top), radius, fate), 2f);
            }
        }
    }

    private static float GetRadius(BlightSpot spot, float field, float fate, float x, float y, int frame)
    {
        switch (spot.Look)
        {
            case StrainLook.Leech:
                return field * (2.2f + fate * 5f);
            case StrainLook.Iron:
                var clump = Math.Clamp(field * 1.7f - 0.15f - BlightNoise.Layered(x / 24f, y / 24f, spot.Seed + 6) * 1.25f, 0f, 1f);
                return field < 0.05f ? 0f : clump * (4.2f + fate * 2.6f) * (1f + MathF.Sin(frame * 0.8f + fate * 9f) * 0.06f);
            default:
                return fate < 0.3f ? 0f : Math.Clamp(field * 1.3f - 0.12f, 0f, 1f) * (2.6f + fate * 3.1f);
        }
    }

    private void Splat(Blob blob, float edge)
    {
        var reach = blob.Radius + edge;
        for (var y = Math.Max(0, (int) (blob.At.Y - reach)); y <= Math.Min(Side - 1, (int) (blob.At.Y + reach) + 1); y++)
        {
            for (var x = Math.Max(0, (int) (blob.At.X - reach)); x <= Math.Min(Side - 1, (int) (blob.At.X + reach) + 1); x++)
            {
                var distance = (new Vector2(x, y) - blob.At).Length() - blob.Radius;
                var index = y * Side + x;
                if (distance >= _near[index])
                    continue;

                _near[index] = distance;
                _blobs[index] = blob;
            }
        }
    }

    private void Pool(BlightSpot spot)
    {
        const int step = 12;
        Array.Clear(_sum);
        Array.Clear(_slope);
        var left = spot.X * 32 - Margin;
        var top = spot.Y * 32 - Margin;
        for (var cy = FloorDiv(top, step) - 2; cy <= FloorDiv(top + Side, step) + 2; cy++)
        {
            for (var cx = FloorDiv(left, step) - 2; cx <= FloorDiv(left + Side, step) + 2; cx++)
            {
                var fate = BlightNoise.Hash(cx, cy, spot.Seed + 3);
                if (fate < 0.34f)
                    continue;

                var ux = (cx + 0.15f + BlightNoise.Hash(cx, cy, spot.Seed + 4) * 0.7f) * step;
                var uy = (cy + 0.15f + BlightNoise.Hash(cx, cy, spot.Seed + 5) * 0.7f) * step;
                var field = spot.Field(ux - spot.X * 32, uy - spot.Y * 32);
                if (field < 0.12f)
                    continue;

                Melt(new Vector2(ux - left, uy - top), (6f + fate * fate * 13f) * Math.Clamp(field * 1.25f, 0f, 1f));
            }
        }
    }

    private void Melt(Vector2 at, float radius)
    {
        var size = radius * radius;
        for (var y = Math.Max(0, (int) (at.Y - radius)); y <= Math.Min(Side - 1, (int) (at.Y + radius) + 1); y++)
        {
            for (var x = Math.Max(0, (int) (at.X - radius)); x <= Math.Min(Side - 1, (int) (at.X + radius) + 1); x++)
            {
                var way = new Vector2(x, y) - at;
                var part = 1f - way.LengthSquared() / size;
                if (part <= 0f)
                    continue;

                var index = y * Side + x;
                _sum[index] += part * part;
                _slope[index] -= way * (4f * part / size);
            }
        }
    }

    private Vector4 PaintLeech(BlightSpot spot, int x, int y, int index, int frame)
    {
        var distance = _near[index];
        if (distance > 1.6f)
        {
            var gx = spot.X * 32 + x;
            var gy = spot.Y * 32 + y;
            return spot.Field(x, y) > 0.3f && MathF.Abs(BlightNoise.Value(gx / 7f, gy / 7f, spot.Seed + 5) - 0.5f) < 0.035f
                ? new Vector4(44f, 26f, 26f, 0.7f)
                : Vector4.Zero;
        }

        if (distance > 0.2f)
            return new Vector4(16f, 10f, 10f, 0.55f);

        var blob = _blobs[index];
        var way = Way(index, blob);
        var dome = MathF.Sqrt(MathF.Max(0f, 1f - way.LengthSquared()));
        if (way is { X: < -0.25f, Y: < -0.3f } && dome > 0.62f)
            return new Vector4(224f, 196f, 160f, 0.75f);

        var gulp = 0.7f + 0.275f * MathF.Sin(frame * 1.05f + blob.Fate * MathF.Tau);
        var core = Math.Clamp(dome * 1.5f - 0.55f, 0f, 1f) * gulp * Math.Clamp(spot.Growth * 1.3f, 0f, 1f);
        var light = 0.55f + dome * 0.5f - (way.X + way.Y) * 0.16f;
        return new Vector4(MathHelper.Lerp(62f, 226f, core) * light, MathHelper.Lerp(34f, 142f, core) * light, MathHelper.Lerp(34f, 52f, core) * light, 0.93f);
    }

    private Vector4 PaintSwap(int x, int y, int index, int seed, int frame)
    {
        var edge = _sum[index] - 0.3f;
        if (edge < -0.07f)
            return Vector4.Zero;

        if (edge < 0f)
            return new Vector4(18f, 20f, 24f, 0.62f);

        var slope = _slope[index];
        var steep = slope.Length();
        var rise = Math.Clamp(steep * 5.5f, 0f, 1f);
        var light = steep > 0.0001f ? (slope.X * 0.5f + slope.Y * 0.86f) / steep * rise : 0f;
        light += (BlightNoise.Value(x / 26f + frame * 0.07f, y / 15f, seed + 6) - 0.5f) * 0.7f * (1f - rise * 0.6f);
        var tone = light switch
        {
            > 0.62f => 246f,
            > 0.3f => MathHelper.Lerp(170f, 214f, (light - 0.3f) / 0.32f),
            > -0.05f => MathHelper.Lerp(112f, 150f, (light + 0.05f) / 0.35f),
            > -0.45f => MathHelper.Lerp(58f, 104f, (light + 0.45f) / 0.4f),
            _ => 78f,
        };
        if (edge < 0.05f)
            tone *= 0.62f;

        return new Vector4(tone * 0.97f, tone, tone * 1.04f, 0.97f);
    }

    private Vector4 PaintIron(int index)
    {
        if (_near[index] > 0.9f)
            return Vector4.Zero;

        var blob = _blobs[index];
        var way = Way(index, blob);
        var far = way.Length();
        if (far < 0.2f && blob.Radius > 2f)
            return new Vector4(196f, 204f, 214f, 0.98f);

        var light = MathF.Cos(MathF.Atan2(way.Y, way.X) + 2.35f);
        var tone = light > 0.55f && far < 0.8f ? MathHelper.Lerp(150f, 60f, far) : light > 0.1f ? 44f : 16f;
        return new Vector4(tone * 0.95f, tone * 0.98f, tone * 1.06f, 0.97f);
    }

    private Vector4 PaintBrood(BlightSpot spot, int x, int y, int index, int frame)
    {
        var distance = _near[index];
        if (distance > 0.6f)
        {
            var slime = spot.Field(x, y) * 1.05f - BlightNoise.Layered((spot.X * 32 + x) / 9f, (spot.Y * 32 + y) / 9f, spot.Seed + 7) * 0.8f;
            return slime > 0.05f ? new Vector4(58f, 58f, 34f, Math.Clamp(slime * 1.6f, 0f, 1f) * 0.5f) : Vector4.Zero;
        }

        if (distance > -0.5f)
            return new Vector4(66f, 62f, 36f, 0.95f);

        var blob = _blobs[index];
        var way = Way(index, blob);
        var dome = MathF.Sqrt(MathF.Max(0f, 1f - way.LengthSquared()));
        if (way is { X: < -0.2f, Y: < -0.35f } && dome > 0.55f)
            return new Vector4(236f, 232f, 206f, 0.95f);

        var turn = new Vector2(way.X - MathF.Sin(frame * 0.8f + blob.Fate * 20f) * 0.25f, (way.Y - MathF.Cos(frame * 0.7f + blob.Fate * 31f) * 0.2f) * 1.5f);
        var light = 0.72f + dome * 0.34f;
        return turn.Length() < 0.42f
            ? new Vector4(74f * light, 52f * light, 32f * light, 0.95f)
            : new Vector4(186f * light, 178f * light, 128f * light, 0.93f);
    }

    private static Vector2 Way(int index, Blob blob)
    {
        return (new Vector2(index % Side, index / Side) - blob.At) / blob.Radius;
    }

    private static int FloorDiv(int value, int by)
    {
        return (int) MathF.Floor(value / (float) by);
    }
}

public readonly record struct Blob(Vector2 At, float Radius, float Fate);
