using Content.Shared._Technovoid.Tattoo;
using Content.Shared.Humanoid;

namespace Content.Client._Technovoid.Tattoo.Canvas;

public sealed class TattooMask
{
    public const sbyte Bare = -1;
    public const sbyte Hair = -2;
    public const sbyte Eyes = -3;
    public const sbyte Hidden = -4;

    private const int Pixels = TattooBody.Pixels;

    private readonly sbyte[] _spots = new sbyte[TattooBody.Sides * Pixels * Pixels];
    private readonly (int Left, int Right)[] _rows = new (int, int)[TattooBody.Sides * TattooBody.Layers.Length * Pixels];

    public TattooMask()
    {
        for (var i = 0; i < _spots.Length; i++)
            _spots[i] = Bare;
        for (var i = 0; i < _rows.Length; i++)
            _rows[i] = (Pixels, 0);
    }

    public void Cover(TattooSide side, int x, int y, sbyte spot)
    {
        if (x < 0 || y < 0 || x >= Pixels || y >= Pixels)
            return;
        _spots[Index(side, x, y)] = spot;
        if (spot < 0)
            return;
        ref var row = ref _rows[RowIndex(side, spot, y)];
        row = (Math.Min(row.Left, x), Math.Max(row.Right, x + 1));
    }

    public sbyte At(TattooSide side, int x, int y, int unit = 1)
    {
        return x < 0 || y < 0 || x >= Pixels * unit || y >= Pixels * unit ? Bare : _spots[Index(side, x / unit, y / unit)];
    }

    public (int Left, int Right)? Row(TattooSide side, sbyte spot, int y)
    {
        var row = _rows[RowIndex(side, spot, y)];
        return row.Right > row.Left ? row : null;
    }

    public UIBox2i? Bounds(TattooSide side, TattooPart part)
    {
        int left = Pixels, top = Pixels, right = 0, bottom = 0;
        for (var y = 0; y < Pixels; y++)
        {
            for (var x = 0; x < Pixels; x++)
            {
                if (!Holds(part, At(side, x, y), y))
                    continue;
                left = Math.Min(left, x);
                right = Math.Max(right, x + 1);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y + 1);
            }
        }
        return right <= left ? null : new UIBox2i(left, top, right, bottom);
    }

    public static bool Holds(TattooPart part, sbyte spot, int row)
    {
        return spot >= 0 && part.Layers.Contains(TattooBody.Layers[spot]) && part.Holds(row);
    }

    public static sbyte Spot(HumanoidVisualLayers layer) => (sbyte) Array.IndexOf(TattooBody.Layers, layer);

    private static int Index(TattooSide side, int x, int y) => ((int) side * Pixels + y) * Pixels + x;

    private static int RowIndex(TattooSide side, sbyte spot, int y) => ((int) side * TattooBody.Layers.Length + spot) * Pixels + y;
}
