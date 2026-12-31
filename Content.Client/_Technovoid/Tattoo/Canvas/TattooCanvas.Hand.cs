using System.Linq;
using System.Numerics;
using Content.Shared._Technovoid.Tattoo;

namespace Content.Client._Technovoid.Tattoo.Canvas;

public sealed partial class TattooCanvas
{
    public const float Smallest = 0.25f;
    public const float Biggest = 4f;
    public const int Notch = 15;

    private const float SizeStep = 0.05f;
    private const int Magnet = 5;
    private const int Reach = 3;
    private const int Gap = 3;
    private const int Holes = 3;
    private const int CopyStep = 8;
    private const int LeastFar = 3;
    private const float LeastReach = 2f;
    private const float FarShare = 0.2f;
    private const float NeckShare = 0.3f;
    private const float TweakPause = 0.9f;

    private List<TattooPiece> _pieces = new();
    private (TattooFind Find, TattooSide Side, int Revision)? _seen;
    private (TattooPiece? Piece, TattooSide Side, int Revision, UIBox2i? Box) _cage;
    private TattooGrip? _grip;
    private TattooPiece? _tweaked;
    private float _tweakedAt;

    public TattooPiece? Pick { get; private set; }
    public TattooFind? Hover { get; private set; }
    public IReadOnlyList<TattooPiece> Pieces => _pieces;
    public bool Held => _grip != null;
    public bool Hauling => _grip is { Knob: false, Moved: true };

    private sealed record TattooGrip(bool Knob, TattooPiece Seat, Vector2 Offset, float Size, int Turn, float Angle, float Length)
    {
        public bool Moved { get; init; }
    }

    public void Point(Vector2i? dot) => Hover = dot is { } at && !Busy ? Under(at) : null;

    public void Unpick()
    {
        Pick = null;
        Revision++;
    }

    public bool Grab(Vector2 at, Vector2i dot, bool knob)
    {
        if (Busy)
            return false;
        if (knob && Pick is { } held)
        {
            var seat = Seat(held);
            var arm = at - seat.At;
            Keep();
            _grip = new TattooGrip(true, seat, Vector2.Zero, held.Size, held.Turn, MathF.Atan2(arm.Y, arm.X), MathF.Max(LeastReach, arm.Length()));
            return true;
        }
        if (Under(dot) is not { } find)
        {
            Unpick();
            Hover = null;
            return false;
        }
        Keep();
        if (Take(find) is not { } piece)
        {
            Forget();
            return false;
        }
        Choose(TattooTool.Hand);
        Pick = piece;
        var from = Seat(piece);
        _grip = new TattooGrip(false, from, from.At - at, piece.Size, piece.Turn, 0f, 0f);
        Noise(TattooNoise.Paper);
        return true;
    }

    public void Pull(Vector2 at)
    {
        if (_grip is not { } grip || Pick is not { } piece)
            return;
        if (!grip.Moved)
            _grip = grip = grip with { Moved = true };
        if (grip.Knob)
        {
            var arm = at - grip.Seat.At;
            var turn = Wound((int) MathF.Round(grip.Turn + MathHelper.RadiansToDegrees(MathF.Atan2(arm.Y, arm.X) - grip.Angle)));
            var notch = (int) MathF.Round((float) turn / Notch) * Notch;
            if (Math.Abs(turn - notch) < Magnet)
                turn = Wound(notch);
            var size = Math.Clamp(MathF.Round(grip.Size * arm.Length() / grip.Length / SizeStep) * SizeStep, Smallest, Biggest);
            if (turn != piece.Turn || !MathHelper.CloseTo(size, piece.Size) || piece.Side != Side)
                Remake(piece, piece with { Side = Side, At = grip.Seat.At, Turn = turn, Size = size }, Side);
            return;
        }
        var spot = new Vector2(Snap(at.X + grip.Offset.X, piece.At.X), Snap(at.Y + grip.Offset.Y, piece.At.Y));
        if (spot != piece.At || piece.Side != Side)
            Remake(piece, piece with { Side = Side, At = spot }, Side);

        float Snap(float to, float own) => MathF.Round((to - own) / piece.Cell) * piece.Cell + own;
    }

