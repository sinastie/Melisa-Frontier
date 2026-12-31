using System.Linq;
using System.Numerics;
using Content.Shared._Technovoid.Tattoo;

namespace Content.Client._Technovoid.Tattoo.Canvas;

public sealed partial class TattooCanvas
{
    private const float PaperTime = 0.18f;
    private const float StampStep = 0.002f;
    private const float StampShortest = 0.6f;
    private const float StampLongest = 2.2f;
    private const float FillStep = 0.00075f;
    private const float FillShortest = 0.35f;
    private const float FillLongest = 1.5f;

    private readonly List<(TattooDot Dot, float Tone)> _job = new();
    private readonly Dictionary<TattooStampPrototype, TattooSketch> _sketches = new();
    private ((Vector2i At, TattooSide Side, TattooPart Part, int Cell, bool Wrap), (TattooStampPrototype Stamp, float Size, int Turn, bool Flip))? _shown;
    private List<TattooMark> _preview = new();
    private TattooPiece? _printing;
    private bool _again;
    private int _done;
    private int _ink;
    private float _spent;
    private float _length;
    private Vector2i _last;
    private bool _marked;

    public TattooStampPrototype? Stamp;
    public float StampSize = 1f;
    public int StampTurn;
    public bool StampFlip;

    public bool Painting { get; private set; }
    public bool Busy => _done < _job.Count;
    public bool Working => Busy && _spent > 0f;
    public Vector2i? Needle { get; private set; }

    public bool Touch(Vector2i dot)
    {
        if (Tool == TattooTool.Brush && Points >= _limits.Cells)
        {
            Say(Loc.GetString("tattoo-say-full"));
            return false;
        }
        Keep();
        Painting = true;
        _marked = false;
        _last = dot;
        return Drag(dot);
    }

    public bool Drag(Vector2i dot)
    {
        var (hit, refusal) = Stroke(_last, dot);
        _last = dot;
        _marked |= hit;
        if (!hit && refusal != null && Mask.At(Side, dot.X, dot.Y, Unit) != TattooMask.Bare)
            Say(refusal);
        return hit;
    }

    public bool Lift()
    {
        if (!Painting)
            return true;
        Painting = false;
        if (_marked)
        {
            Prune();
            return Settle();
        }
        Forget();
        return true;
    }

    public bool Finish()
    {
        if (Painting)
            return Lift();
        if (_grip != null)
            return Release();
        return !Busy || Advance(_job.Count);
    }

    public void Work(float seconds)
    {
        _clock += seconds;
        Fresh.RemoveAll(spot => _clock - spot.Born >= Fading);
        if (!Busy)
            return;
        _spent += seconds;
        if (_spent > 0f)
            Advance(Math.Min(_job.Count, (int) MathF.Ceiling(_spent / _length * _job.Count)));
    }

    private bool Advance(int goal)
    {
        for (; _done < goal; _done++)
        {
            var (dot, tone) = _job[_done];
            Lay(Pairs(new List<TattooDot> { dot }, Mirror, Unit), Value(_ink, tone), Cell, _printing?.Laid);
            if (dot.Side == Side)
                Needle = new Vector2i(dot.X, dot.Y);
        }
        if (Busy)
            return true;
        var piece = _printing;
        Drop();
        if (!Settle())
            return false;
        if (piece == null)
        {
            Prune();
            return true;
        }
        _pieces = new List<TattooPiece>(_pieces) { piece };
        Revision++;
        if (_again)
            return true;
        Choose(TattooTool.Hand);
        Pick = piece;
        return true;
    }

    private void Drop()
    {
        _job.Clear();
        _done = 0;
        _printing = null;
        Needle = null;
    }

    public void Choose(TattooTool tool)
    {
        Tool = tool;
        Stamp = null;
        Pick = null;
        Hover = null;
        Revision++;
    }

    public void Take(TattooStampPrototype? stamp)
    {
        Stamp = Stamp == stamp ? null : stamp;
        Pick = null;
        Hover = null;
        Revision++;
    }

