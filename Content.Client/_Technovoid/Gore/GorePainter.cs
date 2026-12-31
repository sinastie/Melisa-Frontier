using System.Numerics;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._Technovoid.Gore;
using Robust.Shared.Graphics.RSI;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._Technovoid.Gore;

public sealed class GorePainter
{
    public const byte CutCode = 1;
    public const byte FillCode = 2;
    public const byte OverCode = 128;
    public const byte SolidCode = 255;
    private const int Side = GoreShape.Side;
    private const int Area = GoreShape.Area;
    private const byte CraterBlunt = 15;
    private const byte NeckLine = 235;
    private const byte RawBurn = 12;

    private static readonly Vector3 RimTone = new(66, 9, 12);
    private static readonly Vector3 FleshTone = new(140, 24, 27);
    private static readonly Vector3 WetTone = new(186, 44, 44);
    private static readonly Vector3 HoleTone = new(32, 4, 6);
    private static readonly Vector3 BrainTone = new(204, 128, 128);
    private static readonly Vector3 GutTone = new(190, 98, 92);
    private static readonly Vector3 GutShade = new(132, 52, 54);
    private static readonly Vector3 Bone = new(231, 221, 193);
    private static readonly Vector3 Marrow = new(168, 128, 98);

    public readonly Rgba32[] Paint = new Rgba32[Area];
    public readonly Rgba32[] Tone = new Rgba32[Area];
    public readonly int[] Shift = new int[Area];

    private Vector3 _rim;
    private Vector3 _flesh;
    private Vector3 _wet;
    private Vector3 _hole;
    private Vector3 _brain;
    private Vector3 _gut;
    private Vector3 _gutShade;
    private Vector3 _skin;
    private GoreShape _shape = default!;
    private int _missing;

    public Vector3 Flesh => _flesh;
    public Vector3 Wet => _wet;
    public Vector3 Rim => _rim;
    public Vector3 Bones => Bone;

    public void Begin(GoreShape shape, Vector3 skin, Vector3? blood, int missing = 0)
    {
        _shape = shape;
        _missing = missing;
        _skin = skin;
        _rim = Dye(RimTone, blood);
        _flesh = Dye(FleshTone, blood);
        _wet = Dye(WetTone, blood);
        _hole = Dye(HoleTone, blood);
        _brain = Dye(BrainTone, blood);
        _gut = Dye(GutTone, blood);
        _gutShade = Dye(GutShade, blood);
        for (var i = 0; i < Area; i++)
        {
            Paint[i] = default;
            Tone[i] = new Rgba32(255, 255, 255, 0);
            Shift[i] = 0;
        }
    }

    public void Draw(in WoundMark mark, float soak)
    {
        var part = GoreShape.IndexOf(mark.Part);
        if (part < 0 || !_shape.Has(part))
            return;

        if (mark.Kind == WoundKind.Crater && part == 1 && mark.Power >= CraterBlunt)
        {
            Stump(mark with { Along = NeckLine, Tilt = 0 }, soak);
            return;
        }

        var seen = Place(mark, part, out var x, out var y);
        if (mark.Kind != WoundKind.Break && !seen)
            return;

        switch (mark.Kind)
        {
            case WoundKind.Bruise:
                Bruise(mark, part, x, y);
                break;
            case WoundKind.Burn:
                Burn(mark, part, x, y);
                break;
            case WoundKind.Slash:
                Slash(mark, part, x, y);
                Soak(mark, x, y, 4f * soak);
                break;
            case WoundKind.Hole:
                Hole(mark, part, x, y);
                Soak(mark, x, y, (mark.Power > 30 ? 3.6f : 2.6f) * soak);
                break;
            case WoundKind.Crater:
                var size = part == 0 ? 3.4f : 2.6f;
                Crater(mark, part, x, y, size);
                Soak(mark, x, y, (size + 2.5f) * soak);
                break;
            case WoundKind.Break:
                Break(mark, part, y);
                break;
        }
    }

