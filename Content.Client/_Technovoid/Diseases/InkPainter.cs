using System.Numerics;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._Technovoid.Diseases;

public sealed class InkPainter
{
    public const int Side = 192;
    private const int Tile = 64;

    private static readonly Vector3[] Ink =
    [
        Vector3.Zero,
        BlightPainter.Hex(0x1A1E22),
        BlightPainter.Hex(0x0F1215),
        BlightPainter.Hex(0x07090B),
        BlightPainter.Hex(0x0B0D0F),
        BlightPainter.Hex(0x171B1F),
        BlightPainter.Hex(0x242A2F),
        BlightPainter.Hex(0x322E2F),
        BlightPainter.Hex(0x66737B),
    ];

    private static readonly Vector3 Char = BlightPainter.Hex(0x4A3524);
    private static readonly Vector3 Ember = BlightPainter.Hex(0xB4552A);
    private static readonly Vector3 Flame = BlightPainter.Hex(0xE39A4A);
    private static readonly Vector3 Spark = BlightPainter.Hex(0xF3D08A);
    private static readonly Vector3 Stain = new(15f, 18f, 22f);

    private readonly byte[] _marks = new byte[Side * Side];
    private readonly Rgba32[] _pixels = new Rgba32[Side * Side];
    private readonly List<Vector2> _path = new();
    private readonly List<Vector2> _line = new();
    private readonly List<Vector2> _next = new();
    private Vector2 _corner;

    public Rgba32[] Paint(BlightSpot spot, int frame)
    {
        Array.Clear(_marks);
        _corner = new Vector2((spot.X - 1) * Tile, (spot.Y - 1) * Tile);
        Grow(spot);
        for (var y = 0; y < Side; y++)
        {
            for (var x = 0; x < Side; x++)
                _pixels[y * Side + x] = Shade(spot, x, y, frame);
        }

        return _pixels;
    }

    private static int Id(int x, int y)
    {
        return x * 92821 + y * 68917;
    }

    private static Vector2 Node(int x, int y, bool origin)
    {
        if (origin)
            return new Vector2(x * Tile + 32, y * Tile + 34);

        var id = Id(x, y);
        return new Vector2(
            x * Tile + 32 + (BlightNoise.Hash(id, 1, 50) - 0.5f) * 34f,
            y * Tile + 32 + (BlightNoise.Hash(id, 2, 50) - 0.5f) * 34f);
    }

    private static Vector2 Gate(int x, int y, Vector2i side, int strand)
    {
        var ax = Math.Min(x, x + side.X);
        var ay = Math.Min(y, y + side.Y);
        var a = Id(ax, ay);
        var b = Id(Math.Max(x, x + side.X), Math.Max(y, y + side.Y));
        var shift = (BlightNoise.Hash(a, b, 51) - 0.5f) * 34f + (BlightNoise.Hash(a, b, 510 + strand) - 0.5f) * 17f;
        return side.Y == 0
            ? new Vector2((ax + 1) * Tile, ay * Tile + 32 + shift)
            : new Vector2(ax * Tile + 32 + shift, (ay + 1) * Tile);
    }

