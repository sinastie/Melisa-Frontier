using System.Linq;
using System.Numerics;
using Content.Shared._Technovoid.Tattoo;
using Content.Shared.Humanoid;

namespace Content.Client._Technovoid.Tattoo.Canvas;

public enum TattooTool : byte
{
    Hand,
    Brush,
    Eraser,
    Fill,
    Picker,
}

public enum TattooNoise : byte
{
    Click,
    Drop,
    Paper,
    Wipe,
    Spray,
}

public sealed partial class TattooCanvas
{
    public const int Coarse = 2;
    public const int Fine = 1;
    public const int Thickest = 8;

    private const float Fading = 1.8f;
    private const float Roundness = 0.3f;

    private readonly TattooLimits _limits;
    private readonly TattooWrap _wrap;
    private float _clock;

    public readonly TattooMask Mask;
    public readonly HashSet<HumanoidVisualLayers> Changed = new();
    public readonly List<(Vector2i Cell, float Born)> Fresh = new();

    public TattooSheet Sheet;
    public TattooPart Part;
    public TattooTool Tool = TattooTool.Brush;
    public TattooPatternPrototype? Pattern;
    public Color Ink = Color.Black;
    public int Cell = Coarse;
    public int Thickness = 3;
    public float Density = 0.9f;
    public bool Mirror;
    public bool Wrap = true;

    public event Action<string>? OnSay;
    public event Action<TattooNoise>? OnNoise;

    public TattooSide Side { get; private set; }
    public int Revision { get; private set; }

    public TattooCanvas(TattooMask mask, TattooLimits limits, TattooPart part, TattooSheet? sheet)
    {
        Mask = mask;
        Part = part;
        _limits = limits;
        _wrap = new TattooWrap(mask);
        Sheet = sheet ?? new TattooSheet(limits.Grid);
        Changed.UnionWith(TattooBody.Layers);
    }

    public int Grid => _limits.Grid;
    public int Dots => Grid / Cell;
    public int Unit => UnitOf(Cell);
    public float FreshAge(float born) => (_clock - born) / Fading;
    public int MostPoints => _limits.Cells;
    public int MostInks => _limits.Inks;
    public int Points => Sheet.Faces.Values.Sum(face => face.Count(cell => cell != 0));
    public int Inks => Used().Count;

    public string? Refusal(Vector2i dot)
    {
        var spot = Mask.At(Side, dot.X, dot.Y, Unit);
        return spot switch
        {
            TattooMask.Bare => Loc.GetString("tattoo-say-off"),
            TattooMask.Hair => Loc.GetString("tattoo-say-hair"),
            TattooMask.Eyes => Loc.GetString("tattoo-say-eyes"),
            TattooMask.Hidden => Loc.GetString("tattoo-say-hidden"),
            _ => Open(dot) ? null : Loc.GetString("tattoo-say-locked", ("part", Loc.GetString(Part.Name))),
        };
    }

    public bool Open(Vector2i dot) => TattooMask.Holds(Part, Mask.At(Side, dot.X, dot.Y, Unit), dot.Y / Unit);

    public bool Turn(TattooSide side)
    {
        if (Busy || Painting || _grip is { Knob: true })
            return false;
        Side = side;
        Fresh.Clear();
        Hover = null;
        if (_grip is { } grip)
            _grip = grip with { Offset = Vector2.Zero, Moved = true };
        Revision++;
        return true;
    }

    private int UnitOf(int cell) => Grid / cell / TattooBody.Pixels;

    private bool Shut(TattooDot dot, int unit) => !TattooMask.Holds(Part, _wrap.Owner(dot, unit), dot.Y / unit);

    public byte At(TattooSide side, Vector2i dot)
    {
        var spot = Mask.At(side, dot.X, dot.Y, Unit);
        return spot >= 0 && Sheet.Faces.TryGetValue((TattooBody.Layers[spot], side), out var face) ? face[(dot.Y * Grid + dot.X) * Cell] : (byte) 0;
    }