    public bool Release()
    {
        if (_grip is not { } grip)
            return true;
        _grip = null;
        if (!grip.Moved || Pick is not { } piece)
        {
            Forget();
            return true;
        }
        if (Remake(piece, piece, null).Laid.Count == 0)
        {
            Back();
            Say(Loc.GetString("tattoo-say-back"));
            return false;
        }
        Prune();
        if (!Settle())
            return false;
        Noise(TattooNoise.Drop);
        return true;
    }

    public void Tweak(Func<TattooPiece, TattooPiece> change)
    {
        if (Pick is not { } piece || Busy || _grip != null)
            return;
        if (_tweaked != piece || _clock - _tweakedAt > TweakPause)
            Keep();
        if (Remake(piece, change(piece), null).Laid.Count == 0)
        {
            Back();
            Say(Loc.GetString("tattoo-say-off"));
            return;
        }
        if (!Settle())
            return;
        _tweaked = Pick;
        _tweakedAt = _clock;
    }

    public void Spin(int degrees) => Tweak(piece => piece with { Turn = Wound(piece.Turn + degrees) });

    public void Kill()
    {
        if (Pick is not { } piece || Busy || _grip != null)
            return;
        Keep();
        Unprint(piece);
        _pieces = _pieces.Where(other => other != piece).ToList();
        Pick = null;
        Hover = null;
        Prune();
        Noise(TattooNoise.Wipe);
    }

    public void Clone()
    {
        if (Pick is not { } piece || Busy || _grip != null)
            return;
        Keep();
        var step = new Vector2(piece.At.X > Grid / 2f ? -CopyStep : CopyStep, CopyStep);
        var copy = Print(piece with { At = piece.At + step }, null);
        if (copy.Laid.Count == 0)
        {
            Back();
            Say(Loc.GetString("tattoo-say-no-room"));
            return;
        }
        _pieces = new List<TattooPiece>(_pieces) { copy };
        Pick = copy;
        if (Settle())
            Noise(TattooNoise.Paper);
    }

    public UIBox2i? Cage(TattooPiece piece)
    {
        if (_cage.Piece == piece && _cage.Side == Side && _cage.Revision == Revision)
            return _cage.Box;
        var cells = new List<Vector2i>();
        foreach (var (key, (_, now)) in piece.Laid)
        {
            var (side, cell) = Place(key);
            if (side == Side && Holds(key, now))
                cells.Add(cell);
        }
        _cage = (piece, Side, Revision, Around(cells));
        return _cage.Box;
    }

    public UIBox2i? Cage(TattooFind find)
    {
        return find.Piece is { } piece ? Cage(piece) : Around(find.Cells.Select(Place).Where(place => place.Side == Side).Select(place => place.Cell));
    }

    private static UIBox2i? Around(IEnumerable<Vector2i> cells)
    {
        UIBox2i? box = null;
        foreach (var cell in cells)
        {
            var own = new UIBox2i(cell.X - 1, cell.Y - 1, cell.X + 2, cell.Y + 2);
            box = box is not { } known ? own : new UIBox2i(
                Math.Min(known.Left, own.Left),
                Math.Min(known.Top, own.Top),
                Math.Max(known.Right, own.Right),
                Math.Max(known.Bottom, own.Bottom));
        }
        return box;
    }

