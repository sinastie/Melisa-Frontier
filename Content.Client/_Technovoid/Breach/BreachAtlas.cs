using System.Numerics;
using Robust.Client.Graphics;
using Robust.Shared.Graphics;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._Technovoid.Breach;

public enum BreachPart : byte
{
    Skin,
    Heat,
    Cut,
}

public sealed class BreachAtlas(IClyde clyde)
{
    public const int Side = 32;
    private const int PageSide = 1024;
    private const int Parts = 3;
    private const int Columns = 10;
    private const int Capacity = Columns * (PageSide / Side);

    private readonly List<OwnedTexture> _pages = new();
    private readonly List<int> _free = new();

    public int Take()
    {
        if (_free.Count == 0)
            AddPage();

        var slot = _free[^1];
        _free.RemoveAt(_free.Count - 1);
        return slot;
    }

    public void Return(int slot)
    {
        _free.Add(slot);
    }

    public void Clear()
    {
        foreach (var page in _pages)
            page.Dispose();

        _pages.Clear();
        _free.Clear();
    }

    private void AddPage()
    {
        var first = _pages.Count * Capacity;
        _pages.Add(clyde.CreateBlankTexture<Rgba32>((PageSide, PageSide), "luam-breach",
            new TextureLoadParameters
            {
                Srgb = true,
                SampleParameters = new TextureSampleParameters { Filter = false },
            }));
        for (var i = Capacity - 1; i >= 0; i--)
            _free.Add(first + i);
    }

    private static Vector2i Corner(int slot, BreachPart part)
    {
        var place = slot % Capacity;
        return new Vector2i((place % Columns * Parts + (int) part) * Side, place / Columns * Side);
    }

    public Texture Page(int slot)
    {
        return _pages[slot / Capacity];
    }

    public void Write(int slot, BreachPart part, Rgba32[] pixels)
    {
        _pages[slot / Capacity].SetSubImage(Corner(slot, part), new Vector2i(Side, Side), new ReadOnlySpan<Rgba32>(pixels));
    }

    public Texture Region(int slot, BreachPart part)
    {
        var corner = Corner(slot, part);
        return new AtlasTexture(Page(slot), UIBox2.FromDimensions(corner, new Vector2(Side, Side)));
    }

    public Vector4 Area(int slot, BreachPart part)
    {
        var corner = Corner(slot, part);
        return new Vector4(corner.X, PageSide - corner.Y - Side, corner.X + Side, PageSide - corner.Y) / PageSide;
    }
}
