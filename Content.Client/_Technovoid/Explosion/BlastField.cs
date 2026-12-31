using System.Numerics;
using Robust.Client.Graphics;
using Robust.Shared.Graphics;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._Technovoid.Explosion;

[Flags]
public enum BlastCell : byte
{
    None = 0,
    Known = 1,
    Space = 2,
    Window = 4,
    Wall = 8,
    Solid = Window | Wall,
}

public sealed class BlastField
{
    private const float HeatFalloff = 1.6f;
    private const float DetourSeam = 2.2f;
    private const byte WindowShade = 20;
    private static readonly TextureLoadParameters Crisp = new()
    {
        SampleParameters = new TextureSampleParameters { Filter = false, WrapMode = TextureWrapMode.None },
        Srgb = false,
    };
    private static readonly Vector2i[] Corners = [new(0, 0), new(1, 0), new(1, 1), new(0, 1)];

    public readonly int Span;
    public readonly float Limit;
    public readonly List<int> Solids = new();
    public readonly List<int> Floors = new();
    public DrawVertexUV2DColor[] Vertices = Array.Empty<DrawVertexUV2DColor>();
    public ushort[] Indices = Array.Empty<ushort>();
    public ushort[] FloorIndices = Array.Empty<ushort>();
    public OwnedTexture? Walls;

    private readonly int _width;
    private readonly BlastCell[] _cells;
    private readonly short[] _steps;
    private readonly List<int> _reached = new();

    public BlastField(float limit)
    {
        Limit = limit;
        Span = (int) MathF.Ceiling(limit) + 1;
        _width = Span * 2 + 1;
        _cells = new BlastCell[_width * _width];
        _steps = new short[_width * _width];
        Array.Fill(_steps, (short) -1);
    }

    public int Index(int x, int y)
    {
        return x < -Span || y < -Span || x > Span || y > Span ? -1 : (y + Span) * _width + x + Span;
    }

    public Vector2i Tile(int index)
    {
        return new Vector2i(index % _width - Span, index / _width - Span);
    }

    public BlastCell Get(int index)
    {
        return _cells[index];
    }

    public void Set(int index, BlastCell cell)
    {
        _cells[index] = cell | BlastCell.Known;
    }

    public void Flood(Func<int, BlastCell> look, List<List<int>> queue)
    {
        var limit = (int) MathF.Ceiling(Limit * 2f);
        while (queue.Count <= limit)
            queue.Add(new List<int>());

        foreach (var ring in queue)
            ring.Clear();

        var start = Index(0, 0);
        _steps[start] = 0;
        queue[0].Add(start);
        for (var step = 0; step <= limit; step++)
        {
            foreach (var index in queue[step])
            {
                if (_steps[index] != step || (look(index) & BlastCell.Solid) != 0)
                    continue;

                var tile = Tile(index);
                for (var y = -1; y <= 1; y++)
                {
                    for (var x = -1; x <= 1; x++)
                    {
                        if (x == 0 && y == 0)
                            continue;

                        var diagonal = x != 0 && y != 0;
                        var next = step + (diagonal ? 3 : 2);
                        var target = Index(tile.X + x, tile.Y + y);
                        if (next > limit || target < 0 || _steps[target] >= 0 && _steps[target] <= next)
                            continue;

                        if (diagonal
                            && ((look(Index(tile.X + x, tile.Y)) | look(Index(tile.X, tile.Y + y))) & BlastCell.Solid) != 0)
                            continue;

                        _steps[target] = (short) next;
                        queue[next].Add(target);
                    }
                }
            }
        }

        for (var i = 0; i < _steps.Length; i++)
        {
            if (_steps[i] < 0)
                continue;

            _reached.Add(i);
            if ((look(i) & BlastCell.Solid) != 0)
                Solids.Add(i);
        }

        BuildMesh(look);
    }

