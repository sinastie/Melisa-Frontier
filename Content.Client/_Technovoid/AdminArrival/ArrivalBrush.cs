using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._Technovoid.AdminArrival;

public sealed class ArrivalPath
{
    public readonly Vector2[] Points = new Vector2[16];
    public int Count;

    public ArrivalPath Start(float x, float y)
    {
        Count = 0;
        return Add(x, y);
    }

    public ArrivalPath Add(float x, float y)
    {
        if (Count < Points.Length)
            Points[Count++] = new Vector2(x, y);
        return this;
    }
}

public sealed class ArrivalBrush
{
    private const float Gamma = 2.2f;
    private const int Capacity = 6144;
    private const int RingSteps = 32;
    private static readonly Vector2 Solid = new(0.5f, 0.5f);

    private readonly DrawVertexUV2DColor[] _vertices = new DrawVertexUV2DColor[Capacity];
    private readonly ShaderInstance _addShader;
    private readonly ShaderInstance _mixShader;
    private readonly Texture _glow;
    private readonly Texture _puff;
    private DrawingHandleWorld? _handle;
    private bool _adding;
    private int _count;

    public bool Front { get; private set; }

    public ArrivalBrush(ShaderInstance addShader, ShaderInstance mixShader, Texture glow, Texture puff)
    {
        _addShader = addShader;
        _mixShader = mixShader;
        _glow = glow;
        _puff = puff;
    }

    public void Begin(DrawingHandleWorld handle, bool front)
    {
        _handle = handle;
        _count = 0;
        _adding = false;
        Front = front;
        handle.UseShader(_mixShader);
    }

    public void End()
    {
        Flush();
        _handle = null;
    }

    public void Add()
    {
        Switch(true);
    }

    public void Mix()
    {
        Switch(false);
    }

    private void Switch(bool adding)
    {
        if (_adding == adding)
            return;

        Flush();
        _adding = adding;
        _handle?.UseShader(adding ? _addShader : _mixShader);
    }

    private void Flush()
    {
        if (_count > 0)
        {
            _handle?.DrawPrimitives(
                DrawPrimitiveTopology.TriangleList,
                _adding ? _glow : _puff,
                new ReadOnlySpan<DrawVertexUV2DColor>(_vertices, 0, _count));
        }

        _count = 0;
    }

    private Color Shade(Color color, float alpha)
    {
        alpha = Math.Clamp(alpha, 0f, 1f);
        var light = MathF.Pow(alpha, Gamma);
        if (!_adding)
        {
            var dark = 1f - MathF.Pow(1f - alpha, Gamma);
            var luma = 0.2126f * color.R + 0.7152f * color.G + 0.0722f * color.B;
            light = dark + (light - dark) * luma;
        }

        return Color.FromSrgb(color).WithAlpha(light);
    }

