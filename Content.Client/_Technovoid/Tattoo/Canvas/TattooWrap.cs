using Content.Shared._Technovoid.Tattoo;

namespace Content.Client._Technovoid.Tattoo.Canvas;

public readonly record struct TattooDot(TattooSide Side, int X, int Y);

public sealed class TattooWrap
{
    public const int Zones = 6;
    public const int HeadZone = 0;
    public const int ChestZone = 1;

    private const int Pixels = TattooBody.Pixels;
    private const int FirstLimb = 2;
    private const int FirstLeg = 6;
    private const int NeckRow = 10;
    private const int ShoulderRow = 12;
    private const int BodyLap = 3;
    private const int LimbLap = 2;
    private const int FarthestTurn = 2;
    private const float RimShare = 0.6f;

    private readonly TattooMask _mask;
    private readonly int?[,,] _rims = new int?[TattooBody.Sides, Zones, 2];
    private readonly (int X, int Zone)?[,,] _edges = new (int, int)?[TattooBody.Sides, Pixels, 2];

    public TattooWrap(TattooMask mask)
    {
        _mask = mask;
        for (var side = 0; side < TattooBody.Sides; side++)
        {
            for (var way = 0; way < 2; way++)
            {
                for (var zone = 0; zone < Zones; zone++)
                    _rims[side, zone, way] = FindRim((TattooSide) side, zone, way);
                for (var row = 0; row < Pixels; row++)
                    _edges[side, row, way] = FindEdge((TattooSide) side, row, way);
            }
        }
    }

    public sbyte Owner(TattooDot dot, int unit) => Near(dot.Side, _mask.At(dot.Side, dot.X, dot.Y, unit));

    public int Zone(TattooDot dot, int unit) => ZoneOf(Owner(dot, unit), dot.Y / unit);

    public List<TattooDot> Spread(TattooDot dot, int zone, bool both, int unit)
    {
        var found = new List<TattooDot>();
        if (zone < 0 || dot.Y < 0 || dot.Y >= Pixels * unit)
            return found;
        for (var way = 0; way < 2; way++)
        {
            var at = dot;
            for (var turn = 0; turn < FarthestTurn; turn++)
            {
                if (Shift(at.Side, zone, way) is not { } shift || !Open(at, zone, way, both, unit))
                    break;
                at = new TattooDot(Next(at.Side, way), at.X + shift * unit, at.Y);
                if (Same(Zone(at, unit), zone, both) && !found.Contains(at))
                    found.Add(at);
            }
        }
        return found;
    }

    public List<int> Offsets(TattooSide from, TattooSide to, int zone, int unit)
    {
        var offsets = new List<int>();
        if (from == to)
        {
            offsets.Add(0);
            return offsets;
        }
        for (var way = 0; way < 2; way++)
        {
            if (Shift(from, zone, way) is not { } first)
                continue;
            var beside = Next(from, way);
            if (beside == to)
                return new List<int> { first * unit };
            if (Next(beside, way) == to && Shift(beside, zone, way) is { } second)
                offsets.Add((first + second) * unit);
        }
        return offsets;
    }

    public TattooDot? Twin(TattooDot dot, int unit)
    {
        var twin = new TattooDot(TattooBody.Opposite(dot.Side), TattooBody.Mirror(dot.Side, dot.X, Pixels * unit), dot.Y);
        var spot = Owner(twin, unit);
        return spot >= 0 && spot == Pair(Owner(dot, unit)) ? twin : null;
    }

    public static TattooSide Next(TattooSide side, int way) => side switch
    {
        TattooSide.South => way == 0 ? TattooSide.East : TattooSide.West,
        TattooSide.North => way == 0 ? TattooSide.West : TattooSide.East,
        TattooSide.East => way == 0 ? TattooSide.North : TattooSide.South,
        _ => way == 0 ? TattooSide.South : TattooSide.North,
    };

    private int? Shift(TattooSide side, int zone, int way)
    {
        if (_rims[(int) side, zone, way] is not { } here || _rims[(int) Next(side, way), zone, 1 - way] is not { } there)
            return null;
        var lap = zone <= ChestZone ? BodyLap : LimbLap;
        return there - here + (way == 0 ? -lap : lap);
    }

    private bool Open(TattooDot dot, int zone, int way, bool both, int unit)
    {
        var own = Zone(dot, unit);
        if (own >= 0)
            return Same(own, zone, both);
        var row = dot.Y / unit;
        if (_edges[(int) dot.Side, row, way] is not { } edge)
            return false;
        if (way == 0 ? dot.X < edge.X * unit : dot.X >= edge.X * unit)
            return Same(edge.Zone, zone, both);
        for (sbyte spot = 0; spot < TattooBody.Layers.Length; spot++)
        {
            if (Raw(spot) == zone && _mask.Row(dot.Side, spot, row) is { } run && dot.X >= run.Left * unit && dot.X < run.Right * unit)
                return true;
        }
        return false;
    }

    private int? FindRim(TattooSide side, int zone, int way)
    {
        var rims = new List<int>();
        for (var row = zone == ChestZone ? ShoulderRow : 0; row < Pixels; row++)
        {
            int? rim = null;
            for (sbyte spot = 0; spot < TattooBody.Layers.Length; spot++)
            {
                if (_mask.Row(side, spot, row) is not { } run || ZoneOf(Near(side, spot), row) != zone)
                    continue;
                var x = way == 0 ? run.Left : run.Right;
                rim = rim is not { } known ? x : way == 0 ? Math.Min(known, x) : Math.Max(known, x);
            }
            if (rim is { } found)
                rims.Add(found);
        }
        if (rims.Count == 0)
            return null;
        rims.Sort();
        if (way == 1)
            rims.Reverse();
        return rims[(int) (rims.Count * RimShare)];
    }

    private (int, int)? FindEdge(TattooSide side, int row, int way)
    {
        (int X, int Zone)? edge = null;
        for (sbyte spot = 0; spot < TattooBody.Layers.Length; spot++)
        {
            var near = Near(side, spot);
            if (near < 0 || _mask.Row(side, spot, row) is not { } run)
                continue;
            var x = way == 0 ? run.Left : run.Right;
            if (edge is not { } known || (way == 0 ? x < known.X : x > known.X))
                edge = (x, ZoneOf(near, row));
        }
        return edge;
    }

    private static bool Same(int found, int zone, bool both) => found == zone || both && found is HeadZone or ChestZone && zone <= ChestZone;

    private static int Raw(sbyte spot) => spot < FirstLimb ? spot : (spot < FirstLeg ? FirstLimb : FirstLimb + 2) + spot % 2;

    private static int ZoneOf(sbyte spot, int row)
    {
        if (spot < 0)
            return -1;
        return spot == 0 && row >= NeckRow ? ChestZone : Raw(spot);
    }

    private static sbyte Near(TattooSide side, sbyte spot)
    {
        if (spot < 0)
            return TattooMask.Bare;
        if (spot < FirstLimb || !TattooBody.Profile(side) || side == (spot % 2 == 0 ? TattooSide.East : TattooSide.West))
            return spot;
        return spot >= FirstLeg ? Pair(spot) : TattooMask.Bare;
    }

    private static sbyte Pair(sbyte spot) => spot < FirstLimb ? spot : (sbyte) (spot % 2 == 0 ? spot + 1 : spot - 1);
}