    public void Stump(in WoundMark mark, float soak)
    {
        var part = GoreShape.IndexOf(mark.Part);
        if (part < 0 || !_shape.Has(part))
            return;

        var (center, middle) = Split(mark, part, false);
        Soak(mark, center.X + middle.X, center.Y + middle.Y, (part is 1 or > 5 ? 5.5f : 4f) * soak);
    }

    public void Chunk(in WoundMark mark)
    {
        var part = GoreShape.IndexOf(mark.Part);
        if (part >= 0 && _shape.Has(part))
            Split(mark, part, true);
    }

    public void Half(in WoundMark mark, float soak)
    {
        for (var i = 0; i < Area; i++)
        {
            if (_shape.Owner[i] > 5)
                Paint[i] = new Rgba32(0, 0, 0, CutCode);
        }

        if (!_shape.Has(0))
            return;

        var (center, middle) = Split(mark, 0, false);
        Soak(mark, center.X + middle.X, center.Y + middle.Y, 5.5f * soak);
    }

    public Rgba32[] Gut(int seed)
    {
        var pixels = new Rgba32[Area];
        var count = 9 + (int) (Hash(1, 2, seed) * 9f);
        var x = 11f;
        var y = 16f;
        var angle = Hash(3, 4, seed) * 1.2f - 0.6f;
        for (var i = 0; i < count; i++)
        {
            angle = Math.Clamp(angle + Hash(i, 5, seed) * 2f - 1f, -1.5f, 1.5f);
            x += MathF.Cos(angle);
            y += MathF.Sin(angle);
            if (x < 1f || y < 1f || x > 30f || y > 29f)
                break;

            var spot = (int) y * Side + (int) x;
            pixels[spot] = Pack(_gut, i % 3 == 0 ? 1.12f : 1f, SolidCode);
            pixels[spot + Side] = Pack(_gutShade, 1f, SolidCode);
        }

        return pixels;
    }

    private (Vector2 Center, Vector2 Middle) Split(in WoundMark mark, int part, bool chunk)
    {
        var half = mark.Kind == WoundKind.Half;
        var clean = mark.Power == 0;
        var force = Math.Clamp((mark.Power - 10f) / 100f, 0f, 1f);
        var ragged = clean ? 0.18f : (1f + force * 1.6f) * (half ? 1.2f : 1f);
        var gap = clean ? 0f : 1f + force * 3f + (half ? 1f : 0f);
        var stick = clean ? 0 : (int) MathF.Round(1f + force * 2f);
        var seed = mark.Seed;
        var turn = mark.Along == 0 ? 0f : mark.Tilt / 100f * (half ? 0.25f : clean ? 0.55f : 0.2f);
        var axis = part == 1 ? new Vector2(0f, -1f) : new Vector2(0f, 1f);
        axis = new Vector2(axis.X * MathF.Cos(turn) - axis.Y * MathF.Sin(turn), axis.X * MathF.Sin(turn) + axis.Y * MathF.Cos(turn));
        var side = new Vector2(-axis.Y, axis.X);
        var top = _shape.Top[part];
        var bottom = _shape.Bottom[part];
        var row = part == 1
            ? bottom - 1
            : Math.Clamp(MathF.Round(top + (bottom - top) * (mark.Along / 255f)), mark.Along == 0 ? top - 1 : top + 1, Math.Max(top + 1, bottom - 1));
        if (half)
            row = Math.Clamp(row, 14, 19);

        var center = new Vector2((_shape.Left[part] + _shape.Right[part]) / 2f, row);
        var sum = 0f;
        var count = 0;
        for (var i = 0; i < Area; i++)
        {
            if (_shape.Owner[i] != part || !_shape.Skin[i])
                continue;

            var offset = new Vector2(i % Side, i / Side) - center;
            if (MathF.Abs(Vector2.Dot(offset, axis)) >= 1.2f)
                continue;

            sum += Vector2.Dot(offset, side);
            count++;
        }

        var middle = count > 0 ? sum / count : 0f;
        var child = GoreShape.ChildOf(part);
        for (var i = 0; i < Area; i++)
        {
            var owner = _shape.Owner[i];
            if (owner != part)
            {
                if (chunk || owner == child && owner >= 0 && !Covered(i, part))
                    Paint[i] = new Rgba32(0, 0, 0, CutCode);

                continue;
            }

            var offset = new Vector2(i % Side, i / Side) - center;
            var along = Vector2.Dot(offset, side);
            var depth = Vector2.Dot(offset, axis) + (Noise(along * 0.8f + 40f, 7f, seed) - 0.5f) * 2f * ragged;
            if (!chunk)
            {
                if (depth > 0f)
                {
                    if (!Covered(i, part))
                        Paint[i] = new Rgba32(0, 0, 0, CutCode);
                }
                else if (depth > -1.05f && _shape.Skin[i])
                    Face(i, along - middle, half, seed);
                else if (_shape.Skin[i] && Paint[i].A == 0 && !half)
                    Paint[i] = Pack(_skin, Open(i) > 0 ? 0.8f : 0.94f + Hash(i, 3, 7) * 0.06f, FillCode);

                continue;
            }

            if (depth <= gap)
                Paint[i] = new Rgba32(0, 0, 0, CutCode);
            else if (depth < gap + 1.05f && _shape.Skin[i])
                Face(i, along - middle, false, seed);
        }

        for (var step = -2; step <= stick && stick > 0 && !chunk; step++)
        {
            var spot = center + side * middle + axis * step;
            var x = (int) MathF.Round(spot.X);
            var y = (int) MathF.Round(spot.Y);
            if (x >= 0 && y >= 0 && x < Side && y < Side && (step > 0 || Paint[y * Side + x].A == CutCode))
                Paint[y * Side + x] = Pack(step == stick ? Marrow : Bone, 1f, SolidCode);
        }

        return (center, side * middle);
    }