    public List<TattooMark> Preview(Vector2i at)
    {
        if (Stamp is not { } stamp)
            return new List<TattooMark>();
        var key = ((at, Side, Part, Cell, Wrap), (stamp, StampSize, StampTurn, StampFlip));
        if (_shown == key)
            return _preview;
        _shown = key;
        return _preview = Sticker(Stamped(stamp, at), Side);
    }

    private TattooPiece Stamped(TattooStampPrototype stamp, Vector2i at)
    {
        if (!_sketches.TryGetValue(stamp, out var sketch))
            _sketches[stamp] = sketch = TattooSketch.Read(stamp);
        var (picture, zoom) = sketch.Cut(StampSize / Cell);
        var middle = new Vector2(at.X + Half(picture.Width * zoom), at.Y + Half(picture.Height * zoom)) * Cell;
        return new TattooPiece(sketch, Side, middle, Cell)
        {
            Size = StampSize,
            Turn = StampTurn,
            Flip = StampFlip,
            Ink = Ink,
            Density = Density,
            Mirror = Mirror,
            Wrap = Wrap,
        };

        static float Half(float length) => length % 2f < 1f ? 0f : 0.5f;
    }

    public bool Print(Vector2i at, bool again = false)
    {
        if (Stamp is not { } stamp)
            return false;
        var piece = Stamped(stamp, at);
        var marks = Sticker(piece, null).Where(mark => !mark.Shut).ToList();
        var here = marks.Count(mark => mark.Dot.Side == Side);
        if (here == 0)
        {
            Say(Loc.GetString("tattoo-say-stamp-off"));
            return false;
        }
        var dots = marks
            .OrderBy(Column)
            .ThenBy(mark => Column(mark) % 2 == 0 ? mark.From.Y : -mark.From.Y)
            .Select(mark => (mark.Dot, mark.Speck.Tone))
            .ToList();
        Begin(dots, Math.Clamp(here * Cell * Cell * StampStep, StampShortest, StampLongest), PaperTime);
        _printing = piece;
        _again = again;
        Noise(TattooNoise.Paper);
        return true;

        int Column(TattooMark mark) => (int) MathF.Floor((float) mark.From.X / Unit);
    }

    public bool Flood(Vector2i at)
    {
        if (Refusal(at) is { } refusal)
        {
            Say(refusal);
            return false;
        }
        var start = new TattooDot(Side, at.X, at.Y);
        var owner = _wrap.Owner(start, Unit);
        var under = At(Side, at);
        var seen = new HashSet<TattooDot> { start };
        var next = new Queue<TattooDot>();
        next.Enqueue(start);
        var dots = new List<(TattooDot Dot, float Tone)>();
        var here = 0;
        while (next.TryDequeue(out var dot))
        {
            if (dot.Side == Side)
                here++;
            var tone = Texture(new Vector2i(dot.X, dot.Y));
            if (tone > 0f)
                dots.Add((dot, tone));
            Reach(dot with { X = dot.X - 1 });
            Reach(dot with { X = dot.X + 1 });
            Reach(dot with { Y = dot.Y - 1 });
            Reach(dot with { Y = dot.Y + 1 });
            if (!Wrap)
                continue;
            foreach (var far in _wrap.Spread(dot, _wrap.Zone(dot, Unit), false, Unit))
                Reach(far);
        }
        if (dots.Count == 0)
            dots.Add((start, 1f));
        Begin(dots, Math.Clamp(here * Cell * Cell * FillStep, FillShortest, FillLongest), 0f);
        return true;

        void Reach(TattooDot dot)
        {
            if (_wrap.Owner(dot, Unit) == owner && !Shut(dot, Unit) && At(dot.Side, new Vector2i(dot.X, dot.Y)) == under && seen.Add(dot))
                next.Enqueue(dot);
        }
    }

    private void Begin(List<(TattooDot Dot, float Tone)> dots, float length, float delay)
    {
        Keep();
        _ink = InkId();
        Drop();
        _job.AddRange(dots);
        _spent = -delay;
        _length = length;
    }
}