    public Color? Picked(Vector2i dot)
    {
        var cell = At(Side, dot);
        return cell == 0 ? null : Sheet.Inks[TattooSheet.InkOf(cell) - 1];
    }

    public static bool InBrush(int thickness, int x, int y)
    {
        if (x < 0 || y < 0 || x >= thickness || y >= thickness)
            return false;
        if (thickness <= 2)
            return true;
        var radius = thickness / 2f;
        var dx = x + 0.5f - radius;
        var dy = y + 0.5f - radius;
        return dx * dx + dy * dy <= radius * radius + Roundness;
    }

    private (bool Hit, string? Refusal) Stroke(Vector2i from, Vector2i to)
    {
        var steps = Math.Max(Math.Max(Math.Abs(to.X - from.X), Math.Abs(to.Y - from.Y)), 1);
        var ink = Tool == TattooTool.Eraser ? 0 : InkId();
        var hit = false;
        string? refusal = null;
        for (var i = from == to ? steps : 1; i <= steps; i++)
        {
            var at = new Vector2i(
                (int) MathF.Round(from.X + (to.X - from.X) * (float) i / steps),
                (int) MathF.Round(from.Y + (to.Y - from.Y) * (float) i / steps));
            hit |= Dab(at, ink, ref refusal);
        }
        return (hit, refusal);
    }

    private bool Dab(Vector2i at, int ink, ref string? refusal)
    {
        var spots = new List<(Vector2i Dot, float Tone)>();
        var over = new List<Vector2i>();
        Vector2i? middle = null;
        for (var y = 0; y < Thickness; y++)
        {
            for (var x = 0; x < Thickness; x++)
            {
                if (!InBrush(Thickness, x, y))
                    continue;
                var dot = new Vector2i(at.X - Thickness / 2 + x, at.Y - Thickness / 2 + y);
                if (dot.X < 0 || dot.Y < 0 || dot.X >= Dots || dot.Y >= Dots)
                    continue;
                if (!Open(dot))
                {
                    if (dot == at)
                        refusal = Refusal(dot);
                    else if (Wrap && Tool == TattooTool.Brush && Mask.At(Side, dot.X, dot.Y, Unit) == TattooMask.Bare)
                        over.Add(dot);
                    continue;
                }
                if (middle == null || dot == at)
                    middle = dot;
                var tone = Tone(dot);
                if (tone > 0f)
                    spots.Add((dot, tone));
            }
        }
        if (middle is not { } core)
            return false;
        if (spots.Count == 0)
            spots.Add((core, 1f));
        foreach (var (dot, tone) in spots)
            Lay(Twins(dot), Value(ink, tone), Cell);
        var zone = _wrap.Zone(new TattooDot(Side, core.X, core.Y), Unit);
        foreach (var dot in over)
        {
            var tone = Tone(dot);
            if (tone <= 0f)
                continue;
            var far = _wrap.Spread(new TattooDot(Side, dot.X, dot.Y), zone, false, Unit);
            far.RemoveAll(spot => Shut(spot, Unit));
            Lay(Pairs(far, Mirror, Unit), Value(ink, tone), Cell);
        }
        return true;

        float Tone(Vector2i dot) => Tool == TattooTool.Eraser || Thickness == 1 ? 1f : Texture(dot);
    }

    private byte Value(int ink, float tone) => ink == 0 ? (byte) 0 : TattooSheet.Cell(ink, Density * tone);

    private float Texture(Vector2i dot)
    {
        if (Pattern is not { } pattern)
            return 1f;
        var row = pattern.Rows[dot.Y % pattern.Rows.Count];
        return TattooTone.Of(row[dot.X % row.Length]);
    }

    private List<TattooDot> Twins(Vector2i dot)
    {
        var own = new TattooDot(Side, dot.X, dot.Y);
        var dots = new List<TattooDot> { own };
        if (Wrap)
            dots.AddRange(_wrap.Spread(own, _wrap.Zone(own, Unit), false, Unit));
        return Pairs(dots, Mirror, Unit);
    }