    private void Face(int index, float offset, bool wide, int seed)
    {
        var core = MathF.Abs(offset) <= (wide ? 1.3f : 0.6f);
        var tone = core ? Bone : Open(index) > 1 ? _rim : Hash(index, 11, seed) < 0.3f ? _wet : _flesh;
        Paint[index] = Pack(tone, core ? Range(index, 12, seed, 0.9f, 1f) : Range(index, 12, seed, 0.85f, 1.1f), SolidCode);
    }

    private bool Covered(int index, int part)
    {
        return (_shape.Cover[index] & ~_missing & ~(1 << part)) != 0;
    }

    private int Open(int index)
    {
        var x = index % Side;
        var y = index / Side;
        var owner = _shape.Owner[index];
        var open = 0;
        for (var i = 0; i < 4; i++)
        {
            var u = x + (i == 0 ? 1 : i == 1 ? -1 : 0);
            var v = y + (i == 2 ? 1 : i == 3 ? -1 : 0);
            if (u < 0 || v < 0 || u >= Side || v >= Side || !_shape.Skin[v * Side + u] || _shape.Owner[v * Side + u] != owner)
                open++;
        }

        return open;
    }

    private bool Place(in WoundMark mark, int part, out int x, out int y)
    {
        var turn = mark.Turn / 256f * MathF.Tau + _shape.Direction switch
        {
            RsiDirection.North => MathF.PI,
            RsiDirection.East => MathF.PI / 2f,
            RsiDirection.West => -MathF.PI / 2f,
            _ => 0f,
        };
        var half = (_shape.Right[part] - _shape.Left[part]) / 2f;
        x = (int) MathF.Round((_shape.Left[part] + _shape.Right[part]) / 2f + MathF.Sin(turn) * half * 0.8f);
        y = (int) MathF.Round(_shape.Top[part] + (_shape.Bottom[part] - _shape.Top[part]) * (mark.Along / 255f));
        return MathF.Cos(turn) > -0.1f;
    }

    private bool Owned(int x, int y, int part)
    {
        return x >= 0 && y >= 0 && x < Side && y < Side && _shape.Owner[y * Side + x] == part;
    }