    private void Grow(BlightSpot spot)
    {
        var id = Id(spot.X, spot.Y);
        var growth = spot.Growth;
        var node = Node(spot.X, spot.Y, spot.Origin);
        _path.Clear();
        var rooted = spot.Parent != Vector2i.Zero;
        if (rooted)
        {
            var px = spot.X + spot.Parent.X;
            var py = spot.Y + spot.Parent.Y;
            var parentId = Id(px, py);
            var parent = Node(px, py, false);
            for (var i = 0; i < spot.Strands; i++)
            {
                var gate = Gate(spot.X, spot.Y, spot.Parent, i);
                var from = parent + new Vector2(BlightNoise.Hash(parentId, i, 52) - 0.5f, BlightNoise.Hash(parentId, i, 53) - 0.5f) * 6f;
                var to = node + new Vector2(BlightNoise.Hash(id, i, 52) - 0.5f, BlightNoise.Hash(id, i, 53) - 0.5f) * 6f;
                var grown = Math.Clamp(growth * 1.8f - i * 0.18f, 0f, 1f);
                var seed = id + i * 7 + spot.Seed;
                Crack(from, gate, 7f, seed, Math.Clamp(grown * 2f, 0f, 1f));
                if (grown > 0.5f)
                    Crack(gate, to, 7f, seed + 3, Math.Clamp(grown * 2f - 1f, 0f, 1f));
            }
        }

        if (_path.Count < 2)
        {
            _path.Add(node);
            _path.Add(node);
        }

        var hairs = (spot.Origin ? 13 : 6) + (int) (BlightNoise.Hash(id, 4, 56) * 4f) + Math.Min(5, spot.Age);
        for (var i = 0; i < hairs; i++)
        {
            var grown = Math.Clamp(growth * 2f - 0.6f - i * 0.09f, 0f, 1f);
            if (grown <= 0f)
                continue;

            var at = _path[(int) ((_path.Count - 1) * (rooted ? 0.25f + BlightNoise.Hash(id, i, 57) * 0.75f : 1f))];
            var angle = spot.Origin
                ? i / (float) hairs * MathF.Tau + BlightNoise.Hash(id, i, 58) * 0.6f
                : BlightNoise.Hash(id, i, 58) * MathF.Tau;
            var length = (spot.Origin ? 26f : 15f) + BlightNoise.Hash(id, i, 59) * 30f;
            Hair(at, angle, length, i % 3 == 0 ? 2 : 1, id * 97 + i * 11 + spot.Seed, grown);
        }

        if (spot.Origin || _path.Count < 3)
            return;

        var scabs = Math.Min(9, 1 + (int) (BlightNoise.Hash(id, 5, 56) * 2f) + spot.Age);
        for (var i = 0; i < scabs; i++)
        {
            var grown = Math.Clamp(spot.Age * 1.05f + growth - 0.5f - i * 0.3f, 0f, 1f);
            if (grown <= 0f)
                continue;

            var index = (int) ((_path.Count - 3) * BlightNoise.Hash(id, i, 60));
            var a = _path[index];
            var b = _path[index + 2];
            var middle = new Vector2(
                MathF.Round(a.X + (BlightNoise.Hash(id, i, 61) - 0.5f) * 7f),
                MathF.Round(a.Y + (BlightNoise.Hash(id, i, 62) - 0.5f) * 7f));
            Scab(middle, MathF.Atan2(b.Y - a.Y, b.X - a.X), (5f + BlightNoise.Hash(id, i, 63) * 9f) * grown, (2f + BlightNoise.Hash(id, i, 64) * 3.4f) * grown, id * 3 + i + 900);
        }
    }

    private void Crack(Vector2 from, Vector2 to, float amplitude, int seed, float grown)
    {
        _line.Clear();
        _line.Add(from);
        _line.Add(to);
        for (var level = 0; level < 4; level++)
        {
            _next.Clear();
            for (var i = 0; i < _line.Count - 1; i++)
            {
                var a = _line[i];
                var b = _line[i + 1];
                var delta = b - a;
                var length = MathF.Max(delta.Length(), 0.001f);
                var shift = (BlightNoise.Hash(i, level, seed) - 0.5f) * 2f * amplitude;
                _next.Add(a);
                _next.Add((a + b) / 2f + new Vector2(-delta.Y, delta.X) / length * shift);
            }

            _next.Add(_line[^1]);
            _line.Clear();
            _line.AddRange(_next);
            amplitude *= 0.56f;
        }

        var count = (int) ((_line.Count - 1) * grown);
        for (var i = 0; i < count; i++)
            Line(_line[i], _line[i + 1], 3);

        for (var i = 0; i <= count; i++)
            _path.Add(_line[i]);
    }

    private void Hair(Vector2 at, float angle, float length, int depth, int seed, float grown)
    {
        var limit = length * grown;
        var walked = 0f;
        var bend = angle;
        for (var i = 0; walked < limit && i < 64; i++)
        {
            var step = 2f + BlightNoise.Hash(i, 1, seed) * 3.5f;
            var next = at + new Vector2(MathF.Cos(bend), MathF.Sin(bend)) * step;
            Line(at, next, depth > 1 ? 3 : depth > 0 ? 2 : 1);
            at = next;
            walked += step;
            bend = angle + (BlightNoise.Hash(i, 2, seed) - 0.5f) * 1.5f;
            angle += (BlightNoise.Hash(i, 3, seed) - 0.5f) * 0.34f;
            if (depth > 0 && BlightNoise.Hash(i, 4, seed) < 0.44f)
            {
                var side = BlightNoise.Hash(i, 5, seed) < 0.5f ? 1f : -1f;
                Hair(at, bend + side * (0.45f + BlightNoise.Hash(i, 6, seed) * 0.75f),
                    (length - walked) * (0.45f + BlightNoise.Hash(i, 7, seed) * 0.4f), depth - 1, seed * 7 + i * 13 + 1,
                    Math.Clamp((limit - walked) / MathF.Max(4f, length - walked) * 1.2f, 0f, 1f));
            }
            else if (BlightNoise.Hash(i, 8, seed) < 0.22f)
            {
                var thorn = bend + (BlightNoise.Hash(i, 9, seed) < 0.5f ? 1.4f : -1.4f);
                Mark(at.X + MathF.Cos(thorn) * 1.2f, at.Y + MathF.Sin(thorn) * 1.2f, 1);
            }
        }
    }