    private void BuildMesh(Func<int, BlastCell> look)
    {
        Vertices = new DrawVertexUV2DColor[_reached.Count * 5];
        Indices = new ushort[_reached.Count * 12];
        for (var i = 0; i < _reached.Count; i++)
        {
            var index = _reached[i];
            var tile = Tile(index);
            var cell = look(index);
            var solid = (cell & BlastCell.Solid) != 0;
            var detour = Detour(index);
            var origin = i * 5;
            Vertices[origin] = Vertex(new Vector2(tile.X + 0.5f, tile.Y + 0.5f), detour, Heat(index),
                (cell & BlastCell.Space) != 0 ? 0f : 1f, solid ? 0.6f : 0f);

            for (var k = 0; k < 4; k++)
            {
                Vertices[origin + 1 + k] = Corner(look, tile + Corners[k], detour, Heat(index), solid);
                var at = i * 12 + k * 3;
                Indices[at] = (ushort) origin;
                Indices[at + 1] = (ushort) (origin + 1 + k);
                Indices[at + 2] = (ushort) (origin + 1 + (k + 1) % 4);
            }
        }

        BuildFloor(look);
    }

    private DrawVertexUV2DColor Corner(Func<int, BlastCell> look, Vector2i corner, float detour, float heat, bool solid)
    {
        var detours = 0f;
        var heats = 0f;
        var air = 0f;
        var count = 0;
        var seen = 0;
        var open = false;
        for (var y = -1; y <= 0; y++)
        {
            for (var x = -1; x <= 0; x++)
            {
                var index = Index(corner.X + x, corner.Y + y);
                if (index < 0)
                    continue;

                var cell = look(index);
                seen++;
                if ((cell & BlastCell.Space) == 0)
                    air += 1f;

                if ((cell & BlastCell.Solid) != 0)
                    continue;

                if (_steps[index] < 0)
                {
                    count++;
                    detours += detour;
                    continue;
                }

                var own = Detour(index);
                if (MathF.Abs(own - detour) >= DetourSeam)
                    continue;

                detours += own;
                heats += Heat(index);
                count++;
                open = true;
            }
        }

        return Vertex(corner,
            count > 0 ? detours / count : detour,
            count > 0 ? heats / count : heat,
            seen > 0 ? air / seen : 1f,
            solid && !open ? 1f : 0f);
    }

    public void BuildFloor(Func<int, BlastCell> look)
    {
        Floors.Clear();
        for (var i = 0; i < _reached.Count; i++)
        {
            if ((look(_reached[i]) & (BlastCell.Solid | BlastCell.Space)) == 0)
                Floors.Add(i);
        }

        FloorIndices = new ushort[Floors.Count * 12];
        for (var i = 0; i < Floors.Count; i++)
        {
            for (var k = 0; k < 12; k++)
                FloorIndices[i * 12 + k] = Indices[Floors[i] * 12 + k];
        }
    }

    public void Recheck(Func<int, BlastCell> probe)
    {
        foreach (var index in _reached)
        {
            if ((_cells[index] & BlastCell.Solid) == 0)
                Set(index, probe(index));
        }

        BuildFloor(probe);
    }

    public void BuildWalls(IClyde clyde)
    {
        Walls?.Dispose();
        using var image = new Image<Rgba32>(_width, _width);
        for (var i = 0; i < _cells.Length; i++)
        {
            var cell = _cells[i];
            var shade = (cell & BlastCell.Wall) != 0 ? byte.MaxValue : (cell & BlastCell.Window) != 0 ? WindowShade : (byte) 0;
            image[i % _width, _width - 1 - i / _width] = new Rgba32(shade, shade, shade, byte.MaxValue);
        }

        Walls = clyde.LoadTextureFromImage(image, "luam-blast-walls", Crisp);
    }

    private float Heat(int index)
    {
        return _steps[index] < 0 ? 0f : Math.Clamp((Limit - _steps[index] * 0.5f) / HeatFalloff, 0f, 1f);
    }

    private float Detour(int index)
    {
        var tile = Tile(index);
        var x = Math.Abs(tile.X);
        var y = Math.Abs(tile.Y);
        return MathF.Max(0f, _steps[index] * 0.5f - (Math.Max(x, y) + 0.5f * Math.Min(x, y)));
    }

    private static DrawVertexUV2DColor Vertex(Vector2 position, float detour, float heat, float air, float wall)
    {
        return new DrawVertexUV2DColor
        {
            Position = position,
            UV = new Vector2(detour, heat),
            UV2 = new Vector2(air, wall),
            Color = Robust.Shared.Maths.Color.White,
        };
    }

    public void Dispose()
    {
        Walls?.Dispose();
        Walls = null;
    }
}
