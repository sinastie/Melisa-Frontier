using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client._LuaM.UserInterface.Hud;

public sealed class HudSlantedBars : Control
{
    private readonly List<Vector2> _tris = new();

    public int BarCount { get; set; } = 3;
    public Color BarColor { get; set; } = Color.FromHex("#3A4B57");
    public Color? MiddleColor { get; set; }
    public float Slant { get; set; } = 0.58f;

    public HudSlantedBars()
    {
        MouseFilter = MouseFilterMode.Ignore;
        MinSize = new Vector2(34, 14);
        VerticalAlignment = VAlignment.Center;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (PixelSize.X <= 2 || PixelSize.Y <= 2 || BarCount <= 0)
            return;

        var h = (float) PixelSize.Y;
        var slant = h * Slant;
        var avail = MathF.Max(1f, PixelSize.X - slant);
        var step = avail / BarCount;
        var barW = MathF.Max(2f, step * 0.62f);

        for (var i = 0; i < BarCount; i++)
        {
            var x0 = i * step;
            var color = MiddleColor != null && i == BarCount / 2 ? MiddleColor.Value : BarColor;
            _tris.Clear();
            var bl = new Vector2(x0, h);
            var tl = new Vector2(x0 + slant, 0);
            var tr = new Vector2(x0 + slant + barW, 0);
            var br = new Vector2(x0 + barW, h);
            _tris.Add(bl);
            _tris.Add(tl);
            _tris.Add(tr);
            _tris.Add(bl);
            _tris.Add(tr);
            _tris.Add(br);
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _tris, StyleBoxHud.Flat(color));
        }
    }
}

public sealed class HudLedTriplet : Control
{
    public Color ActiveColor { get; set; } = Color.FromHex("#6B7D8A");
    public Color DimColor { get; set; } = Color.FromHex("#394854");

    public HudLedTriplet()
    {
        MouseFilter = MouseFilterMode.Ignore;
        MinSize = new Vector2(26, 8);
        VerticalAlignment = VAlignment.Center;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (PixelSize.X <= 2 || PixelSize.Y <= 2)
            return;

        var s = MathF.Min(PixelSize.Y, (PixelSize.X - 8f) / 3f);
        if (s < 2f)
            return;

        var gap = (PixelSize.X - s * 3f) / 2f;
        var top = (PixelSize.Y - s) / 2f;
        for (var i = 0; i < 3; i++)
        {
            var x = i * (s + gap);
            handle.DrawRect(new UIBox2(x, top, x + s, top + s), i == 0 ? ActiveColor : DimColor);
        }
    }
}

public sealed class StyleBoxTrapezoid : StyleBox
{
    private readonly List<Vector2> _tris = new();
    private readonly Vector2[] _pts = new Vector2[8];
    private readonly Vector2[] _outer = new Vector2[8];
    private readonly Vector2[] _inner = new Vector2[8];

    public Color BackgroundColor { get; set; } = Color.FromHex("#11171DD9");
    public Color BorderColor { get; set; } = Color.FromHex("#3A4C59D0");
    public Color InnerColor { get; set; } = Color.FromHex("#1F2B3490");
    public Color? TopHighlightColor { get; set; }
    public float CutTopLeft { get; set; }
    public float CutTopRight { get; set; }
    public float CutBottomRight { get; set; }
    public float CutBottomLeft { get; set; }
    public float BorderThickness { get; set; } = 1f;
    public bool Double { get; set; }

    public StyleBoxTrapezoid()
    {
        SetContentMarginOverride(Margin.Horizontal, 12);
        SetContentMarginOverride(Margin.Vertical, 7);
    }

    public void Render(DrawingHandleScreen handle, UIBox2 box, float uiScale)
    {
        DoDraw(handle, box, uiScale);
    }

    protected override void DoDraw(DrawingHandleScreen handle, UIBox2 box, float uiScale)
    {
        box = new UIBox2(MathF.Round(box.Left), MathF.Round(box.Top), MathF.Round(box.Right), MathF.Round(box.Bottom));
        var t = MathF.Max(1f, MathF.Round(BorderThickness * uiScale));
        if (box.Width < 4 * t || box.Height < 4 * t)
            return;

        if (BackgroundColor.A > 0)
        {
            var count = BuildPolygon(box, t, uiScale, _pts);
            if (count >= 3)
            {
                _tris.Clear();
                for (var i = 1; i < count - 1; i++)
                {
                    _tris.Add(_pts[0]);
                    _tris.Add(_pts[i]);
                    _tris.Add(_pts[i + 1]);
                }
                handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _tris, StyleBoxHud.Flat(BackgroundColor));
            }
        }

