using System.Numerics;
using Content.Shared._Technovoid.Breach;
using Robust.Client.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._Technovoid.Breach;

public readonly record struct BreachPlace(Vector2i Tile, bool Left, bool Right, bool Up, bool Down);

public sealed class BreachBaker : BreachCanvas
{
    public const float Cooling = 4f;
    private const int Margin = 8;
    private const int Wide = Side + Margin * 2;
    private const float LightX = -0.55f;
    private const float LightY = -0.83f;
    private const int Girder = 0;
    private const int Grille = 2;
    private const int Pipe = 3;
    private const int Disposal = 4;
    private const int Cable = 5;
    private static readonly Vector3 Sheet = new(88f, 95f, 100f);
    private static readonly Vector3 Dark = new(46f, 51f, 55f);
    private static readonly Vector3 Rust = new(78f, 56f, 42f);
    private static readonly Vector3 Soot = new(12f, 11f, 11f);
    private static readonly Vector3 Glint = new(186f, 194f, 199f);
    private static readonly Vector3 Depth = new(5f, 5f, 6f);
    private static readonly Vector3 Backing = new(12f, 14f, 16f);
    private static readonly Vector3[] PipeTints =
    [
        new(0.561f, 0.706f, 0.839f),
        new(0.816f, 0.541f, 0.471f),
        new(0.612f, 0.780f, 0.651f),
        new(0.788f, 0.804f, 0.816f),
    ];

    public readonly Rgba32[] Heat = new Rgba32[Side * Side];
    private readonly Vector4[] _sheet;
    private readonly int _sheetWidth;
    private readonly float[] _gap = new float[Wide * Wide];
    private readonly float[] _tear = new float[Wide * Wide];
    private readonly float[] _bump = new float[Wide * Wide];
    private readonly int[] _owner = new int[Wide * Wide];
    private readonly float[] _heat = new float[Side * Side];
    private readonly Vector4[] _behind = new Vector4[Side * Side];
    private readonly Vector4[] _bars = new Vector4[Side * Side];

    public bool HasCut { get; private set; }
    public bool HasHeat { get; private set; }

    public BreachBaker(Image<Rgba32> guts)
    {
        _sheetWidth = guts.Width;
        _sheet = new Vector4[guts.Width * guts.Height];
        var pixels = guts.GetPixelSpan();
        for (var i = 0; i < _sheet.Length; i++)
        {
            var pixel = pixels[i];
            _sheet[i] = new Vector4(pixel.R, pixel.G, pixel.B, pixel.A / 255f);
        }
    }

    public void Bake(List<BreachHole> holes, BreachPlace place, TimeSpan now)
    {
        Clean();
        Array.Clear(_heat);
        HasCut = false;
        HasHeat = false;
        Assemble(place);
        Measure(holes);
        Bend(holes, place);
        for (var y = 0; y < Side; y++)
        {
            for (var x = 0; x < Side; x++)
            {
                var index = (y + Margin) * Wide + x + Margin;
                if (_owner[index] >= 0)
                    Draw(holes[_owner[index]], place, x, y, index, now);
            }
        }

        foreach (var hole in holes)
            Rubble(hole);

        Finish(true);
        for (var i = 0; i < _heat.Length; i++)
            Heat[i] = Glow(_heat[i]);
    }

    private void Measure(List<BreachHole> holes)
    {
        Array.Fill(_gap, BreachShape.Away);
        Array.Fill(_tear, BreachShape.Away);
        Array.Fill(_owner, -1);
        for (var i = 0; i < holes.Count; i++)
        {
            var hole = holes[i];
            var pits = BreachShape.Pits(hole);
            var center = hole.Position * Side;
            for (var y = 0; y < Wide; y++)
            {
                for (var x = 0; x < Wide; x++)
                {
                    var index = y * Wide + x;
                    var offset = new Vector2(x - Margin + 0.5f - Side * 0.5f, Side * 0.5f - (y - Margin + 0.5f)) - center;
                    BreachShape.Measure(hole, pits, offset, out var gap, out var tear);
                    _gap[index] = MathF.Min(_gap[index], gap);
                    if (tear >= _tear[index])
                        continue;

                    _tear[index] = tear;
                    _owner[index] = i;
                }
            }
        }
    }

