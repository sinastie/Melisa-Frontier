using System.Numerics;
using Content.Shared._Technovoid.Diseases;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._Technovoid.Diseases;

public sealed class StrandPainter
{
    public const int Side = 192;
    private const int Tile = 64;
    private const int Bends = 6;

    private static readonly Vector3 Sinew = BlightPainter.Hex(0x5D2B24);
    private static readonly Vector3 SinewDark = BlightPainter.Hex(0x4A211D);
    private static readonly Vector3 SinewShine = BlightPainter.Hex(0xB67463);
    private static readonly Vector3 SinewDull = BlightPainter.Hex(0x9A5B4E);
    private static readonly Vector3 Knot = BlightPainter.Hex(0x3D1B18);
    private static readonly Vector3 Copper = BlightPainter.Hex(0xC98A4B);
    private static readonly Vector3 LampOn = BlightPainter.Hex(0xE8B04C);
    private static readonly Vector3 LampOff = BlightPainter.Hex(0x4B3820);
    private static readonly Vector3[] Coats =
    [
        BlightPainter.Hex(0x8F3526),
        BlightPainter.Hex(0xB08A32),
        BlightPainter.Hex(0x33536F),
        BlightPainter.Hex(0x22262A),
        BlightPainter.Hex(0x4E6B45),
    ];

    private readonly Rgba32[] _pixels = new Rgba32[Side * Side];
    private Vector2 _corner;

    public static bool Paints(StrainLook look)
    {
        return look is StrainLook.Helm or StrainLook.Wires;
    }

    public Rgba32[] Paint(BlightSpot spot, int frame)
    {
        Array.Clear(_pixels);
        _corner = new Vector2((spot.X - 1) * Tile, (spot.Y - 1) * Tile);
        if (spot.Look == StrainLook.Helm)
            PaintHelm(spot, frame);
        else
            PaintWires(spot, frame);

        if (spot.Dry > 0f)
            Fade(spot);

        return _pixels;
    }

    private void PaintHelm(BlightSpot spot, int frame)
    {
        var node = Node(spot.X, spot.Y, 18f);
        var growth = spot.Growth;
        var pull = MathF.Sin(frame * MathF.PI / 2f + spot.X + spot.Y) * 1.6f;
        if (spot.Parent != Vector2i.Zero)
        {
            var from = Node(spot.X + spot.Parent.X, spot.Y + spot.Parent.Y, 18f);
            var grown = Math.Clamp(growth * 1.7f, 0f, 1f);
            var across = spot.Parent.X != 0 ? Vector2.UnitY : Vector2.UnitX;
            var count = 3 + Math.Min(2, spot.Age / 3);
            for (var i = 0; i < count; i++)
            {
                var shift = across * (i - 1.5f) * 6.2f;
                var to = Vector2.Lerp(from, node, grown) + shift + across * pull;
                var width = 5.2f - i * 0.44f;
                var seed = spot.X * 31 + spot.Y * 7 + i + spot.Seed;
                Strand(from + shift, to, width + 1.6f, Vector3.Zero, 0.4f, seed, 3.2f, new Vector2(1f, 2f));
                Strand(from + shift, to, width, i % 2 == 1 ? SinewDark : Sinew, 1f, seed, 3.2f, Vector2.Zero);
                Strand(from + shift, to, MathF.Max(1.2f, width * 0.35f), i % 2 == 1 ? SinewDull : SinewShine, 1f, seed, 3.2f, new Vector2(-width * 0.25f));
            }
        }

        for (var i = 0; i < 3; i++)
        {
            var grown = Math.Clamp(growth * 2f - 0.9f - i * 0.15f, 0f, 1f);
            if (grown <= 0f)
                continue;

            Strand(node, node + Tail(spot, i, 14f, 20f) * grown, 2.2f, SinewDark, 1f, spot.X * 17 + spot.Y * 3 + i, 3f, Vector2.Zero);
        }

        if (growth <= 0.55f)
            return;

        Disc(node, new Vector2(10f, 8f) * growth, Knot, 1f);
        Disc(node - new Vector2(2f, 1.5f), new Vector2(7f, 5f) * growth, Sinew, 1f);
        Disc(node - new Vector2(3.5f, 2.5f), new Vector2(2.2f, 1.4f), SinewShine, 1f);
    }

