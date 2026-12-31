using System.Numerics;
using Content.Shared._Technovoid.Tattoo;

namespace Content.Client._Technovoid.Tattoo.Canvas;

public sealed record TattooPiece(TattooSketch Sketch, TattooSide Side, Vector2 At, int Cell)
{
    public float Size { get; init; } = 1f;
    public int Turn { get; init; }
    public bool Flip { get; init; }
    public Color? Ink { get; init; }
    public float Density { get; init; } = 1f;
    public bool Mirror { get; init; }
    public bool Wrap { get; init; }
    public Dictionary<int, (byte Was, byte Now)> Laid { get; init; } = new();
}

public readonly record struct TattooMark(TattooDot Dot, TattooSpeck Speck, Vector2i From, bool Shut);

public sealed class TattooFind(TattooPiece? piece, List<int> cells)
{
    public readonly TattooPiece? Piece = piece;
    public readonly List<int> Cells = cells;
}