    private void Bend(List<BreachHole> holes, BreachPlace place)
    {
        Array.Clear(_bump);
        for (var y = 0; y < Wide; y++)
        {
            for (var x = 0; x < Wide; x++)
            {
                var index = y * Wide + x;
                var tear = _tear[index];
                if (tear < -4f || tear > 26f)
                    continue;

                tear = MathF.Max(0f, tear);
                var spot = Spot(place, x - Margin, y - Margin);
                var curl = (Noise(spot.X * 0.075f + 3f, spot.Y * 0.075f + 9f) - 0.36f) * 2.6f;
                var dent = Noise(spot.X * 0.045f, spot.Y * 0.045f + 20f) * 0.8f + 0.2f;
                var near = tear / 5.5f;
                _bump[index] = curl * MathF.Exp(-near * near) * 1.5f
                    - dent * MathF.Exp(-tear / 11f) * 2f * (holes[_owner[index]].Has(BreachFlags.Skin) ? 0.6f : 1f);
            }
        }
    }

    private static Vector2 Spot(BreachPlace place, int x, int y)
    {
        return new Vector2(place.Tile.X * Side + x, y - place.Tile.Y * Side);
    }

    private static float Toward(float[] field, int index, float distance)
    {
        var x = (int) MathF.Round(LightX * distance);
        var y = (int) MathF.Round(LightY * distance);
        return field[index + y * Wide + x];
    }

    private void Draw(in BreachHole hole, BreachPlace place, int x, int y, int index, TimeSpan now)
    {
        var gap = _gap[index];
        var tear = _tear[index];
        var spot = Spot(place, x, y);
        if (gap <= 0f)
        {
            DrawHole(hole, spot, x, y, index, gap, now);
            return;
        }

        var own = y * Side + x;
        if (tear <= 0f)
        {
            var hidden = (Smooth(-1f, 1.2f, Toward(_tear, index, 1.5f))
                + Smooth(-1f, 1.2f, Toward(_tear, index, 3f))
                + Smooth(-1f, 1.2f, Toward(_tear, index, 4.5f))) / 3f;
            var light = (0.62f + 0.38f * Smooth(0f, 3.5f, -tear)) * (1f - 0.55f * hidden) * 1.45f * (gap < 1.4f ? 1.1f : 1f);
            var pixel = _behind[own];
            Paint(x, y, new Vector3(pixel.X, pixel.Y, pixel.Z) * light, 1f);
            if (gap < 12f)
                Warm(hole, own, MathF.Exp(-gap / 3.6f) * 0.7f * Smooth(0.35f, 0.75f, Noise(spot.X * 0.085f + hole.Seed, spot.Y * 0.085f)), now);

            return;
        }

        var thin = hole.Has(BreachFlags.Skin) || hole.Has(BreachFlags.Tiny);
        var reach = thin ? 6f + hole.Radius * 22f : 9f + MathF.Min(16f, hole.Radius * 18f);
        var cloud = Noise(spot.X * 0.055f + hole.Seed, spot.Y * 0.055f) * 0.6f + Noise(spot.X * 0.15f, spot.Y * 0.15f + hole.Seed) * 0.4f;
        var soot = hole.Soot * 0.66f * MathF.Exp(-MathF.Pow(tear / (reach * (0.55f + cloud)), 1.6f));
        if (soot > 0.02f)
            Paint(x, y, Soot, MathF.Min(0.8f, soot));

        var bevel = -((_bump[index + 1] - _bump[index - 1]) * LightX + (_bump[index + Wide] - _bump[index - Wide]) * LightY) * 0.6f
            + MathF.Max(0f, 0.13f * (1f - tear / 2.6f)) * (0.4f + Noise(spot.X * 0.21f + hole.Seed, spot.Y * 0.21f));
        if (bevel > 0.015f)
            Paint(x, y, Glint, MathF.Min(0.34f, bevel * 0.62f));
        else if (bevel < -0.015f)
            Paint(x, y, Vector3.Zero, MathF.Min(0.42f, -bevel * 0.6f));

        if (tear < 14f)
        {
            var warm = MathF.Exp(-tear / 4.6f) * Smooth(0.34f, 0.8f, Noise(spot.X * 0.085f + hole.Seed, spot.Y * 0.085f));
            Warm(hole, own, warm * (hole.Has(BreachFlags.Skin) ? 0.22f : 0.72f), now);
        }
    }

