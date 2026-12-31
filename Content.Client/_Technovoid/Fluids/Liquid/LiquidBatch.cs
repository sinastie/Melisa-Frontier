using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._Technovoid.Fluids.Liquid;

public sealed class LiquidBatch
{
    private const int ChunkQuads = 8192;
    private const int MaxQuads = 24576;

    private readonly ushort[] _indices = new ushort[ChunkQuads * 6];
    private DrawVertexUV2DColor[] _vertices = new DrawVertexUV2DColor[1024];
    private int _quads;

    public LiquidBatch()
    {
        for (var i = 0; i < ChunkQuads; i++)
        {
            _indices[i * 6] = (ushort) (i * 4);
            _indices[i * 6 + 1] = (ushort) (i * 4 + 1);
            _indices[i * 6 + 2] = (ushort) (i * 4 + 2);
            _indices[i * 6 + 3] = (ushort) (i * 4);
            _indices[i * 6 + 4] = (ushort) (i * 4 + 2);
            _indices[i * 6 + 5] = (ushort) (i * 4 + 3);
        }
    }

    public int Count => _quads;

    public void Clear()
    {
        _quads = 0;
    }

    public void Add(Vector2 from, Vector2 to, Vector2 uvFrom, Vector2 uvTo, Vector2 data, Color color)
    {
        if (!TryReserve(out var start))
            return;

        _vertices[start] = Vertex(from, uvFrom, data, color);
        _vertices[start + 1] = Vertex(new Vector2(to.X, from.Y), new Vector2(uvTo.X, uvFrom.Y), data, color);
        _vertices[start + 2] = Vertex(to, uvTo, data, color);
        _vertices[start + 3] = Vertex(new Vector2(from.X, to.Y), new Vector2(uvFrom.X, uvTo.Y), data, color);
    }

    public void AddBand(Vector2 from, Vector2 fromSide, Vector2 to, Vector2 toSide, Vector2 along, float edge, Vector2 data, Color color)
    {
        if (!TryReserve(out var start))
            return;

        _vertices[start] = Vertex(from - fromSide, new Vector2(along.X, -edge), data, color);
        _vertices[start + 1] = Vertex(to - toSide, new Vector2(along.Y, -edge), data, color);
        _vertices[start + 2] = Vertex(to + toSide, new Vector2(along.Y, edge), data, color);
        _vertices[start + 3] = Vertex(from + fromSide, new Vector2(along.X, edge), data, color);
    }

    private bool TryReserve(out int start)
    {
        start = _quads * 4;
        if (_quads >= MaxQuads)
            return false;

        if (start + 4 > _vertices.Length)
            Array.Resize(ref _vertices, _vertices.Length * 2);

        _quads++;
        return true;
    }

    public void Draw(DrawingHandleWorld handle, Texture texture)
    {
        for (var start = 0; start < _quads; start += ChunkQuads)
        {
            var count = Math.Min(ChunkQuads, _quads - start);
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, texture,
                new ReadOnlySpan<ushort>(_indices, 0, count * 6),
                new ReadOnlySpan<DrawVertexUV2DColor>(_vertices, start * 4, count * 4));
        }
    }

    private static DrawVertexUV2DColor Vertex(Vector2 position, Vector2 uv, Vector2 data, Color color)
    {
        return new DrawVertexUV2DColor { Position = position, UV = uv, UV2 = data, Color = color };
    }
}