    private void PaintWires(BlightSpot spot, int frame)
    {
        var node = new Vector2(spot.X * Tile + 32, spot.Y * Tile + 32);
        var growth = spot.Growth;
        if (spot.Parent != Vector2i.Zero)
        {
            var from = node + new Vector2(spot.Parent.X, spot.Parent.Y) * Tile;
            var to = Vector2.Lerp(from, node, Math.Clamp(growth * 1.7f, 0f, 1f));
            var across = spot.Parent.X != 0 ? Vector2.UnitY : Vector2.UnitX;
            var count = Math.Min(5, 3 + spot.Age / 3);
            for (var i = 0; i < count; i++)
            {
                var shift = across * ((i - 2) * 4.8f + (BlightNoise.Hash(spot.X, spot.Y, i) - 0.5f) * 2f);
                var seed = i + spot.X * 5 + spot.Y;
                Strand(from + shift, to + shift, 3.2f, Vector3.Zero, 0.5f, seed, 2f, new Vector2(2f, 4f));
                Strand(from + shift, to + shift, 3f, Coats[i], 1f, seed, 2f, Vector2.Zero);
                Strand(from + shift, to + shift, 1f, Coats[i] * 1.5f, 0.7f, seed, 2f, new Vector2(-0.8f));
            }
        }

        for (var i = 0; i < 2; i++)
        {
            var grown = Math.Clamp(growth * 2f - 0.9f, 0f, 1f);
            if (grown <= 0f || BlightNoise.Hash(spot.X, spot.Y, i + 7) < 0.35f)
                continue;

            var end = node + Tail(spot, i, 16f, 16f) * grown;
            Strand(node, end, 2.4f, Coats[(Math.Abs(spot.X) + i) % Coats.Length], 1f, spot.X * 17 + spot.Y * 3 + i, 5f, Vector2.Zero);
            Disc(end, new Vector2(1.8f), Copper, 1f);
        }

        if (!Blinks(spot))
            return;

        var lit = BlightNoise.Hash(spot.X, spot.Y, frame + spot.Seed) > 0.5f;
        if (lit)
            Disc(node, new Vector2(13f), LampOn, 0.16f);

        Disc(node, new Vector2(3f), lit ? LampOn : LampOff, 1f);
    }

    public static bool Blinks(BlightSpot spot)
    {
        return spot.Look == StrainLook.Wires && spot.Growth > 0.8f && BlightNoise.Hash(spot.X, spot.Y, 90) > 0.55f;
    }

    private static Vector2 Node(int x, int y, float spread)
    {
        return new Vector2(
            x * Tile + 32 + (BlightNoise.Hash(x, y, 50) - 0.5f) * spread,
            y * Tile + 32 + (BlightNoise.Hash(y, x, 51) - 0.5f) * spread);
    }

    private static Vector2 Tail(BlightSpot spot, int i, float least, float more)
    {
        var angle = BlightNoise.Hash(spot.X * 9 + spot.Y, i, 58) * MathF.Tau;
        return new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (least + BlightNoise.Hash(spot.X, spot.Y * 7 + i, 59) * more);
    }

    private void Strand(Vector2 from, Vector2 to, float width, Vector3 color, float alpha, int seed, float sag, Vector2 shift)
    {
        var last = from + shift;
        for (var i = 1; i <= Bends; i++)
        {
            var sway = i < Bends ? new Vector2(BlightNoise.Hash(i, seed, 3) - 0.5f, BlightNoise.Hash(i, seed, 4) - 0.5f) * sag * 2f : Vector2.Zero;
            var next = Vector2.Lerp(from, to, i / (float) Bends) + sway + shift;
            Line(last, next, width / 2f, color, alpha);
            last = next;
        }
    }

    private void Line(Vector2 from, Vector2 to, float radius, Vector3 color, float alpha)
    {
        var a = from - _corner;
        var b = to - _corner;
        var way = b - a;
        var length = MathF.Max(way.LengthSquared(), 0.0001f);
        var reach = new Vector2(radius + 1f);
        var least = Vector2.Min(a, b) - reach;
        var most = Vector2.Max(a, b) + reach;
        for (var y = Math.Max(0, (int) least.Y); y <= Math.Min(Side - 1, (int) most.Y); y++)
        {
            for (var x = Math.Max(0, (int) least.X); x <= Math.Min(Side - 1, (int) most.X); x++)
            {
                var at = new Vector2(x + 0.5f, y + 0.5f);
                var part = Math.Clamp(Vector2.Dot(at - a, way) / length, 0f, 1f);
                if ((at - a - way * part).LengthSquared() <= radius * radius)
                    Blend(y * Side + x, color, alpha);
            }
        }
    }

    private void Disc(Vector2 center, Vector2 size, Vector3 color, float alpha)
    {
        var at = center - _corner;
        for (var y = Math.Max(0, (int) (at.Y - size.Y)); y <= Math.Min(Side - 1, (int) (at.Y + size.Y) + 1); y++)
        {
            for (var x = Math.Max(0, (int) (at.X - size.X)); x <= Math.Min(Side - 1, (int) (at.X + size.X) + 1); x++)
            {
                var way = (new Vector2(x + 0.5f, y + 0.5f) - at) / size;
                if (way.LengthSquared() <= 1f)
                    Blend(y * Side + x, color, alpha);
            }
        }
    }

    private void Blend(int index, Vector3 color, float alpha)
    {
        ref var pixel = ref _pixels[index];
        if (alpha >= 1f || pixel.A == 0)
        {
            pixel = BlightPainter.Tone(new Vector4(color, alpha));
            return;
        }

        if (color == Vector3.Zero && pixel.A == 255)
            return;

        var mixed = Vector3.Lerp(new Vector3(pixel.R, pixel.G, pixel.B), color, alpha);
        pixel = BlightPainter.Tone(new Vector4(mixed, MathF.Max(pixel.A / 255f, alpha)));
    }

    private void Fade(BlightSpot spot)
    {
        for (var y = 0; y < Side; y++)
        {
            for (var x = 0; x < Side; x++)
            {
                if (BlightNoise.Value((_corner.X + x) / 4f, (_corner.Y + y) / 4f, spot.Seed + 90) < spot.Dry)
                    _pixels[y * Side + x] = default;
            }
        }
    }
}