    private void Hole(in WoundMark mark, int part, int x, int y)
    {
        var radius = Math.Clamp(0.6f + mark.Power * 0.028f, 0.8f, 2.2f);
        for (var v = -2; v <= 2; v++)
        {
            for (var u = -2; u <= 2; u++)
            {
                var distance = MathF.Sqrt(u * u + v * v);
                if (distance > radius || !Owned(x + u, y + v, part))
                    continue;

                var deep = distance < radius * 0.5f;
                Paint[(y + v) * Side + x + u] = Pack(deep ? _hole : _flesh, deep ? 1f : Range(u, v, mark.Seed, 0.75f, 1f), OverCode);
            }
        }
    }

    private void Slash(in WoundMark mark, int part, int x, int y)
    {
        var length = Math.Clamp(1.5f + mark.Power / 14f, 2f, 5f);
        var angle = mark.Tilt / 100f * 1.2f;
        for (var step = -length; step <= length; step += 0.5f)
        {
            var u = (int) MathF.Round(x + MathF.Cos(angle) * step);
            var v = (int) MathF.Round(y + MathF.Sin(angle) * step);
            if (!Owned(u, v, part) && (part == 1 || !Owned(u, v, 0) && !Owned(u, v, GoreShape.ChildOf(part))))
                continue;

            var near = MathF.Abs(step);
            var tone = near >= length * 0.6f ? _rim : length > 4f && Hash(u, v, mark.Seed) < 0.35f ? Bone : _wet;
            Paint[v * Side + u] = Pack(tone, 1f, OverCode);
            if (near < length * 0.75f && Owned(u, v + 1, part))
                Paint[(v + 1) * Side + u] = Pack(_rim, 1f, OverCode);
        }
    }

    private void Bruise(in WoundMark mark, int part, int x, int y)
    {
        for (var v = -3; v <= 3; v++)
        {
            for (var u = -3; u <= 3; u++)
            {
                if (!Owned(x + u, y + v, part) || MathF.Sqrt(u * u + v * v) + Hash(u, v, mark.Seed) > 3f)
                    continue;

                var power = Range(u, v, mark.Seed + 1, 0.45f, 0.85f);
                Stain((y + v) * Side + x + u, 1f - 0.3f * power, 1f - 0.62f * power, 1f - 0.5f * power);
            }
        }
    }

    private void Burn(in WoundMark mark, int part, int x, int y)
    {
        var radius = Math.Clamp(2.5f + mark.Power / 14f, 3f, 9f);
        var raw = mark.Power < RawBurn ? 0f : Math.Clamp(0.7f + mark.Power / 40f, 1f, 2.4f);
        for (var i = 0; i < Area; i++)
        {
            if (_shape.Owner[i] < 0)
                continue;

            var u = i % Side;
            var v = i / Side;
            var distance = MathF.Sqrt((u - x) * (u - x) + (v - y) * (v - y));
            if (_shape.Owner[i] == part && distance + Hash(u, v, mark.Seed) * 0.8f <= raw)
                Paint[i] = Pack(Hash(u, v, mark.Seed + 1) < 0.4f ? _wet : _flesh, Range(u, v, mark.Seed + 2, 0.7f, 0.95f), OverCode);

            var near = 1f - distance / radius;
            var power = Noise(u * 0.5f, v * 0.5f, mark.Seed) * 0.8f + near * 0.6f;
            if (near <= 0f || power <= 0.35f)
                continue;

            var dark = 1f - MathF.Min(0.75f, (power - 0.35f) * 2.4f);
            Stain(i, dark, dark, dark);
        }
    }

    private void Crater(in WoundMark mark, int part, int x, int y, float radius)
    {
        var seed = mark.Seed;
        for (var i = 0; i < Area; i++)
        {
            if (_shape.Owner[i] != part)
                continue;

            var u = i % Side;
            var v = i / Side;
            var distance = MathF.Sqrt((u - x) * (u - x) + (v - y) * (v - y)) + (Noise(u * 0.7f, v * 0.7f, seed) - 0.5f) * 2.4f;
            if (distance > radius + 1.1f)
                continue;

            if (part == 0)
            {
                var rib = v % 2 == 1;
                Paint[i] = distance < radius - 0.8f
                    ? Pack(rib && Hash(u >> 1, v, seed) < 0.72f ? Bone : _hole, rib ? Range(u, v, seed, 0.75f, 0.95f) : 1f, OverCode)
                    : Pack(distance < radius ? _wet : _rim, Range(u, v, seed, 0.9f, 1.1f), OverCode);
                continue;
            }

            Paint[i] = distance < radius
                ? new Rgba32(0, 0, 0, CutCode)
                : Pack(Hash(u, v, seed) < 0.45f ? Bone : Hash(u, v, seed + 1) < 0.5f ? _brain : _flesh, Range(u, v, seed + 2, 0.9f, 1.08f), OverCode);
        }
    }

