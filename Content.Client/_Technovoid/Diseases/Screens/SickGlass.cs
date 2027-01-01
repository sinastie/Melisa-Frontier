using System.Numerics;
using Content.Shared._Technovoid.Diseases;

namespace Content.Client._Technovoid.Diseases.Screens;

public sealed class SickGlass
{
    private const float Wide = 760f;
    private const float High = 520f;
    private const float Header = 30f;

    private static readonly Color Rust = Color.FromHex("#783E1A");
    private static readonly Color Ochre = Color.FromHex("#5C2E14");
    private static readonly Color Hole = Color.FromHex("#07090A");
    private static readonly Color Rim = Color.FromHex("#969E54");
    private static readonly Color Thread = Color.FromHex("#D6CFBA");
    private static readonly Color Crack = Color.FromHex("#BED6E0");
    private static readonly Color Facet = Color.FromHex("#B0CCD8");
    private static readonly Color Vine = Color.FromHex("#040506");
    private static readonly Color Wing = Color.FromHex("#6F6858");
    private static readonly Color WingEdge = Color.FromHex("#9A917C");
    private static readonly Color Body = Color.FromHex("#2B271F");
    private static readonly Color Blood = Color.FromHex("#680A0E");
    private static readonly Color Gleam = Color.FromHex("#C44A46");
    private static readonly Color Needle = Color.FromHex("#0C0D10");
    private static readonly Color Fog = Color.FromHex("#CED6D8");
    private static readonly Color Drip = Color.FromHex("#101416");

    public readonly SickBrush Brush = new();

    private (StrainLook Look, int Force, Vector2i Size, int Beat) _made;
    private Vector2 _size;
    private float _unit;

    private static float Hash(int x, int y, int seed) => BlightNoise.Hash(x, y, seed);

    public void Make(in ScreenSickness sick, Vector2i size)
    {
        var beat = sick.Look switch
        {
            StrainLook.Noise or StrainLook.Moth or StrainLook.Gills => sick.Beat,
            StrainLook.Blood => sick.Beat >> 3,
            _ => 0,
        };
        var key = (sick.Look, (int) (sick.Force * 100f), size, beat);
        if (_made == key)
            return;

        _made = key;
        _size = size;
        _unit = MathF.Min(size.X / Wide, size.Y / High);
        Brush.Clear();
        switch (sick.Look)
        {
            case StrainLook.Rust:
                MakeRust(sick.Force);
                break;
            case StrainLook.Acid:
                MakeAcid(sick.Force);
                break;
            case StrainLook.Mycelium:
                MakeMycelium(sick.Force);
                break;
            case StrainLook.Glass:
                MakeCracks(sick.Force);
                break;
            case StrainLook.Noise:
                MakeNoise(sick.Force, sick.Beat);
                break;
            case StrainLook.Ink:
                MakeVine(sick.Force);
                break;
            case StrainLook.Moth:
                MakeMoths(sick.Force, sick.Beat);
                break;
            case StrainLook.Blood:
                MakeBlood(sick.Force, sick.Beat);
                break;
            case StrainLook.Iron:
                MakeNeedles(sick.Force);
                break;
            case StrainLook.Gills:
                MakeFog(sick.Force, sick.Beat);
                break;
        }
    }

    private void MakeRust(float force)
    {
        var middle = SickBrush.Shade(Rust, 0.34f);
        var band = SickBrush.Shade(Ochre, 0.2f);
        var clear = SickBrush.Shade(Ochre, 0f);
        for (var i = 0; i < 26; i++)
        {
            var along = Hash(i, 1, 40);
            var place = Hash(i, 3, 40);
            var at = Hash(i, 2, 40) < 0.5f
                ? new Vector2(place * _size.X, along < 0.5f ? 0f : _size.Y)
                : new Vector2(place < 0.5f ? 0f : _size.X, along * _size.Y);
            var radius = (18f + Hash(i, 4, 40) * 90f) * force * _unit;
            Brush.Disc(at, radius * 0.7f, radius * 0.7f, middle, band, 24);
            Brush.Ring(at, radius * 0.7f, radius, band, clear, 24);
        }
    }

    private void MakeAcid(float force)
    {
        var rim = SickBrush.Shade(Rim, 0.35f);
        var hole = SickBrush.Shade(Hole, 1f);
        for (var i = 0; i < 22; i++)
        {
            if (Hash(i, 9, 41) > force * 1.1f)
                continue;

            var at = new Vector2(Hash(i, 1, 41) * _size.X, 40f * _unit + Hash(i, 2, 41) * (_size.Y - 60f * _unit));
            var radius = (5f + Hash(i, 3, 41) * 26f) * force * _unit;
            MakeHole(at, radius * 1.25f, i, rim);
            MakeHole(at, radius, i, hole);
        }
    }

