using System.Numerics;
using Content.Shared._Technovoid.Breach;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._Technovoid.Breach;

public abstract class BreachCanvas
{
    protected const int Side = BreachAtlas.Side;
    private const float Backdrop = 0.36f;
    private const float Gamma = 2.2f;

    public readonly Rgba32[] Skin = new Rgba32[Side * Side];
    public readonly Rgba32[] Cut = new Rgba32[Side * Side];
    private readonly Vector4[] _paint = new Vector4[Side * Side];

    protected void Clean()
    {
        Array.Clear(_paint);
        Array.Clear(Cut);
    }

    protected void Paint(int x, int y, Vector3 color, float alpha)
    {
        if (x < 0 || y < 0 || x >= Side || y >= Side || alpha <= 0f)
            return;

        ref var pixel = ref _paint[y * Side + x];
        var sum = alpha + pixel.W * (1f - alpha);
        var old = pixel.W * (1f - alpha);
        pixel = new Vector4(
            (color.X * alpha + pixel.X * old) / sum,
            (color.Y * alpha + pixel.Y * old) / sum,
            (color.Z * alpha + pixel.Z * old) / sum,
            sum);
    }

    protected void Finish(bool linear)
    {
        for (var i = 0; i < _paint.Length; i++)
        {
            var pixel = _paint[i];
            var alpha = linear ? Blend(pixel) : pixel.W;
            Skin[i] = new Rgba32(Byte(pixel.X), Byte(pixel.Y), Byte(pixel.Z), Byte(alpha * 255f));
        }
    }

    private static float Blend(Vector4 pixel)
    {
        var tone = MathF.Min(1f, (pixel.X + pixel.Y + pixel.Z) / 765f);
        if (pixel.W <= 0f || pixel.W >= 0.99f || MathF.Abs(tone - Backdrop) < 0.06f)
            return pixel.W;

        var bottom = MathF.Pow(Backdrop, Gamma);
        var wanted = MathF.Pow(Backdrop + (tone - Backdrop) * pixel.W, Gamma);
        return Math.Clamp((wanted - bottom) / (MathF.Pow(tone, Gamma) - bottom), 0f, 1f);
    }

    protected static byte Byte(float value)
    {
        return (byte) Math.Clamp(value, 0f, 255f);
    }

    protected static void Fill(Span<Vector2> points, Action<int, int> paint)
    {
        var low = points[0];
        var high = points[0];
        foreach (var point in points)
        {
            low = Vector2.Min(low, point);
            high = Vector2.Max(high, point);
        }

        for (var y = Math.Max(0, (int) MathF.Floor(low.Y)); y <= Math.Min(Side - 1, (int) high.Y); y++)
        {
            for (var x = Math.Max(0, (int) MathF.Floor(low.X)); x <= Math.Min(Side - 1, (int) high.X); x++)
            {
                if (Inside(points, x + 0.5f, y + 0.5f))
                    paint(x, y);
            }
        }
    }

    private static bool Inside(Span<Vector2> points, float x, float y)
    {
        var inside = false;
        for (int i = 0, j = points.Length - 1; i < points.Length; j = i++)
        {
            var a = points[i];
            var b = points[j];
            if (a.Y > y != b.Y > y && x < (b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X)
                inside = !inside;
        }

        return inside;
    }

    protected static float Noise(float x, float y)
    {
        return BreachShape.Noise(x, y);
    }

    protected static float Smooth(float from, float to, float value)
    {
        return BreachShape.Step(from, to, value);
    }
}