    private void DrawHole(in BreachHole hole, Vector2 spot, int x, int y, int index, float gap, TimeSpan now)
    {
        var own = y * Side + x;
        HasCut = true;
        Cut[own] = new Rgba32(255, 255, 255, 255);
        var hidden = (Smooth(-1.5f, 1.5f, Toward(_gap, index, 2f))
            + Smooth(-1.5f, 1.5f, Toward(_gap, index, 4f))
            + Smooth(-1.5f, 1.5f, Toward(_gap, index, 6f))
            + Smooth(-1.5f, 1.5f, Toward(_gap, index, 8f))) * 0.25f;
        Paint(x, y, Depth, 0.3f + 0.5f * hidden);
        var bar = _bars[own];
        if (bar.W < 0.47f)
            return;

        var offset = new Vector2(x + 0.5f - Side * 0.5f, Side * 0.5f - y - 0.5f) - hole.Position * Side;
        var along = Vector2.Dot(offset, hole.Direction);
        var side = offset.Y * hole.Direction.X - offset.X * hole.Direction.Y < 0f ? 0f : 1f;
        var length = MathF.Min(6.5f, Noise(MathF.Floor(along / 3f) * 0.77f + hole.Seed * 2f, side * 5f) * 11f - 3f);
        if (-gap >= length)
            return;

        Paint(x, y, new Vector3(bar.X, bar.Y, bar.Z) * (1f + 0.25f * gap / 6f), 1f);
        if (length + gap < 1.8f)
            Warm(hole, own, 0.7f * Noise(spot.X * 0.2f, spot.Y * 0.2f), now);
    }

    private void Warm(in BreachHole hole, int own, float heat, TimeSpan now)
    {
        var age = MathF.Max(0f, (float) (now - hole.Time).TotalSeconds);
        heat *= MathF.Exp(-age / Cooling) * (hole.Has(BreachFlags.Hot) ? 1f : 0.6f);
        if (heat < 0.03f)
            return;

        HasHeat = true;
        _heat[own] = MathF.Max(_heat[own], heat);
    }

    private static Rgba32 Glow(float heat)
    {
        if (heat <= 0f)
            return default;

        var low = Vector3.Lerp(new Vector3(140f, 22f, 6f), new Vector3(255f, 96f, 20f), Smooth(0f, 0.45f, heat));
        var color = Vector3.Lerp(low, new Vector3(255f, 206f, 120f), Smooth(0.45f, 0.8f, heat));
        return new Rgba32(Byte(color.X), Byte(color.Y), Byte(color.Z), Byte(MathF.Min(1f, heat * 1.5f) * 255f));
    }

    private static float Pick(int key, int salt)
    {
        return BreachShape.Hash(key * 3.17f + salt * 7.7f, salt * 1.31f + key * 0.7f);
    }

    private void Assemble(BreachPlace place)
    {
        Array.Fill(_behind, new Vector4(Backing, 1f));
        Array.Clear(_bars);
        if (BreachShape.Hash(place.Tile.X * 1.7f, place.Tile.Y * 2.9f) < 0.45f)
            Stamp(_behind, Grille, false, 0, 0.5f, Vector3.One);

        Stamp(_behind, Girder, false, 0, 0.78f, Vector3.One);
        Stamp(_bars, Girder, false, 0, 0.9f, Vector3.One);
        var across = place.Left || place.Right;
        var upright = place.Up || place.Down;
        if (across && !(upright && !(place.Left && place.Right)))
            Lay(place.Tile.Y + 3, true);

        if (upright && !(across && !(place.Up && place.Down)))
            Lay(place.Tile.X + 41, false);
    }

