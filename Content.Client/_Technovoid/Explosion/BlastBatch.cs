using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._Technovoid.Explosion;

public sealed class BlastBatch
{
    private const int MaxQuads = 8192;
    private static readonly Vector2[] Corners = [new(-1f, -1f), new(1f, -1f), new(1f, 1f), new(-1f, 1f)];

    private readonly ushort[] _indices = new ushort[MaxQuads * 6];
    private DrawVertexUV2DColor[] _vertices = new DrawVertexUV2DColor[1024];
    private int _quads;

    public BlastBatch()
    {
        for (var i = 0; i < MaxQuads; i++)
        {
            _indices[i * 6] = (ushort) (i * 4);
            _indices[i * 6 + 1] = (ushort) (i * 4 + 1);
            _indices[i * 6 + 2] = (ushort) (i * 4 + 2);
            _indices[i * 6 + 3] = (ushort) (i * 4);
            _indices[i * 6 + 4] = (ushort) (i * 4 + 2);
            _indices[i * 6 + 5] = (ushort) (i * 4 + 3);
        }
    }

    public void Add(Vector2 center, float half, Vector2 data, Vector3 color, float alpha)
    {
        if (_quads >= MaxQuads)
            return;

        var start = _quads * 4;
        if (start + 4 > _vertices.Length)
            Array.Resize(ref _vertices, Math.Min(MaxQuads * 4, _vertices.Length * 2));

        var tint = new Color(color.X, color.Y, color.Z, alpha);
        for (var i = 0; i < 4; i++)
        {
            _vertices[start + i] = new DrawVertexUV2DColor
            {
                Position = center + Corners[i] * half,
                UV = Corners[i],
                UV2 = data,
                Color = tint,
            };
        }

        _quads++;
    }

    public void Flush(DrawingHandleWorld handle, Texture texture)
    {
        if (_quads > 0)
        {
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, texture,
                new ReadOnlySpan<ushort>(_indices, 0, _quads * 6),
                new ReadOnlySpan<DrawVertexUV2DColor>(_vertices, 0, _quads * 4));
        }

        _quads = 0;
    }
}