    private List<TattooMark> Sticker(TattooPiece piece, TattooSide? only)
    {
        var unit = UnitOf(piece.Cell);
        var at = piece.At / piece.Cell;
        var floor = new Vector2i((int) MathF.Floor(at.X), (int) MathF.Floor(at.Y));
        var (picture, zoom) = piece.Sketch.Cut(piece.Size / piece.Cell);
        var drops = picture.Trace(at - floor, zoom, piece.Turn, piece.Flip);
        var zones = new int[TattooWrap.Zones];
        var all = 0;
        foreach (var drop in drops)
        {
            var zone = _wrap.Zone(Spot(drop), unit);
            if (zone < 0)
                continue;
            zones[zone]++;
            all++;
        }
        var marks = new List<TattooMark>();
        if (all == 0)
            return marks;
        var main = Array.IndexOf(zones, zones.Max());
        var both = main <= TattooWrap.ChestZone && Math.Min(zones[TattooWrap.HeadZone], zones[TattooWrap.ChestZone]) >= all * NeckShare;
        var far = new List<TattooMark>[TattooBody.Sides];
        for (var side = 0; side < far.Length; side++)
            far[side] = new List<TattooMark>();
        foreach (var drop in drops)
        {
            var spot = Spot(drop);
            var from = new Vector2i(spot.X, spot.Y);
            var ink = drop.Speck with { Ink = piece.Ink ?? drop.Speck.Ink };
            var zone = _wrap.Zone(spot, unit);
            if (zone >= 0 && (both || zone > TattooWrap.ChestZone || zone == TattooWrap.HeadZone == (main == TattooWrap.HeadZone)))
                marks.Add(new TattooMark(spot, ink, from, Shut(spot, unit)));
            if (!piece.Wrap)
                continue;
            foreach (var turned in _wrap.Spread(spot, main, both, unit))
                far[(int) turned.Side].Add(new TattooMark(turned, ink, from, Shut(turned, unit)));
        }
        foreach (var group in far)
        {
            if (group.Count == 0 || group.Count < drops.Count * FarShare || group[0].Dot.Side == piece.Side)
                continue;
            if ((group.Max(mark => mark.Dot.X) - group.Min(mark => mark.Dot.X) + 1) * piece.Cell >= LeastFar)
                marks.AddRange(group);
        }
        return only is { } view ? marks.Where(mark => mark.Dot.Side == view).ToList() : marks;

        TattooDot Spot(TattooDrop drop) => new(piece.Side, floor.X + drop.X, floor.Y + drop.Y);
    }

    private TattooPiece Print(TattooPiece piece, TattooSide? only)
    {
        var laid = new Dictionary<int, (byte Was, byte Now)>();
        var inks = new Dictionary<Color, int>();
        var unit = UnitOf(piece.Cell);
        foreach (var mark in Sticker(piece, only))
        {
            if (mark.Shut)
                continue;
            var color = mark.Speck.Ink ?? Ink;
            if (!inks.TryGetValue(color, out var ink))
                inks[color] = ink = InkId(color, true);
            Lay(Pairs(new List<TattooDot> { mark.Dot }, piece.Mirror, unit), TattooSheet.Cell(ink, piece.Density * mark.Speck.Tone), piece.Cell, laid, true);
        }
        return piece with { Laid = laid };
    }

    private void Unprint(TattooPiece piece)
    {
        var above = false;
        var pieces = new List<TattooPiece>();
        foreach (var other in _pieces)
        {
            pieces.Add(above ? Without(other, piece) : other);
            above |= other == piece;
        }
        _pieces = pieces;
        foreach (var (key, (was, now)) in piece.Laid)
        {
            if (Holds(key, now))
                Put(key, was);
        }
    }

    private static TattooPiece Without(TattooPiece piece, TattooPiece gone)
    {
        Dictionary<int, (byte Was, byte Now)>? laid = null;
        foreach (var (key, (was, now)) in gone.Laid)
        {
            if (!piece.Laid.TryGetValue(key, out var own) || own.Was != now)
                continue;
            laid ??= new Dictionary<int, (byte Was, byte Now)>(piece.Laid);
            laid[key] = (was, own.Now);
        }
        return laid == null ? piece : piece with { Laid = laid };
    }

    private TattooPiece Remake(TattooPiece piece, TattooPiece changed, TattooSide? only)
    {
        Unprint(piece);
        var made = Print(changed, only);
        _pieces = _pieces.Where(other => other != piece).Append(made).ToList();
        if (Pick == piece)
            Pick = made;
        Revision++;
        return made;
    }

    private void Prune()
    {
        _pieces = _pieces.Where(piece => piece.Laid.Any(spot => Holds(spot.Key, spot.Value.Now))).ToList();
        if (Pick != null && !_pieces.Contains(Pick))
            Pick = null;
        Revision++;
    }

