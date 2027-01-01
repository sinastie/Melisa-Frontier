using Content.Shared._Technovoid.Diseases;

namespace Content.Client._Technovoid.Diseases;

public sealed class BlightSpot
{
    private const int Side = 3;
    private readonly float[] _growth = new float[Side * Side];
    private readonly bool[] _solid = new bool[Side * Side];

    public StrainLook Look;
    public int X;
    public int Y;
    public int Seed;
    public int Age;
    public int Strands;
    public Vector2i Parent;
    public bool Wall;
    public bool Origin;
    public bool Burning;
    public float Dry;

    public float Growth => _growth[4];
    public bool Lively => Burning || Look is StrainLook.Noise or StrainLook.Acid or StrainLook.Wires;
    public bool Moves => Burning || Look switch
    {
        StrainLook.Noise or StrainLook.Acid or StrainLook.Leech or StrainLook.Swap or StrainLook.Mirage or StrainLook.Gills or StrainLook.Brood or StrainLook.Helm => true,
        StrainLook.Moth => Growth >= 0.5f,
        StrainLook.Wires => StrandPainter.Blinks(this),
        _ => false,
    };

    public void Set(int dx, int dy, float growth, bool solid)
    {
        var index = (dy + 1) * Side + dx + 1;
        _growth[index] = growth;
        _solid[index] = solid;
    }

    public float At(int dx, int dy)
    {
        return _growth[(dy + 1) * Side + dx + 1];
    }

    public bool Solid(int dx, int dy)
    {
        return _solid[(dy + 1) * Side + dx + 1];
    }

    public float Field(float x, float y)
    {
        var u = Math.Clamp(x / 32f - 0.5f, -0.999f, 0.999f);
        var v = Math.Clamp(y / 32f - 0.5f, -0.999f, 0.999f);
        var a = (int) MathF.Floor(u);
        var b = (int) MathF.Floor(v);
        var top = MathHelper.Lerp(At(a, b), At(a + 1, b), u - a);
        var bottom = MathHelper.Lerp(At(a, b + 1), At(a + 1, b + 1), u - a);
        return MathHelper.Lerp(top, bottom, v - b);
    }

    public bool Owns(int px, int py)
    {
        var dx = px < 0 ? -1 : px > 31 ? 1 : 0;
        var dy = py < 0 ? -1 : py > 31 ? 1 : 0;
        if (dx == 0 && dy == 0)
            return true;

        if (Wall || !Solid(dx, dy) || At(dx, dy) > 0f)
            return false;

        var sx = px - dx * 32 < 16 ? -1 : 1;
        var sy = py - dy * 32 < 16 ? -1 : 1;
        if (At(dx + sx, dy, out var mine) > 0f)
            return mine;

        if (At(dx, dy + sy, out mine) > 0f)
            return mine;

        return true;
    }

    private float At(int dx, int dy, out bool mine)
    {
        mine = dx == 0 && dy == 0;
        return Math.Abs(dx) > 1 || Math.Abs(dy) > 1 ? 0f : At(dx, dy);
    }
}
