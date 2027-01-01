using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._Technovoid.Diseases.Screens;

public sealed class SickBrush
{
    private const float Gamma = 2.2f;
    private const int Batch = 30000;

    private DrawVertexUV2DColor[] _vertices = new DrawVertexUV2DColor[3072];
    private int _count;

    public void Clear()
    {
        _count = 0;
    }

    public void Draw(DrawingHandleScreen handle)
    {
        for (var from = 0; from < _count; from += Batch)
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, Texture.White, new ReadOnlySpan<DrawVertexUV2DColor>(_vertices, from, Math.Min(Batch, _count - from)));
    }

    public static Color Shade(Color color, float alpha)
    {
        alpha = Math.Clamp(alpha, 0f, 1f);
        var dark = 1f - MathF.Pow(1f - alpha, Gamma);
        var luma = 0.2126f * color.R + 0.7152f * color.G + 0.0722f * color.B;
        return Color.FromSrgb(color).WithAlpha(dark + (MathF.Pow(alpha, Gamma) - dark) * luma);
    }

    public void Corner(Vector2 a, Vector2 b, Vector2 c, Color first, Color second, Color third)
    {
        if (_count + 3 > _vertices.Length)
            Array.Resize(ref _vertices, _vertices.Length * 2);

        _vertices[_count++] = new DrawVertexUV2DColor(a, Vector2.Zero, first);
        _vertices[_count++] = new DrawVertexUV2DColor(b, Vector2.Zero, second);
        _vertices[_count++] = new DrawVertexUV2DColor(c, Vector2.Zero, third);
    }

    public void Box(float x, float y, float width, float height, Color shade)
    {
        var a = new Vector2(x, y);
        var b = new Vector2(x + width, y);
        var c = new Vector2(x + width, y + height);
        var d = new Vector2(x, y + height);
        Corner(a, b, c, shade, shade, shade);
        Corner(a, c, d, shade, shade, shade);
    }

    public void Line(Vector2 from, Vector2 to, float width, Color shade)
    {
        var delta = to - from;
        var length = delta.Length();
        if (length < 0.01f)
            return;

        var side = new Vector2(-delta.Y, delta.X) / length * width * 0.5f;
        Corner(from + side, from - side, to - side, shade, shade, shade);
        Corner(from + side, to - side, to + side, shade, shade, shade);
    }

    public void Disc(Vector2 center, float width, float height, Color middle, Color edge, int steps)
    {
        var previous = center + new Vector2(width, 0f);
        for (var i = 1; i <= steps; i++)
        {
            var next = center + Turn(i * MathF.Tau / steps) * new Vector2(width, height);
            Corner(center, previous, next, middle, edge, edge);
            previous = next;
        }
    }

    public void Ring(Vector2 center, float inner, float outer, Color near, Color far, int steps)
    {
        var previous = new Vector2(1f, 0f);
        for (var i = 1; i <= steps; i++)
        {
            var next = Turn(i * MathF.Tau / steps);
            Corner(center + previous * inner, center + previous * outer, center + next * outer, near, far, far);
            Corner(center + previous * inner, center + next * outer, center + next * inner, near, far, near);
            previous = next;
        }
    }

    public static Vector2 Turn(float angle)
    {
        return new Vector2(MathF.Cos(angle), MathF.Sin(angle));
    }
}