    private TattooFind? Under(Vector2i dot)
    {
        if (dot.X < 0 || dot.Y < 0 || dot.X >= Dots || dot.Y >= Dots)
            return null;
        Vector2i? best = null;
        var nearest = int.MaxValue;
        for (var y = -Reach; y < Cell + Reach; y++)
        {
            for (var x = -Reach; x < Cell + Reach; x++)
            {
                var cell = dot * Cell + new Vector2i(x, y);
                var distance = Math.Abs(x) + Math.Abs(y);
                if (distance >= nearest || Read(Key(Side, cell), cell) == 0 ||
                    !TattooMask.Holds(Part, Mask.At(Side, cell.X, cell.Y, UnitOf(Fine)), cell.Y / UnitOf(Fine)))
                    continue;
                best = cell;
                nearest = distance;
            }
        }
        if (best is not { } found)
            return null;
        var key = Key(Side, found);
        var value = Read(key, found);
        for (var i = _pieces.Count - 1; i >= 0; i--)
        {
            if (_pieces[i].Laid.TryGetValue(key, out var laid) && laid.Now == value)
                return new TattooFind(_pieces[i], new List<int>());
        }
        if (_seen is { } seen && seen.Side == Side && seen.Revision == Revision && seen.Find.Cells.Contains(key))
            return seen.Find;
        var find = new TattooFind(null, Grow(key));
        _seen = (find, Side, Revision);
        return find;
    }

    private List<int> Grow(int start)
    {
        var busy = new HashSet<int>();
        foreach (var piece in _pieces)
        {
            foreach (var (key, (_, now)) in piece.Laid)
            {
                if (Holds(key, now))
                    busy.Add(key);
            }
        }
        var unit = UnitOf(Fine);
        var seen = new HashSet<int> { start };
        var next = new Queue<int>();
        next.Enqueue(start);
        var cells = new List<int>();
        while (next.TryDequeue(out var key))
        {
            cells.Add(key);
            var (side, cell) = Place(key);
            for (var y = -Gap; y <= Gap; y++)
            {
                for (var x = -Gap; x <= Gap; x++)
                    Add(side, cell + new Vector2i(x, y));
            }
            if (side != Side)
                continue;
            var dot = new TattooDot(side, cell.X, cell.Y);
            foreach (var far in _wrap.Spread(dot, _wrap.Zone(dot, unit), false, unit))
                Add(far.Side, new Vector2i(far.X, far.Y));
        }
        return cells;

        void Add(TattooSide side, Vector2i cell)
        {
            if (cell.X < 0 || cell.Y < 0 || cell.X >= Grid || cell.Y >= Grid)
                return;
            var key = Key(side, cell);
            if (!busy.Contains(key) && Read(key, cell) != 0 && seen.Add(key))
                next.Enqueue(key);
        }
    }

    private TattooPiece? Take(TattooFind find)
    {
        if (find.Piece is not { } piece)
        {
            var loose = Capture(find.Cells);
            if (loose != null)
                _pieces = new List<TattooPiece>(_pieces) { loose };
            return loose;
        }
        var gone = 0;
        var rest = new List<int>();
        foreach (var (key, (_, now)) in piece.Laid)
        {
            if (Holds(key, now))
                rest.Add(key);
            else if (Read(key, Place(key).Cell) == 0)
                gone++;
        }
        if (gone < Holes || Capture(rest) is not { } cut)
            return piece;
        foreach (var key in cut.Laid.Keys.ToArray())
            cut.Laid[key] = piece.Laid[key];
        _pieces = _pieces.Select(other => other == piece ? cut : other).ToList();
        return cut;
    }