    private void MakeHole(Vector2 at, float radius, int seed, Color shade)
    {
        const int steps = 14;
        for (var i = 0; i < steps; i++)
        {
            var from = at + SickBrush.Turn(i * MathF.Tau / steps) * radius * (0.75f + Hash(seed, i, 42) * 0.5f);
            var to = at + SickBrush.Turn((i + 1) * MathF.Tau / steps) * radius * (0.75f + Hash(seed, (i + 1) % steps, 42) * 0.5f);
            Brush.Corner(at, from, to, shade, shade, shade);
        }
    }

    private void MakeMycelium(float force)
    {
        for (var i = 0; i < 15; i++)
        {
            var side = i % 3 == 0;
            var at = side ? new Vector2(0f, _size.Y * (0.5f + Hash(i, 1, 46) * 0.5f)) : new Vector2(Hash(i, 1, 46) * _size.X * 0.6f, _size.Y);
            var angle = side ? -0.4f : -1.5f + Hash(i, 2, 46) * 0.7f;
            MakeThread(at, angle, (int) (44f * force * (0.4f + Hash(i, 3, 46) * 0.6f)), i + 1);
        }
    }

    private void MakeThread(Vector2 at, float angle, int steps, int seed)
    {
        var shade = SickBrush.Shade(Thread, 0.25f + 0.3f * Hash(seed, 1, 43));
        for (var i = 0; i < steps; i++)
        {
            angle += (Hash(seed, i, 43) - 0.5f) * 0.7f;
            var next = at + SickBrush.Turn(angle) * 9f * _unit;
            Brush.Line(at, next, MathF.Max(1f, _unit), shade);
            at = next;
            if (steps > 6 && Hash(seed, i, 44) > 0.8f)
                MakeThread(at, angle + (Hash(seed, i, 45) - 0.5f) * 1.9f, (int) ((steps - i) * 0.6f), (seed * 7 + i) % 9973);
        }
    }

    private void MakeCracks(float force)
    {
        const int rays = 15;
        var start = new Vector2(_size.X * 0.78f, _size.Y * 0.3f);
        var shade = SickBrush.Shade(Crack, 0.5f);
        for (var i = 0; i < rays; i++)
        {
            var angle = GetRay(i, rays);
            if (Hash(i, 3, 47) < force * 0.55f)
            {
                var far = (90f + force * 330f) * _unit;
                var facet = SickBrush.Shade(Facet, 0.04f + Hash(i, 5, 47) * 0.09f);
                Brush.Corner(start, start + SickBrush.Turn(angle) * far, start + SickBrush.Turn(GetRay(i + 1, rays)) * far, facet, facet, facet);
            }

            var at = start;
            var steps = (int) (13f * force * (0.5f + Hash(i, 2, 47) * 0.5f));
            for (var k = 0; k < steps; k++)
            {
                angle += (Hash(i, k, 48) - 0.5f) * 0.34f;
                var next = at + SickBrush.Turn(angle) * 44f * _unit;
                Brush.Line(at, next, MathF.Max(1f, 0.8f * _unit), shade);
                at = next;
            }
        }
    }

    private static float GetRay(int i, int rays)
    {
        return i * MathF.Tau / rays + Hash(i % rays, 1, 47) * 0.3f;
    }

    private void MakeNoise(float force, int beat)
    {
        for (var y = 0; y < High; y += 3)
        {
            if (Hash(y, beat, 49) >= force * 0.3f)
                continue;

            var gray = Hash(y, beat, 52) > 0.5f ? 0.82f : 0.08f;
            Brush.Box(Hash(y, beat, 50) * _size.X * 0.7f, y / High * _size.Y, 40f * _unit + Hash(y, beat, 51) * _size.X * 0.6f, 2f * _unit,
                SickBrush.Shade(new Color(gray, gray, gray), 0.05f + Hash(y, beat, 53) * 0.16f));
        }

        for (var i = 0; i < 260f * force; i++)
        {
            var gray = 0.35f + Hash(i, beat, 54) * 0.59f;
            Brush.Box(Hash(i, beat, 55) * _size.X, Hash(i, beat, 56) * _size.Y, 2f * _unit, _unit, SickBrush.Shade(new Color(gray, gray, gray), 0.4f));
        }
    }

