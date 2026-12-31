using Content.Shared._Technovoid.AdminArrival;
using Robust.Client.Graphics;

namespace Content.Client._Technovoid.AdminArrival;

public sealed partial class ArrivalPainter
{
    private const float Ground = -0.42f;

    private static readonly Color White = new(255, 255, 255);
    private static readonly Color Ice = new(190, 226, 255);
    private static readonly Color Blue = new(92, 164, 255);
    private static readonly Color Violet = new(140, 112, 255);
    private static readonly Color Teal = new(127, 209, 199);
    private static readonly Color Mint = new(60, 240, 214);
    private static readonly Color Pink = new(255, 95, 168);
    private static readonly Color Cream = new(220, 226, 227);
    private static readonly Color Gold = new(255, 226, 150);
    private static readonly Color Amber = new(255, 150, 64);
    private static readonly Color Scorch = new(4, 5, 7);
    private static readonly Color Dust = new(139, 132, 122);
    private static readonly Color[] Flame = { new(255, 238, 176), new(255, 170, 56), new(236, 84, 28), new(128, 30, 18) };
    private static readonly Color[] Petal = { new(255, 214, 226), new(247, 168, 198), new(232, 124, 166) };
    private static readonly Color[] Smoke = { new(8, 6, 14), new(22, 13, 36) };

    private readonly ArrivalBrush _brush;
    private readonly ArrivalPath _path = new();
    private readonly ArrivalPath _twig = new();
    private readonly Texture _pod;
    private readonly Texture _podOpen;

    public ArrivalPainter(ArrivalBrush brush, Texture pod, Texture podOpen)
    {
        _brush = brush;
        _pod = pod;
        _podOpen = podOpen;
    }

    public void Paint(DrawingHandleWorld handle, bool front, AdminArrivalLook look, float t, int seed)
    {
        _brush.Begin(handle, front);
        switch (look)
        {
            case AdminArrivalLook.Storm:
                Storm(t, seed);
                break;
            case AdminArrivalLook.Rift:
                Rift(t, seed);
                break;
            case AdminArrivalLook.Hologram:
                Hologram(t, seed);
                break;
            case AdminArrivalLook.Pod:
                Pod(t, seed);
                break;
            case AdminArrivalLook.Phoenix:
                Phoenix(t, seed);
                break;
            case AdminArrivalLook.Petals:
                Petals(t, seed);
                break;
            case AdminArrivalLook.Stars:
                Stars(t, seed);
                break;
            case AdminArrivalLook.Shadow:
                Shadow(t, seed);
                break;
            case AdminArrivalLook.Frost:
                Frost(t, seed);
                break;
            case AdminArrivalLook.Singularity:
                Singularity(t, seed);
                break;
            case AdminArrivalLook.Butterflies:
                Butterflies(t, seed);
                break;
        }

        _brush.End();
    }

    public static (float Alpha, Color Tint) Body(AdminArrivalLook look, float t)
    {
        switch (look)
        {
            case AdminArrivalLook.Storm:
                return (t < 0.55f ? 0f : 1f, White);
            case AdminArrivalLook.Rift:
                return (Ramp(t, 0.72f, 1f), White);
            case AdminArrivalLook.Hologram:
                var scan = Ramp(t, 0.35f, 1.25f);
                if (scan <= 0f)
                    return (0f, Teal);
                return scan < 1f
                    ? (scan * (0.45f + 0.4f * Hash(MathF.Floor(t / 0.06f), 7)), Teal)
                    : (1f, White);
            case AdminArrivalLook.Pod:
                return (t < 1.4f ? 0f : 1f, White);
            case AdminArrivalLook.Phoenix:
                return (Ramp(t, 0.7f, 1f), White);
            case AdminArrivalLook.Petals:
                return (Ramp(t, 0.95f, 1.3f), White);
            case AdminArrivalLook.Stars:
                return (Ramp(t, 1f, 1.25f), White);
            case AdminArrivalLook.Shadow:
                var dawn = Ramp(t, 1.05f, 1.55f);
                return (Ramp(t, 0.8f, 1.05f), new Color(Mix(0.04f, 1f, dawn), Mix(0.024f, 1f, dawn), Mix(0.07f, 1f, dawn)));
            case AdminArrivalLook.Frost:
                return (Ramp(t, 0.8f, 1.1f), t < 1.35f ? Chill : White);
            case AdminArrivalLook.Singularity:
                return (t < 1.3f ? 0f : 1f, Color.InterpolateBetween(Ember, White, Ramp(t, 1.3f, 1.75f)));
            case AdminArrivalLook.Butterflies:
                return (Ramp(t, 1f, 1.3f), Color.InterpolateBetween(Lilac, White, Ramp(t, 1.1f, 1.6f)));
            default:
                return (1f, White);
        }
    }

    public static float Hash(float seed, float index)
    {
        var value = Math.Sin(index * 12.9898 + seed * 78.233) * 43758.5453;
        return (float) (value - Math.Floor(value));
    }

    public static float Ramp(float t, float from, float to)
    {
        return Math.Clamp((t - from) / (to - from), 0f, 1f);
    }

    public static float Bump(float t, float a, float b, float c, float d)
    {
        return Ramp(t, a, b) * (1f - Ramp(t, c, d));
    }

    private static float Mix(float from, float to, float amount)
    {
        return from + (to - from) * amount;
    }

    private static float EaseOut(float x)
    {
        return 1f - (1f - x) * (1f - x) * (1f - x);
    }

    private static float EaseIn(float x)
    {
        return x * x * x;
    }

    private void Strand(ArrivalPath path, float width, bool taper, Color halo, Color core, float alpha)
    {
        var tail = taper ? 0.15f : 1f;
        _brush.Ribbon(path, width * 7f, width * 7f * tail, 0f, halo, alpha * 0.1f);
        _brush.Ribbon(path, width * 4f, width * 4f * tail, 0f, halo, alpha * 0.2f);
        _brush.Ribbon(path, width * 2f, width * 2f * tail, 0f, core, alpha * 0.5f);
        _brush.Ribbon(path, width * 0.8f, width * 0.8f * tail, 0f, White, alpha);
    }

    private void Bolt(float seed, float from, float to, float bottom, float width, float alpha)
    {
        const int steps = 13;
        const float top = 8.5f;
        _path.Start(from, top);
        for (var k = 1; k <= steps; k++)
        {
            var u = (float) k / steps;
            var x = Mix(from, to, u) + (Hash(seed, k) - 0.5f) * 1.15f * MathF.Sin(MathF.PI * u);
            var y = Mix(top, bottom, u);
            _path.Add(x, y);
            if (k <= 5 || k >= 12 || Hash(seed, k + 40) <= 0.45f)
                continue;

            var side = Hash(seed, k + 50) > 0.5f ? 1f : -1f;
            _twig.Start(x, y);
            for (var j = 1; j <= 5; j++)
            {
                x += side * (0.1f + 0.28f * Hash(seed, k * 9 + j));
                y -= 0.1f + 0.24f * Hash(seed, k * 7 + j);
                _twig.Add(x, y);
            }

            Strand(_twig, width * 0.55f, true, Blue, Ice, alpha * 0.8f);
        }

        Strand(_path, width, false, Blue, Ice, alpha);
    }
}