    private void Scab(Vector2 at, float angle, float length, float width, int seed)
    {
        const float size = 3.6f;
        if (length < 1f || width < 0.6f)
            return;

        var cos = MathF.Cos(angle);
        var sin = MathF.Sin(angle);
        var reach = (int) length + 3;
        for (var v = -reach; v <= reach; v++)
        {
            for (var u = -reach; u <= reach; u++)
            {
                if (!On(u, v))
                    continue;

                var x = at.X + u;
                var y = at.Y + v;
                var first = 99f;
                var second = 99f;
                var cell = 0f;
                for (var j = -1; j < 2; j++)
                {
                    for (var i = -1; i < 2; i++)
                    {
                        var cx = (int) MathF.Floor(x / size) + i;
                        var cy = (int) MathF.Floor(y / size) + j;
                        var dx = x - (cx + BlightNoise.Hash(cx, cy, seed)) * size;
                        var dy = y - (cy + BlightNoise.Hash(cx, cy, seed + 1)) * size;
                        var distance = MathF.Sqrt(dx * dx + dy * dy);
                        if (distance < first)
                        {
                            second = first;
                            first = distance;
                            cell = BlightNoise.Hash(cx, cy, seed + 2);
                        }
                        else if (distance < second)
                        {
                            second = distance;
                        }
                    }
                }

                if (second - first < 0.75f || cell > 0.86f)
                    continue;

                Mark(x, y, !On(u - 1, v - 1) && cell > 0.3f ? 8 : !On(u + 1, v + 1) ? 4 : cell > 0.62f ? 7 : cell > 0.3f ? 6 : 5);
            }
        }

        return;

        bool On(int u, int v)
        {
            var s = (u * cos + v * sin) / length;
            var t = (-u * sin + v * cos) / width;
            return s * s + t * t + (BlightNoise.Value((at.X + u) / 2.6f, (at.Y + v) / 2.6f, seed) - 0.5f) * 1.5f < 0.82f;
        }
    }

    private void Line(Vector2 from, Vector2 to, int tone)
    {
        var steps = Math.Max(1, (int) MathF.Ceiling(MathF.Max(MathF.Abs(to.X - from.X), MathF.Abs(to.Y - from.Y))));
        for (var i = 0; i <= steps; i++)
        {
            var spot = Vector2.Lerp(from, to, i / (float) steps);
            Mark(spot.X, spot.Y, tone);
        }
    }

    private void Mark(float x, float y, int tone)
    {
        var px = (int) MathF.Floor(x - _corner.X);
        var py = (int) MathF.Floor(y - _corner.Y);
        if (px < 0 || py < 0 || px >= Side || py >= Side)
            return;

        ref var mark = ref _marks[py * Side + px];
        if (mark < tone)
            mark = (byte) tone;
    }

    private Rgba32 Shade(BlightSpot spot, int x, int y, int frame)
    {
        var mark = _marks[y * Side + x];
        var gx = _corner.X + x;
        var gy = _corner.Y + y;
        if (mark == 0)
        {
            if (x > 0 && y > 0 && _marks[(y - 1) * Side + x - 1] > 2 && spot.Dry < 0.4f)
                return new Rgba32(0, 0, 0, 70);

            var dx = (x + 0.5f) / Tile - 1.5f;
            var dy = (y + 0.5f) / Tile - 1.5f;
            var near = 1f - MathF.Sqrt(dx * dx + dy * dy) / 1.1f;
            if (near <= 0f)
                return default;

            var soak = spot.Growth * near * 1.1f - BlightNoise.Layered(gx / 20f, gy / 20f, spot.Seed + 20) - spot.Dry * 0.5f;
            return soak <= 0f ? default : Tone(Stain, Math.Clamp(soak * 3.4f, 0f, 1f) * 0.36f);
        }

        if (spot.Dry > 0f && BlightNoise.Value(gx / 4f, gy / 4f, spot.Seed + 90) < spot.Dry * 1.02f - 0.02f)
            return default;

        var color = Ink[mark];
        var alpha = mark switch
        {
            1 => 0.8f,
            2 => 0.92f,
            _ => 1f,
        };
        if (spot.Dry > 0f)
        {
            var light = (color.X + color.Y + color.Z) / 3f;
            color = Vector3.Lerp(color, new Vector3(light * 1.2f + 34f, light + 27f, light * 0.8f + 20f), Math.Clamp(spot.Dry * 2.2f, 0f, 1f));
        }

        if (!spot.Burning)
            return Tone(color, alpha);

        var heat = BlightNoise.Value(gx / 6f, gy / 6f - frame * 0.9f, spot.Seed + 91) + 0.35f;
        color = heat > 1.12f ? Char : heat > 0.95f ? Ember : heat > 0.8f ? Flame : heat > 0.72f ? Spark : color;
        return Tone(color, 1f);
    }

    private static Rgba32 Tone(Vector3 color, float alpha)
    {
        return new Rgba32((byte) Math.Clamp(color.X, 0f, 255f), (byte) Math.Clamp(color.Y, 0f, 255f), (byte) Math.Clamp(color.Z, 0f, 255f), (byte) (alpha * 255f));
    }
}