    private void Lay(int key, bool turned)
    {
        var shift = Pick(key, 3) < 0.5f;
        if (Pick(key, 1) < 0.75f)
            Both(Pipe, turned, shift ? -6 : 7, 0.92f, PipeTints[(int) (Pick(key, 2) * 3.99f)]);

        if (Pick(key, 8) < 0.35f)
            Both(Disposal, turned, 0, 0.5f, Vector3.One);

        if (Pick(key, 4) < 0.8f)
            Both(Cable + (int) (Pick(key, 5) * 2.99f), turned, shift ? 6 : -5, 0.85f, Vector3.One);
    }

    private void Both(int part, bool turned, int shift, float light, Vector3 tint)
    {
        Stamp(_behind, part, turned, shift, light, tint);
        Stamp(_bars, part, turned, shift, light, tint);
    }

    private void Stamp(Vector4[] target, int part, bool turned, int shift, float light, Vector3 tint)
    {
        for (var y = 0; y < Side; y++)
        {
            for (var x = 0; x < Side; x++)
            {
                var from = turned ? y - shift : x - shift;
                if (from < 0 || from >= Side)
                    continue;

                var pixel = _sheet[(turned ? Side - 1 - x : y) * _sheetWidth + part * Side + from];
                if (pixel.W <= 0f)
                    continue;

                ref var under = ref target[y * Side + x];
                var color = new Vector3(pixel.X, pixel.Y, pixel.Z) * tint * light;
                var alpha = pixel.W + under.W * (1f - pixel.W);
                var mixed = (color * pixel.W + new Vector3(under.X, under.Y, under.Z) * under.W * (1f - pixel.W)) / alpha;
                under = new Vector4(mixed, alpha);
            }
        }
    }

    private void Rubble(BreachHole hole)
    {
        if (!hole.Cuts || hole.Has(BreachFlags.Tiny))
            return;

        var random = new System.Random((int) (hole.Seed * 7919f) + 3);
        var count = (int) MathF.Round(2f + hole.Radius * 9f);
        var middle = new Vector2(Side * 0.5f + hole.Position.X * Side, Side * 0.5f - hole.Position.Y * Side);
        var way = new Vector2(hole.Direction.X, -hole.Direction.Y);
        for (var i = 0; i < count; i++)
        {
            var across = (random.NextSingle() + random.NextSingle() - 1f) * 0.95f * hole.Radius * Side;
            var along = (random.NextSingle() - 0.4f) * hole.Length * Side * 1.2f;
            var center = middle + way * along + new Vector2(-way.Y, way.X) * across;
            var size = 1.1f + MathF.Pow(random.NextSingle(), 2.2f) * 3.4f;
            var start = random.NextSingle() * 6.3f;
            var points = new Vector2[5 + random.Next(3)];
            for (var k = 0; k < points.Length; k++)
            {
                var angle = start + k / (float) points.Length * MathF.Tau;
                var far = size * (0.8f + random.NextSingle() * 0.35f);
                points[k] = center + new Vector2(MathF.Cos(angle) * far, MathF.Sin(angle) * far * 0.8f);
            }

            var kind = random.NextSingle();
            var tone = kind < 0.2f ? Rust : kind < 0.45f ? Sheet : Dark;
            var shadow = new Vector2[points.Length];
            for (var k = 0; k < points.Length; k++)
                shadow[k] = points[k] + new Vector2(1f, 1.3f);

            Fill(shadow, (x, y) =>
            {
                if (Open(x, y))
                    Paint(x, y, Vector3.Zero, 0.35f);
            });
            Fill(points, (x, y) =>
            {
                if (!Open(x, y))
                    return;

                var light = ((x + 0.5f - center.X) * LightX + (y + 0.5f - center.Y) * LightY) / size;
                Paint(x, y, tone * (0.92f + 0.3f * light), 1f);
            });
        }
    }

    private bool Open(int x, int y)
    {
        return _gap[(y + Margin) * Wide + x + Margin] <= 0f;
    }
}