    private void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color near, Color far)
    {
        if (_count + 6 > Capacity)
            Flush();

        _vertices[_count++] = new DrawVertexUV2DColor(a, Solid, near);
        _vertices[_count++] = new DrawVertexUV2DColor(b, Solid, near);
        _vertices[_count++] = new DrawVertexUV2DColor(c, Solid, far);
        _vertices[_count++] = new DrawVertexUV2DColor(a, Solid, near);
        _vertices[_count++] = new DrawVertexUV2DColor(c, Solid, far);
        _vertices[_count++] = new DrawVertexUV2DColor(d, Solid, far);
    }

    public void Patch(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color, float alpha)
    {
        if (alpha <= 0f)
            return;

        var shade = Shade(color, alpha);
        Quad(a, b, c, d, shade, shade);
    }

    public void Glow(float x, float y, float rx, float ry, Color color, float alpha)
    {
        if (alpha <= 0f || rx <= 0f || ry <= 0f)
            return;

        if (_count + 6 > Capacity)
            Flush();

        var shade = Shade(color, alpha);
        var a = new DrawVertexUV2DColor(new Vector2(x - rx, y - ry), new Vector2(0f, 0f), shade);
        var b = new DrawVertexUV2DColor(new Vector2(x + rx, y - ry), new Vector2(1f, 0f), shade);
        var c = new DrawVertexUV2DColor(new Vector2(x + rx, y + ry), new Vector2(1f, 1f), shade);
        var d = new DrawVertexUV2DColor(new Vector2(x - rx, y + ry), new Vector2(0f, 1f), shade);
        _vertices[_count++] = a;
        _vertices[_count++] = b;
        _vertices[_count++] = c;
        _vertices[_count++] = a;
        _vertices[_count++] = c;
        _vertices[_count++] = d;
    }

    public void Disc(float x, float y, float rx, float ry, Color color, float alpha)
    {
        if (alpha <= 0f || rx <= 0f)
            return;

        var shade = Shade(color, alpha);
        var center = new Vector2(x, y);
        var previous = new Vector2(x + rx, y);
        for (var i = 2; i <= RingSteps; i += 2)
        {
            var middle = Around(x, y, rx, ry, (i - 1f) / RingSteps * MathF.Tau);
            var next = Around(x, y, rx, ry, (float) i / RingSteps * MathF.Tau);
            Quad(center, previous, middle, next, shade, shade);
            previous = next;
        }
    }

    public void Ring(float x, float y, float rx, float ry, float width, Color color, float alpha)
    {
        if (alpha <= 0f || rx <= 0f)
            return;

        var shade = Shade(color, alpha);
        var half = width / 2f;
        var outer = new Vector2(x + rx + half, y);
        var inner = new Vector2(x + MathF.Max(0f, rx - half), y);
        for (var i = 1; i <= RingSteps; i++)
        {
            var angle = (float) i / RingSteps * MathF.Tau;
            var nextOuter = Around(x, y, rx + half, ry + half, angle);
            var nextInner = Around(x, y, MathF.Max(0f, rx - half), MathF.Max(0f, ry - half), angle);
            Quad(outer, inner, nextInner, nextOuter, shade, shade);
            outer = nextOuter;
            inner = nextInner;
        }
    }

    private static Vector2 Around(float x, float y, float rx, float ry, float angle)
    {
        return new Vector2(x + MathF.Cos(angle) * rx, y + MathF.Sin(angle) * ry);
    }

    public void Line(float x1, float y1, float x2, float y2, float start, float end, Color color, float alpha)
    {
        var delta = new Vector2(x2 - x1, y2 - y1);
        var length = delta.Length();
        if (alpha <= 0f || length < 1e-4f)
            return;

        var normal = new Vector2(-delta.Y, delta.X) / length / 2f;
        var from = new Vector2(x1, y1);
        var to = new Vector2(x2, y2);
        Patch(from + normal * start, from - normal * start, to - normal * end, to + normal * end, color, alpha);
    }

    public void Ribbon(ArrivalPath path, float start, float end, float belly, Color color, float alpha, float shift = 0f)
    {
        var count = path.Count;
        if (alpha <= 0f || count < 2)
            return;

        var shade = Shade(color, alpha);
        var left = Vector2.Zero;
        var right = Vector2.Zero;
        for (var i = 0; i < count; i++)
        {
            var delta = path.Points[Math.Min(count - 1, i + 1)] - path.Points[Math.Max(0, i - 1)];
            var length = delta.Length();
            if (length < 1e-5f)
                length = 1f;

            var at = i / (count - 1f);
            var half = (start + (end - start) * at + belly * MathF.Sin(MathF.PI * at)) / 2f;
            var normal = new Vector2(-delta.Y, delta.X) / length * half;
            var point = path.Points[i] + new Vector2(shift, 0f);
            var nextLeft = point + normal;
            var nextRight = point - normal;
            if (i > 0)
                Quad(left, right, nextRight, nextLeft, shade, shade);
            left = nextLeft;
            right = nextRight;
        }
    }

    public void Box(float x, float y, float width, float height, float angle, Color color, float alpha)
    {
        if (alpha <= 0f)
            return;

        var right = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (width / 2f);
        var up = new Vector2(-MathF.Sin(angle), MathF.Cos(angle)) * (height / 2f);
        var center = new Vector2(x, y);
        Patch(center - right - up, center + right - up, center + right + up, center - right + up, color, alpha);
    }

    public void Gem(float x, float y, float width, float height, float angle, Color color, float alpha)
    {
        if (alpha <= 0f)
            return;

        var right = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (width / 2f);
        var up = new Vector2(-MathF.Sin(angle), MathF.Cos(angle)) * (height / 2f);
        var center = new Vector2(x, y);
        Patch(center - right, center - up, center + right, center + up, color, alpha);
    }

    public void Beam(float x, float y, float width, float top, float topWidth, Color color, float start, float end)
    {
        if (start <= 0f && end <= 0f)
            return;

        Quad(
            new Vector2(x - width / 2f, y),
            new Vector2(x + width / 2f, y),
            new Vector2(x + topWidth / 2f, top),
            new Vector2(x - topWidth / 2f, top),
            Shade(color, start),
            Shade(color, end));
    }

    public void Star(float x, float y, float size, Color color, float alpha)
    {
        Glow(x, y, size * 1.6f, size * 1.6f, color, alpha * 0.5f);
        Gem(x, y, size * 0.28f, size * 2f, 0f, color, alpha);
        Gem(x, y, size * 2f, size * 0.28f, 0f, color, alpha);
        Gem(x, y, size * 0.55f, size * 0.55f, 0f, Color.White, alpha);
    }

    public void Picture(Texture texture, float x, float y, float width, float height, float alpha)
    {
        if (alpha <= 0f)
            return;

        Flush();
        _handle?.DrawTextureRect(texture, Box2.CenteredAround(new Vector2(x, y), new Vector2(width, height)), Color.White.WithAlpha(alpha));
    }
}