    private void Break(in WoundMark mark, int part, int y)
    {
        var child = GoreShape.ChildOf(part);
        var side = mark.Tilt < 0 ? -1 : 1;
        for (var i = 0; i < Area; i++)
        {
            var u = i % Side;
            var v = i / Side;
            var own = _shape.Owner[i] == part || child >= 0 && _shape.Owner[i] == child;
            if (v == y && own)
                Paint[i] = Pack(_rim, 1f, OverCode);

            if (v <= y)
                continue;

            var shift = Math.Min(4, 1 + ((v - y) >> 1)) * side;
            if (Owned(u - shift, v, part) || child >= 0 && Owned(u - shift, v, child))
                Shift[i] = shift;
            else if (own)
                Paint[i] = new Rgba32(0, 0, 0, CutCode);
        }
    }

    private void Soak(in WoundMark mark, float x, float y, float radius)
    {
        if (radius <= 0.5f)
            return;

        for (var v = Math.Max(0, (int) (y - radius - 2f)); v < Math.Min(Side, y + radius + 3f); v++)
        {
            for (var u = Math.Max(0, (int) (x - radius - 2f)); u < Math.Min(Side, x + radius + 3f); u++)
            {
                var fall = (v - y) * (v > y ? 0.7f : 1.1f);
                var distance = MathF.Sqrt((u - x) * (u - x) + fall * fall) + Noise(u * 0.6f, v * 0.6f, mark.Seed) * 2.2f;
                if (distance > radius)
                    continue;

                ref var tone = ref Tone[v * Side + u];
                tone.A = Math.Max(tone.A, distance > radius - 1f ? (byte) 128 : (byte) 204);
            }
        }
    }

    private void Stain(int index, float red, float green, float blue)
    {
        ref var tone = ref Tone[index];
        tone.R = (byte) (tone.R * red);
        tone.G = (byte) (tone.G * green);
        tone.B = (byte) (tone.B * blue);
    }

    public static Rgba32 Pack(Vector3 tone, float light, byte code)
    {
        return new Rgba32(Level(tone.X * light), Level(tone.Y * light), Level(tone.Z * light), code);
    }

    private static byte Level(float value)
    {
        return (byte) Math.Clamp(value, 0f, 255f);
    }

    private static Vector3 Dye(Vector3 tone, Vector3? blood)
    {
        if (blood is not { } dye)
            return tone;

        var most = MathF.Max(1f, MathF.Max(dye.X, MathF.Max(dye.Y, dye.Z)));
        return Vector3.Lerp(tone, dye / most * MathF.Max(tone.X, MathF.Max(tone.Y, tone.Z)), 0.75f);
    }

    private static float Range(int x, int y, int seed, float min, float max)
    {
        return min + Hash(x, y, seed) * (max - min);
    }

    public static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            var value = x * 374761393 ^ y * 668265263 ^ seed * 1274126177;
            value = (value ^ (int) ((uint) value >> 13)) * 1274126177;
            return ((uint) value ^ ((uint) value >> 16)) / 4294967296f;
        }
    }

    private static float Noise(float x, float y, int seed)
    {
        var i = (int) MathF.Floor(x);
        var j = (int) MathF.Floor(y);
        var u = x - i;
        var v = y - j;
        u = u * u * (3f - 2f * u);
        v = v * v * (3f - 2f * v);
        return (Hash(i, j, seed) * (1f - u) + Hash(i + 1, j, seed) * u) * (1f - v)
            + (Hash(i, j + 1, seed) * (1f - u) + Hash(i + 1, j + 1, seed) * u) * v;
    }
}
