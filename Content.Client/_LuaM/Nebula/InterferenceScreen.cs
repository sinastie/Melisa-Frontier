using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._LuaM.Nebula;

public static class InterferenceScreen
{
    private const int Lines = 14;
    private const float BandPeriod = 6.5f;

    public static void Draw(DrawingHandleScreen handle, Vector2i size, float time)
    {
        handle.DrawRect(UIBox2.FromDimensions(Vector2.Zero, size), new Color(0.1f, 0.05f, 0.16f, 0.07f));

        var tick = MathF.Floor(time * 7f);
        for (var i = 0; i < Lines; i++)
        {
            var seed = tick * 1.37f + i * 5.3f + 1f;
            if (Hash(seed) < 0.45f)
                continue;

            var width = size.X * (0.05f + Hash(seed + 2.1f) * 0.35f);
            var x = Hash(seed + 4.7f) * (size.X - width);
            var y = Hash(seed + 7.9f) * size.Y;
            handle.DrawRect(UIBox2.FromDimensions(new Vector2(x, y), new Vector2(width, 2f)), new Color(0.72f, 0.56f, 1f, 0.09f));
        }

        var band = time % BandPeriod / BandPeriod * size.Y * 1.2f - size.Y * 0.1f;
        handle.DrawRect(UIBox2.FromDimensions(new Vector2(0f, band), new Vector2(size.X, size.Y * 0.05f)), new Color(0.72f, 0.56f, 1f, 0.035f));
    }

    private static float Hash(float value)
    {
        return MathF.Abs(MathF.Sin(value * 12.9898f) * 43758.5453f) % 1f;
    }
}