        DrawRing(handle, box, 0f, t, uiScale, BorderColor);
        if (Double)
            DrawRing(handle, box, t + MathF.Round(2f * uiScale), 1f, uiScale, InnerColor);

        if (TopHighlightColor is { } hi)
        {
            var tl = MathF.Round(CutTopLeft * uiScale);
            var tr = MathF.Round(CutTopRight * uiScale);
            var x0 = box.Left + tl + t;
            var x1 = box.Right - tr - t;
            if (x1 > x0)
                handle.DrawRect(new UIBox2(x0, box.Top, x1, box.Top + t), hi);
        }
    }

    private void DrawRing(DrawingHandleScreen handle, UIBox2 box, float inset, float width, float uiScale, Color color)
    {
        var n0 = BuildPolygon(box, inset, uiScale, _outer);
        var n1 = BuildPolygon(box, inset + width, uiScale, _inner);
        if (n0 != 8 || n1 != 8)
            return;

        _tris.Clear();
        for (var i = 0; i < 8; i++)
        {
            var j = (i + 1) % 8;
            _tris.Add(_outer[i]);
            _tris.Add(_outer[j]);
            _tris.Add(_inner[j]);
            _tris.Add(_outer[i]);
            _tris.Add(_inner[j]);
            _tris.Add(_inner[i]);
        }
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _tris, StyleBoxHud.Flat(color));
    }

    private int BuildPolygon(UIBox2 box, float inset, float uiScale, Vector2[] p)
    {
        var l = box.Left + inset;
        var t = box.Top + inset;
        var r = box.Right - inset;
        var b = box.Bottom - inset;
        var w = r - l;
        var h = b - t;
        if (w <= 1f || h <= 1f)
            return 0;

        var lim = MathF.Min(w, h) * 0.48f;
        var ctl = CutTopLeft > 0 ? MathF.Min(lim, MathF.Max(0f, CutTopLeft * uiScale - inset * 0.414f)) : 0f;
        var ctr = CutTopRight > 0 ? MathF.Min(lim, MathF.Max(0f, CutTopRight * uiScale - inset * 0.414f)) : 0f;
        var cbr = CutBottomRight > 0 ? MathF.Min(lim, MathF.Max(0f, CutBottomRight * uiScale - inset * 0.414f)) : 0f;
        var cbl = CutBottomLeft > 0 ? MathF.Min(lim, MathF.Max(0f, CutBottomLeft * uiScale - inset * 0.414f)) : 0f;

        p[0] = new Vector2(l + ctl, t);
        p[1] = new Vector2(r - ctr, t);
        p[2] = new Vector2(r, t + ctr);
        p[3] = new Vector2(r, b - cbr);
        p[4] = new Vector2(r - cbr, b);
        p[5] = new Vector2(l + cbl, b);
        p[6] = new Vector2(l, b - cbl);
        p[7] = new Vector2(l, t + ctl);
        return 8;
    }
}

public sealed class StyleBoxSteelPlate : StyleBox
{
    private readonly StyleBoxTrapezoid _plate = new();

    public Color FaceColor { get; set; } = Color.FromHex("#A5B3BC");
    public Color RimColor { get; set; } = Color.FromHex("#CFDCE4");
    public Color SlotColor { get; set; } = Color.FromHex("#1A232B");
    public float Chamfer { get; set; } = 6f;
    public bool LeftSlot { get; set; } = true;

    public StyleBoxSteelPlate()
    {
        SetContentMarginOverride(Margin.Horizontal, 18);
        SetContentMarginOverride(Margin.Vertical, 8);
    }

    public void Render(DrawingHandleScreen handle, UIBox2 box, float uiScale)
    {
        DoDraw(handle, box, uiScale);
    }

    protected override void DoDraw(DrawingHandleScreen handle, UIBox2 box, float uiScale)
    {
        _plate.BackgroundColor = FaceColor;
        _plate.BorderColor = RimColor;
        _plate.InnerColor = Color.FromHex("#7B8B96");
        _plate.TopHighlightColor = Color.FromHex("#E4EEF5");
        _plate.CutTopLeft = Chamfer;
        _plate.CutTopRight = Chamfer;
        _plate.CutBottomRight = Chamfer;
        _plate.CutBottomLeft = Chamfer;
        _plate.Double = true;
        _plate.Render(handle, box, uiScale);

        if (!LeftSlot)
            return;

        var padY = MathF.Round(10f * uiScale);
        var x0 = box.Left + MathF.Round(8f * uiScale);
        var slotW = MathF.Max(2f, MathF.Round(3f * uiScale));
        if (box.Bottom - padY > box.Top + padY && x0 + slotW < box.Right)
            handle.DrawRect(new UIBox2(x0, box.Top + padY, x0 + slotW, box.Bottom - padY), SlotColor);
    }
}