    private TattooPiece? Capture(List<int> keys)
    {
        var unit = UnitOf(Fine);
        var mine = keys.Select(Place).Where(place => place.Side == Side).Select(place => place.Cell).ToList();
        if (Around(mine) is not { } box)
            return null;
        var zone = Mostly(Side, mine);
        var middle = new Vector2i((box.Left + box.Right + 1) / 2, (box.Top + box.Bottom + 1) / 2);
        var specks = new Dictionary<Vector2i, TattooSpeck>();
        foreach (var cell in mine)
            Add(cell, Read(Key(Side, cell), cell));
        foreach (var key in keys)
        {
            var (side, cell) = Place(key);
            if (side == Side || _wrap.Zone(new TattooDot(side, cell.X, cell.Y), unit) != zone)
                continue;
            var offsets = _wrap.Offsets(Side, side, zone, unit);
            if (offsets.Count == 0)
                continue;
            var x = offsets.Select(offset => cell.X - offset).MinBy(column => Math.Abs(column - middle.X));
            if (_wrap.Zone(new TattooDot(Side, x, cell.Y), unit) < 0)
                Add(new Vector2i(x, cell.Y), Read(key, cell));
        }
        var reach = specks.Keys.Max(cell => Math.Max(Math.Abs(cell.X - middle.X), Math.Abs(cell.Y - middle.Y))) + 1;
        var plate = new TattooSpeck[reach * 2 * reach * 2];
        foreach (var (cell, speck) in specks)
            plate[(cell.Y - middle.Y + reach) * reach * 2 + cell.X - middle.X + reach] = speck;
        return new TattooPiece(new TattooSketch(new TattooPicture(reach * 2, reach * 2, plate)), Side, middle, Fine)
        {
            Wrap = Wrap,
            Laid = keys.ToDictionary(key => key, key => ((byte) 0, Read(key, Place(key).Cell))),
        };

        void Add(Vector2i cell, byte value)
        {
            if (value != 0)
                specks.TryAdd(cell, new TattooSpeck(Sheet.Inks[TattooSheet.InkOf(value) - 1], TattooSheet.DensityOf(value)));
        }
    }

    private TattooPiece Seat(TattooPiece piece)
    {
        if (piece.Side == Side)
            return piece;
        var there = piece.Laid.Keys.Select(Place).Where(place => place.Side == piece.Side).Select(place => place.Cell).ToList();
        var offsets = there.Count == 0 ? new List<int>() : _wrap.Offsets(piece.Side, Side, Mostly(piece.Side, there), UnitOf(Fine));
        var x = piece.At.X;
        if (offsets.Count > 0)
            x += offsets[0];
        else if (Cage(piece) is { } box)
            x = MathF.Round((box.Left + box.Right) / 2f);
        return piece with { Side = Side, At = new Vector2(x, piece.At.Y) };
    }

    private int Mostly(TattooSide side, List<Vector2i> cells)
    {
        var zones = new int[TattooWrap.Zones];
        foreach (var cell in cells)
        {
            var zone = _wrap.Zone(new TattooDot(side, cell.X, cell.Y), UnitOf(Fine));
            if (zone >= 0)
                zones[zone]++;
        }
        return Array.IndexOf(zones, zones.Max());
    }

    private int Key(TattooSide side, Vector2i cell) => ((int) side * Grid + cell.Y) * Grid + cell.X;

    private (TattooSide Side, Vector2i Cell) Place(int key) => ((TattooSide) (key / Grid / Grid), new Vector2i(key % Grid, key / Grid % Grid));

    private bool Holds(int key, byte value) => Read(key, Place(key).Cell) == value;

    private byte Read(int key, Vector2i cell)
    {
        var side = (TattooSide) (key / Grid / Grid);
        var spot = Mask.At(side, cell.X, cell.Y, UnitOf(Fine));
        return spot >= 0 && Sheet.Faces.TryGetValue((TattooBody.Layers[spot], side), out var face) ? face[cell.Y * Grid + cell.X] : (byte) 0;
    }

    private void Put(int key, byte value)
    {
        var (side, cell) = Place(key);
        var spot = Mask.At(side, cell.X, cell.Y, UnitOf(Fine));
        if (spot < 0)
            return;
        var layer = TattooBody.Layers[spot];
        Sheet.Face(layer, side)[cell.Y * Grid + cell.X] = value;
        Changed.Add(layer);
    }

    public static int Wound(int degrees) => ((degrees % 360) + 540) % 360 - 180;
}