    private List<TattooDot> Pairs(List<TattooDot> dots, bool mirror, int unit)
    {
        if (!mirror)
            return dots;
        foreach (var dot in dots.ToArray())
        {
            if (_wrap.Twin(dot, unit) is { } twin)
                dots.Add(twin);
        }
        return dots;
    }

    private void Lay(List<TattooDot> dots, byte value, int size, Dictionary<int, (byte Was, byte Now)>? laid = null, bool quiet = false)
    {
        var unit = UnitOf(size);
        foreach (var dot in dots)
        {
            var spot = Mask.At(dot.Side, dot.X, dot.Y, unit);
            if (spot < 0)
                continue;
            var layer = TattooBody.Layers[spot];
            var face = Sheet.Face(layer, dot.Side);
            for (var i = 0; i < size * size; i++)
            {
                var cell = new Vector2i(dot.X * size + i % size, dot.Y * size + i / size);
                ref var own = ref face[cell.Y * Grid + cell.X];
                if (laid != null)
                {
                    var key = Key(dot.Side, cell);
                    laid[key] = (laid.TryGetValue(key, out var known) ? known.Was : own, value);
                }
                if (own == value)
                    continue;
                own = value;
                Changed.Add(layer);
                if (value != 0 && !quiet && dot.Side == Side)
                    Fresh.Add((cell, _clock));
            }
        }
    }

    public bool Wipe()
    {
        Finish();
        Keep();
        var step = Grid / TattooBody.Pixels;
        var wiped = false;
        foreach (var ((layer, side), face) in Sheet.Faces)
        {
            if (!Part.Layers.Contains(layer) || Part.Side is { } only && only != side)
                continue;
            for (var i = 0; i < face.Length; i++)
            {
                if (face[i] == 0 || !Part.Holds(i / Grid / step))
                    continue;
                face[i] = 0;
                wiped = true;
                Changed.Add(layer);
            }
        }
        if (wiped)
        {
            Prune();
            Noise(TattooNoise.Wipe);
            return true;
        }
        Forget();
        Say(Loc.GetString("tattoo-say-empty"));
        return false;
    }

    private int InkId() => InkId(Ink, false);

    private int InkId(Color color, bool quiet)
    {
        var ink = color.WithAlpha(1f);
        var own = Sheet.Inks.FindIndex(known => Far(known, ink) == 0);
        if (own >= 0)
            return own + 1;
        if (Sheet.Inks.Count < _limits.Inks)
        {
            Sheet.Inks.Add(ink);
            return Sheet.Inks.Count;
        }
        var used = Used();
        foreach (var piece in _pieces)
        {
            foreach (var (was, now) in piece.Laid.Values)
            {
                used.Add(TattooSheet.InkOf(was));
                used.Add(TattooSheet.InkOf(now));
            }
        }
        for (var i = 0; i < Sheet.Inks.Count; i++)
        {
            if (used.Contains(i + 1))
                continue;
            Sheet.Inks[i] = ink;
            return i + 1;
        }
        if (!quiet)
            Say(Loc.GetString("tattoo-say-inks", ("count", _limits.Inks)));
        var near = 0;
        for (var i = 1; i < Sheet.Inks.Count; i++)
        {
            if (Far(Sheet.Inks[i], ink) < Far(Sheet.Inks[near], ink))
                near = i;
        }
        return near + 1;
    }

    private HashSet<int> Used()
    {
        var used = new HashSet<int>();
        foreach (var face in Sheet.Faces.Values)
        {
            foreach (var cell in face)
            {
                if (cell != 0)
                    used.Add(TattooSheet.InkOf(cell));
            }
        }
        return used;
    }

    private static int Far(Color a, Color b)
    {
        var red = a.RByte - b.RByte;
        var green = a.GByte - b.GByte;
        var blue = a.BByte - b.BByte;
        return red * red + green * green + blue * blue;
    }

    private void Say(string text) => OnSay?.Invoke(text);

    private void Noise(TattooNoise noise) => OnNoise?.Invoke(noise);
}
