using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._LuaM.UserInterface.Hud;

public enum HudIconKind : byte
{
    Power,
    Gear,
    Help,
    Vote,
    Close,
    Dice,
    RotateLeft,
    RotateRight,
    More,
    Rules,
    Stats,
    Notes,
    Reset,
    Shirt,
    Person,
    Briefcase,
    Star,
    Flag,
    Palette,
    Book,
    Globe,
    Group,
    Eye,
    ChevronRight,
    ChevronUp,
    ChevronDown,
    Monitor,
    ShieldLogo,
    Signal,
    Swap,
    Move,
    Brush,
    Eraser,
    Fill,
    Picker,
    Sound,
    Muted,
    Crate,
    Tile,
    Decal,
    Bolt,
    Wall,
    Mix,
    Sew,
    Pen,
    Fold,
    Unfold,
    Closer,
    Farther,
    Locate,
}

public sealed class HudIcon : Control
{
    private const float Grid = 24f;

    private readonly List<Vector2> _tris = new();
    private float _scale;
    private Vector2 _origin;

    public HudIconKind Kind { get; set; }
    public float Stroke { get; set; } = 2.2f;
    public Color? IconColor { get; set; }
    public Color HoverColor { get; set; } = HudPalette.Fg;

    public HudIcon()
    {
        MouseFilter = MouseFilterMode.Ignore;
        MinSize = new Vector2(20, 20);
        HorizontalAlignment = HAlignment.Center;
        VerticalAlignment = VAlignment.Center;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var size = MathF.Min(PixelSize.X, PixelSize.Y);
        _scale = size / Grid;
        _origin = new Vector2((PixelSize.X - size) / 2f, (PixelSize.Y - size) / 2f);
        _tris.Clear();

        BuildShape();

        var button = Parent as BaseButton;
        var color = IconColor ?? HudPalette.Text;
        if (button is { Disabled: true })
            color = HudPalette.TextDim;
        else if (button is { IsHovered: true } || button?.DrawMode == BaseButton.DrawModeEnum.Pressed)
            color = IconColor == null ? HoverColor : color;

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _tris, StyleBoxHud.Flat(color));
    }

    private void BuildShape()
    {
        switch (Kind)
        {
            case HudIconKind.Power:
                Arc(new Vector2(12, 13), 7.5f, -55, 235);
                Line(new Vector2(12, 3), new Vector2(12, 12));
                break;
            case HudIconKind.Gear:
                Arc(new Vector2(12, 12), 6.2f, 0, 360);
                Arc(new Vector2(12, 12), 2.2f, 0, 360, 1.8f);
                for (var i = 0; i < 8; i++)
                {
                    var a = MathF.PI / 4 * i;
                    var dir = new Vector2(MathF.Cos(a), MathF.Sin(a));
                    Line(new Vector2(12, 12) + dir * 6.5f, new Vector2(12, 12) + dir * 9.8f, 2.8f);
                }
                break;
            case HudIconKind.Help:
                Arc(new Vector2(12, 12), 9.5f, 0, 360, 1.8f);
                Arc(new Vector2(12, 9.6f), 3.2f, 170, 405);
                Line(new Vector2(12 + 3.2f * MathF.Cos(Deg(45)), 9.6f + 3.2f * MathF.Sin(Deg(45))), new Vector2(12, 14.2f));
                AddRect(new Vector2(10.9f, 16.4f), new Vector2(13.1f, 18.6f));
                break;
            case HudIconKind.Vote:
                Box(new Vector2(4, 12), new Vector2(20, 21));
                Line(new Vector2(8, 12), new Vector2(8, 4));
                Line(new Vector2(8, 4), new Vector2(16, 4));
                Line(new Vector2(16, 4), new Vector2(16, 12));
                Line(new Vector2(9.5f, 8), new Vector2(11.5f, 10), 1.8f);
                Line(new Vector2(11.5f, 10), new Vector2(14.8f, 6), 1.8f);
                break;
            case HudIconKind.Closer:
                Line(new Vector2(12, 5), new Vector2(12, 19));
                Line(new Vector2(5, 12), new Vector2(19, 12));
                break;
            case HudIconKind.Farther:
                Line(new Vector2(5, 12), new Vector2(19, 12));
                break;
            case HudIconKind.Locate:
                Box(new Vector2(8, 8), new Vector2(16, 16));
                Line(new Vector2(12, 2), new Vector2(12, 6));
                Line(new Vector2(12, 18), new Vector2(12, 22));
                Line(new Vector2(2, 12), new Vector2(6, 12));
                Line(new Vector2(18, 12), new Vector2(22, 12));
                break;
            case HudIconKind.Close:
                Line(new Vector2(6, 6), new Vector2(18, 18), 2.6f);
                Line(new Vector2(18, 6), new Vector2(6, 18), 2.6f);
                break;
            case HudIconKind.Dice:
                Box(new Vector2(4, 4), new Vector2(20, 20));
                AddRect(new Vector2(7.5f, 7.5f), new Vector2(10, 10));
                AddRect(new Vector2(14, 14), new Vector2(16.5f, 16.5f));
                AddRect(new Vector2(14, 7.5f), new Vector2(16.5f, 10));
                AddRect(new Vector2(7.5f, 14), new Vector2(10, 16.5f));
                break;
            case HudIconKind.RotateLeft:
            case HudIconKind.Reset:
                Arc(new Vector2(12, 12), 7.5f, 200, 470);
                Line(new Vector2(4.2f, 4.5f), new Vector2(4.6f, 10.2f));
                Line(new Vector2(4.6f, 10.2f), new Vector2(10.2f, 9.4f));
                break;
            case HudIconKind.RotateRight:
                Arc(new Vector2(12, 12), 7.5f, -290, -20);
                Line(new Vector2(19.8f, 4.5f), new Vector2(19.4f, 10.2f));
                Line(new Vector2(19.4f, 10.2f), new Vector2(13.8f, 9.4f));
                break;
            case HudIconKind.More:
                AddRect(new Vector2(4, 10.5f), new Vector2(7, 13.5f));
                AddRect(new Vector2(10.5f, 10.5f), new Vector2(13.5f, 13.5f));
                AddRect(new Vector2(17, 10.5f), new Vector2(20, 13.5f));
                break;
            case HudIconKind.Rules:
                Box(new Vector2(5, 3), new Vector2(19, 21));
                Line(new Vector2(8.5f, 8), new Vector2(15.5f, 8), 1.8f);
                Line(new Vector2(8.5f, 12), new Vector2(15.5f, 12), 1.8f);
                Line(new Vector2(8.5f, 16), new Vector2(13, 16), 1.8f);
                break;
            case HudIconKind.Stats:
                Line(new Vector2(3, 20.5f), new Vector2(21, 20.5f));
                AddRect(new Vector2(5, 12), new Vector2(8, 19));
                AddRect(new Vector2(10.5f, 5), new Vector2(13.5f, 19));
                AddRect(new Vector2(16, 9), new Vector2(19, 19));
                break;
            case HudIconKind.Notes:
                Box(new Vector2(3.5f, 4), new Vector2(20.5f, 16));
                Line(new Vector2(7, 16), new Vector2(7, 20.5f));
                Line(new Vector2(7, 20.5f), new Vector2(11.5f, 16));
                Line(new Vector2(12, 7.5f), new Vector2(12, 10.5f), 2f);
                AddRect(new Vector2(11, 12), new Vector2(13, 14));
                break;
            case HudIconKind.Person:
                Arc(new Vector2(12, 8), 3.8f, 0, 360);
                Arc(new Vector2(12, 21), 7.5f, 200, 340);
                break;
            case HudIconKind.Briefcase:
                Box(new Vector2(3.5f, 8), new Vector2(20.5f, 20));
                Line(new Vector2(9, 8), new Vector2(9, 4.5f));
                Line(new Vector2(9, 4.5f), new Vector2(15, 4.5f));
                Line(new Vector2(15, 4.5f), new Vector2(15, 8));
                Line(new Vector2(3.5f, 13), new Vector2(20.5f, 13), 1.6f);
                break;
            case HudIconKind.Star:
                for (var i = 0; i < 5; i++)
                {
                    var a0 = Deg(-90 + 144 * i);
                    var a1 = Deg(-90 + 144 * (i + 1));
                    Line(new Vector2(12 + 9 * MathF.Cos(a0), 12.5f + 9 * MathF.Sin(a0)), new Vector2(12 + 9 * MathF.Cos(a1), 12.5f + 9 * MathF.Sin(a1)), 1.7f);
                }
                break;
            case HudIconKind.Flag:
                Line(new Vector2(5, 3), new Vector2(5, 21.5f));
                Line(new Vector2(5, 4.5f), new Vector2(19, 4.5f));
                Line(new Vector2(19, 4.5f), new Vector2(15.5f, 8.5f));
                Line(new Vector2(15.5f, 8.5f), new Vector2(19, 12.5f));
                Line(new Vector2(19, 12.5f), new Vector2(5, 12.5f));
                break;
            case HudIconKind.Book:
                Line(new Vector2(12, 6), new Vector2(12, 20));
                Line(new Vector2(12, 6), new Vector2(4, 4.5f));
                Line(new Vector2(4, 4.5f), new Vector2(4, 18.5f));
                Line(new Vector2(4, 18.5f), new Vector2(12, 20));
                Line(new Vector2(12, 6), new Vector2(20, 4.5f));
                Line(new Vector2(20, 4.5f), new Vector2(20, 18.5f));
                Line(new Vector2(20, 18.5f), new Vector2(12, 20));
                break;
            case HudIconKind.Palette:
                Arc(new Vector2(12, 12), 8.5f, 0, 300);
                AddRect(new Vector2(7.5f, 8), new Vector2(10, 10.5f));
                AddRect(new Vector2(12, 6), new Vector2(14.5f, 8.5f));
                AddRect(new Vector2(15.5f, 10), new Vector2(18, 12.5f));
                AddRect(new Vector2(8, 13.5f), new Vector2(10.5f, 16));
                break;
            case HudIconKind.Shirt:
                Line(new Vector2(8, 4), new Vector2(3, 7.5f));
                Line(new Vector2(3, 7.5f), new Vector2(5, 12));
                Line(new Vector2(5, 12), new Vector2(7.5f, 11));
                Line(new Vector2(7.5f, 10), new Vector2(7.5f, 20.5f));
                Line(new Vector2(7.5f, 20.5f), new Vector2(16.5f, 20.5f));
                Line(new Vector2(16.5f, 20.5f), new Vector2(16.5f, 10));
                Line(new Vector2(16.5f, 11), new Vector2(19, 12));
                Line(new Vector2(19, 12), new Vector2(21, 7.5f));
                Line(new Vector2(21, 7.5f), new Vector2(16, 4));
                Line(new Vector2(16, 4), new Vector2(8, 4));
                break;
            case HudIconKind.Globe:
                Arc(new Vector2(12, 12), 8.5f, 0, 360, 1.8f);
                Arc(new Vector2(16.2f, 12), 9.4f, 148, 212, 1.5f);
                Arc(new Vector2(7.8f, 12), 9.4f, -32, 32, 1.5f);
                Line(new Vector2(12, 3.8f), new Vector2(12, 20.2f), 1.5f);
                Line(new Vector2(3.8f, 12), new Vector2(20.2f, 12), 1.5f);
                break;
            case HudIconKind.Group:
                Arc(new Vector2(12, 8.2f), 3.1f, 0, 360, 1.8f);
                Arc(new Vector2(12, 19.8f), 5.8f, 200, 340, 1.8f);
                Arc(new Vector2(5.6f, 10f), 2.2f, 0, 360, 1.6f);
                Arc(new Vector2(5.4f, 19.8f), 4.2f, 200, 318, 1.6f);
                Arc(new Vector2(18.4f, 10f), 2.2f, 0, 360, 1.6f);
                Arc(new Vector2(18.6f, 19.8f), 4.2f, 222, 340, 1.6f);
                break;
            case HudIconKind.Eye:
                Arc(new Vector2(12, 17.8f), 9.6f, 216, 324, 1.8f);
                Arc(new Vector2(12, 6.2f), 9.6f, 36, 144, 1.8f);
                Arc(new Vector2(12, 12), 2.5f, 0, 360, 1.8f);
                break;
            case HudIconKind.ChevronRight:
                Line(new Vector2(9, 6), new Vector2(15.5f, 12), 2.2f);
                Line(new Vector2(15.5f, 12), new Vector2(9, 18), 2.2f);
                break;
            case HudIconKind.ChevronUp:
                Line(new Vector2(6, 15), new Vector2(12, 8.5f), 2.2f);
                Line(new Vector2(12, 8.5f), new Vector2(18, 15), 2.2f);
                break;
            case HudIconKind.ChevronDown:
                Line(new Vector2(6, 9), new Vector2(12, 15.5f), 2.2f);
                Line(new Vector2(12, 15.5f), new Vector2(18, 9), 2.2f);
                break;
            case HudIconKind.Monitor:
                Box(new Vector2(3.5f, 4.5f), new Vector2(20.5f, 15.8f));
                Line(new Vector2(12, 16f), new Vector2(12, 19.6f), 2f);
                Line(new Vector2(7.8f, 19.6f), new Vector2(16.2f, 19.6f), 2f);
                break;
            case HudIconKind.ShieldLogo:
                Line(new Vector2(4.5f, 3.8f), new Vector2(19.5f, 3.8f), 1.9f);
                Line(new Vector2(19.5f, 3.8f), new Vector2(19.5f, 14.5f), 1.9f);
                Line(new Vector2(19.5f, 14.5f), new Vector2(12, 20.6f), 1.9f);
                Line(new Vector2(12, 20.6f), new Vector2(4.5f, 14.5f), 1.9f);
                Line(new Vector2(4.5f, 14.5f), new Vector2(4.5f, 3.8f), 1.9f);
                Line(new Vector2(8.2f, 14.4f), new Vector2(8.2f, 7.8f), 1.7f);
                Line(new Vector2(8.2f, 7.8f), new Vector2(12, 12.2f), 1.7f);
                Line(new Vector2(12, 12.2f), new Vector2(15.8f, 7.8f), 1.7f);
                Line(new Vector2(15.8f, 7.8f), new Vector2(15.8f, 14.4f), 1.7f);
                break;
            case HudIconKind.Signal:
                AddRect(new Vector2(4.2f, 14f), new Vector2(7.4f, 19.8f));
                AddRect(new Vector2(10.4f, 9.8f), new Vector2(13.6f, 19.8f));
                AddRect(new Vector2(16.6f, 5.2f), new Vector2(19.8f, 19.8f));
                break;
            case HudIconKind.Swap:
                Line(new Vector2(3.5f, 8), new Vector2(17.5f, 8));
                Line(new Vector2(13.5f, 4), new Vector2(17.5f, 8));
                Line(new Vector2(17.5f, 8), new Vector2(13.5f, 12));
                Line(new Vector2(20.5f, 16), new Vector2(6.5f, 16));
                Line(new Vector2(10.5f, 12), new Vector2(6.5f, 16));
                Line(new Vector2(6.5f, 16), new Vector2(10.5f, 20));
                break;
            case HudIconKind.Move:
                Line(new Vector2(12, 3), new Vector2(12, 21));
                Line(new Vector2(3, 12), new Vector2(21, 12));
                Path(new Vector2(9, 6), new Vector2(12, 3), new Vector2(15, 6));
                Path(new Vector2(9, 18), new Vector2(12, 21), new Vector2(15, 18));
                Path(new Vector2(6, 9), new Vector2(3, 12), new Vector2(6, 15));
                Path(new Vector2(18, 9), new Vector2(21, 12), new Vector2(18, 15));
                break;
            case HudIconKind.Brush:
                Path(new Vector2(4, 20), new Vector2(9, 19), new Vector2(20, 8), new Vector2(16, 4), new Vector2(5, 15), new Vector2(4, 20));
                Line(new Vector2(14, 6), new Vector2(18, 10));
                break;
            case HudIconKind.Eraser:
                Line(new Vector2(8, 20), new Vector2(20, 20));
                Path(new Vector2(4, 14), new Vector2(13, 5), new Vector2(19, 11), new Vector2(10, 20), new Vector2(8, 20), new Vector2(4, 14));
                break;
            case HudIconKind.Fill:
                Path(new Vector2(4, 12), new Vector2(11, 5), new Vector2(18, 12), new Vector2(11, 19), new Vector2(4, 12));
                Path(new Vector2(20, 14.5f), new Vector2(21.4f, 18), new Vector2(20, 20), new Vector2(18.6f, 18), new Vector2(20, 14.5f));
                break;
            case HudIconKind.Picker:
                Path(new Vector2(4, 20), new Vector2(5, 16), new Vector2(13, 8), new Vector2(16, 11), new Vector2(8, 19), new Vector2(4, 20));
                Line(new Vector2(12, 7), new Vector2(17, 12));
                Path(new Vector2(15, 6), new Vector2(18, 3), new Vector2(21, 6), new Vector2(18, 9));
                break;
            case HudIconKind.Sound:
            case HudIconKind.Muted:
                Path(new Vector2(4, 9), new Vector2(4, 15), new Vector2(8, 15), new Vector2(13, 19), new Vector2(13, 5), new Vector2(8, 9), new Vector2(4, 9));
                if (Kind == HudIconKind.Sound)
                {
                    Arc(new Vector2(14, 12), 5f, -50, 50);
                    break;
                }
                Line(new Vector2(16.5f, 9), new Vector2(21.5f, 15));
                Line(new Vector2(21.5f, 9), new Vector2(16.5f, 15));
                break;
            case HudIconKind.Crate:
                Path(new Vector2(4, 8), new Vector2(12, 4), new Vector2(20, 8), new Vector2(20, 16), new Vector2(12, 20), new Vector2(4, 16), new Vector2(4, 8));
                Path(new Vector2(4, 8), new Vector2(12, 12), new Vector2(20, 8));
                Line(new Vector2(12, 12), new Vector2(12, 20));
                break;
            case HudIconKind.Tile:
                Box(new Vector2(4, 4), new Vector2(20, 20));
                Line(new Vector2(12, 4), new Vector2(12, 20));
                Line(new Vector2(4, 12), new Vector2(20, 12));
                break;
            case HudIconKind.Decal:
                Line(new Vector2(4, 20), new Vector2(20, 4));
                Line(new Vector2(4, 12), new Vector2(12, 4));
                Line(new Vector2(12, 20), new Vector2(20, 12));
                break;
            case HudIconKind.Bolt:
                Path(new Vector2(13.5f, 3), new Vector2(6, 13.5f), new Vector2(12, 13.5f), new Vector2(10.5f, 21), new Vector2(18, 10.5f), new Vector2(12, 10.5f), new Vector2(13.5f, 3));
                break;
            case HudIconKind.Wall:
                Box(new Vector2(4, 4), new Vector2(20, 10));
                Line(new Vector2(4, 14.5f), new Vector2(20, 14.5f));
                Line(new Vector2(4, 20), new Vector2(20, 20));
                Line(new Vector2(8, 14.5f), new Vector2(8, 20));
                Line(new Vector2(16, 14.5f), new Vector2(16, 20));
                break;
            case HudIconKind.Mix:
                Box(new Vector2(4, 4), new Vector2(11, 11));
                Box(new Vector2(13, 13), new Vector2(20, 20));
                Line(new Vector2(15, 4.5f), new Vector2(19.5f, 9));
                Line(new Vector2(19.5f, 4.5f), new Vector2(15, 9));
                Line(new Vector2(4.5f, 19.5f), new Vector2(10, 14));
                break;
            case HudIconKind.Sew:
                Box(new Vector2(3, 6), new Vector2(9, 18));
                Box(new Vector2(15, 6), new Vector2(21, 18));
                Line(new Vector2(10.5f, 10), new Vector2(13.5f, 10));
                Line(new Vector2(10.5f, 14), new Vector2(13.5f, 14));
                break;
            case HudIconKind.Pen:
                Path(new Vector2(4.5f, 19.5f), new Vector2(5.3f, 15), new Vector2(16.5f, 3.8f), new Vector2(20.2f, 7.5f), new Vector2(9, 18.7f), new Vector2(4.5f, 19.5f));
                break;
            case HudIconKind.Fold:
                Line(new Vector2(5, 12), new Vector2(19, 12));
                break;
            case HudIconKind.Unfold:
                Box(new Vector2(5, 7), new Vector2(19, 17));
                break;
        }
    }

    private void Path(params Vector2[] points)
    {
        for (var i = 1; i < points.Length; i++)
            Line(points[i - 1], points[i]);
    }

    private static float Deg(float degrees) => degrees * MathF.PI / 180f;

    private Vector2 P(Vector2 grid) => _origin + grid * _scale;

    private void Line(Vector2 a, Vector2 b, float? width = null)
    {
        var pa = P(a);
        var pb = P(b);
        var dir = pb - pa;
        if (dir.LengthSquared() < 0.0001f)
            return;

        var half = (width ?? Stroke) * _scale / 2f;
        dir = Vector2.Normalize(dir);
        var n = new Vector2(-dir.Y, dir.X) * half;
        pa -= dir * half;
        pb += dir * half;

        _tris.Add(pa + n);
        _tris.Add(pb + n);
        _tris.Add(pb - n);
        _tris.Add(pa + n);
        _tris.Add(pb - n);
        _tris.Add(pa - n);
    }

    private void Arc(Vector2 center, float radius, float fromDeg, float toDeg, float? width = null)
    {
        var half = (width ?? Stroke) / 2f;
        var steps = Math.Max(8, (int) (MathF.Abs(toDeg - fromDeg) / 10f));
        var c = P(center);
        for (var i = 0; i < steps; i++)
        {
            var a0 = Deg(fromDeg + (toDeg - fromDeg) * i / steps);
            var a1 = Deg(fromDeg + (toDeg - fromDeg) * (i + 1) / steps);
            var d0 = new Vector2(MathF.Cos(a0), MathF.Sin(a0));
            var d1 = new Vector2(MathF.Cos(a1), MathF.Sin(a1));
            var o0 = c + d0 * (radius + half) * _scale;
            var i0 = c + d0 * (radius - half) * _scale;
            var o1 = c + d1 * (radius + half) * _scale;
            var i1 = c + d1 * (radius - half) * _scale;
            _tris.Add(o0);
            _tris.Add(o1);
            _tris.Add(i1);
            _tris.Add(o0);
            _tris.Add(i1);
            _tris.Add(i0);
        }
    }

    private void AddRect(Vector2 topLeft, Vector2 bottomRight)
    {
        var a = P(topLeft);
        var b = P(bottomRight);
        _tris.Add(a);
        _tris.Add(new Vector2(b.X, a.Y));
        _tris.Add(b);
        _tris.Add(a);
        _tris.Add(b);
        _tris.Add(new Vector2(a.X, b.Y));
    }

    private void Box(Vector2 topLeft, Vector2 bottomRight)
    {
        var t = Stroke / 2f;
        AddRect(topLeft - new Vector2(t, t), new Vector2(bottomRight.X + t, topLeft.Y + t));
        AddRect(new Vector2(topLeft.X - t, bottomRight.Y - t), bottomRight + new Vector2(t, t));
        AddRect(new Vector2(topLeft.X - t, topLeft.Y + t), new Vector2(topLeft.X + t, bottomRight.Y - t));
        AddRect(new Vector2(bottomRight.X - t, topLeft.Y + t), new Vector2(bottomRight.X + t, bottomRight.Y - t));
    }
}