    private void MakeVine(float force)
    {
        var shade = SickBrush.Shade(Vine, 1f);
        for (var i = 0; i < 20; i++)
        {
            var at = new Vector2(_size.X, Hash(i, 1, 57) * _size.Y * 0.6f);
            var angle = 2.7f + Hash(i, 2, 57) * 0.8f;
            var steps = (int) (38f * force * (0.35f + Hash(i, 3, 57) * 0.65f));
            for (var k = 0; k < steps; k++)
            {
                var next = at + SickBrush.Turn(angle + (Hash(i, k, 58) - 0.5f) * 1.1f) * 13f * _unit;
                Brush.Line(at, next, MathF.Max(1f, 3.6f * (1f - (float) k / steps) * _unit), shade);
                if (Hash(i, k, 59) > 0.62f)
                    Brush.Line(next, next + new Vector2(Hash(i, k, 60) - 0.5f, Hash(i, k, 61) - 0.5f) * 34f * _unit, MathF.Max(1f, 0.7f * _unit), shade);

                at = next;
            }
        }
    }

    private void MakeMoths(float force, int beat)
    {
        var wing = SickBrush.Shade(Wing, 1f);
        var edge = SickBrush.Shade(WingEdge, 1f);
        var body = SickBrush.Shade(Body, 1f);
        for (var i = 0; i < (int) (34f * force); i++)
        {
            var sits = Hash(i, 1, 62) > 0.35f;
            var angle = beat * 0.12f * (i % 2 == 0 ? -1f : 1f) + i;
            var x = sits ? 0.5f + Hash(i, 2, 62) * 0.47f : 0.6f + MathF.Cos(angle) * 0.16f * Hash(i, 3, 62);
            var y = sits ? 0.12f + Hash(i, 4, 62) * 0.7f : 0.25f + MathF.Sin(angle * 1.4f) * 0.17f * Hash(i, 5, 62);
            var at = new Vector2(x * _size.X, y * _size.Y);
            var span = (sits || (beat + i) % 2 != 0 ? 4f : 1f) * _unit;
            Brush.Box(at.X - span, at.Y, span, 3f * _unit, wing);
            Brush.Box(at.X + _unit, at.Y, span, 3f * _unit, wing);
            Brush.Box(at.X - span, at.Y, span, _unit, edge);
            Brush.Box(at.X + _unit, at.Y, span, _unit, edge);
            Brush.Box(at.X, at.Y - _unit, _unit, 5f * _unit, body);
        }
    }

    private void MakeBlood(float force, int beat)
    {
        var shade = SickBrush.Shade(Blood, 0.86f);
        var gleam = SickBrush.Shade(Gleam, 0.5f);
        var top = Header * _unit;
        var creep = beat % 400 / 400f * 0.1f;
        for (var i = 0; i < 46; i++)
        {
            var late = Hash(i, 1, 63);
            if (late > force)
                continue;

            var x = Hash(i, 2, 63) * _size.X;
            var reach = Hash(i, 3, 63);
            var length = (30f + reach * reach * 420f) * Math.Clamp(force * 1.1f - late * 0.5f + creep, 0f, 1f) * _unit;
            var width = (1.5f + Hash(i, 4, 63) * 2.6f) * _unit;
            Brush.Box(x, top, width, length, shade);
            Brush.Disc(new Vector2(x + width * 0.5f, top + length), width * 0.95f, width * 1.5f, shade, shade, 12);
            Brush.Box(x + 0.4f * _unit, top + length - 3f * _unit, 0.8f * _unit, 4f * _unit, gleam);
        }

        var hem = SickBrush.Shade(Blood, force * 0.7f);
        for (var i = 0; i * 4f * _unit < _size.X; i++)
            Brush.Box(i * 4f * _unit, top, 4f * _unit, (2f + Hash(i, 1, 64) * 6f * force) * _unit, hem);
    }

    private void MakeNeedles(float force)
    {
        var shade = SickBrush.Shade(Needle, 0.9f);
        for (var i = 0; i < 300f * force; i++)
        {
            var turn = SickBrush.Turn(Hash(i, 1, 73) * MathF.PI * 0.5f) * new Vector2(1f, -1f);
            var at = new Vector2(6f * _unit, _size.Y - 6f * _unit) + turn * MathF.Pow(Hash(i, 2, 73), 0.6f) * 150f * force * _unit;
            Brush.Line(at, at + turn * 6f * _unit, MathF.Max(1f, 1.2f * _unit), shade);
        }
    }

    private void MakeFog(float force, int beat)
    {
        var breath = 0.5f + 0.5f * MathF.Sin(beat * 0.24f + 2f);
        Brush.Ring(_size * 0.5f, _size.Y * 0.25f, _size.Length() * 0.52f, SickBrush.Shade(Fog, 0f), SickBrush.Shade(Fog, 0.42f * force * breath), 48);
        var drip = SickBrush.Shade(Drip, 0.35f * force);
        for (var i = 0; i < 9; i++)
            Brush.Box(Hash(i, 1, 74) * _size.X, _size.Y * 0.55f + Hash(i, 2, 74) * 60f * _unit, 1.5f * _unit, (40f + Hash(i, 3, 74) * 120f) * force * _unit, drip);
    }
}
