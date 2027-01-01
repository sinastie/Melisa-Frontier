using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Content.Shared._Technovoid.RescueCar;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.RescueCar;

public sealed class RescueCarNavView : Control
{
    private const float MinZoom = 0.004f;
    private const float MaxZoom = 0.6f;
    private const float WheelStep = 1.15f;
    private const float FitShare = 0.92f;
    private const float Slack = 5f;
    private const float Reach = 22f;
    private const float Glide = 6f;
    private const float Corner = 13f;
    private const float CornerLeg = 6f;
    private const float Dash = 7f;
    private const float DashGap = 6f;
    private const float DashPace = 22f;
    private const float RingDash = 10f;
    private const int RingLeast = 72;
    private const int RingMost = 720;
    private const int HexSides = 6;

    private static readonly Color MeshColor = Color.FromHex("#141A1C");
    private static readonly Color Quiet = Color.FromHex("#8B9599");
    private static readonly Vector2[] Arrow = [new(0f, -11f), new(8f, 9f), new(0f, 5f), new(-8f, 9f)];
    private static readonly Vector2[] Corners = [new(-1f, -1f), new(1f, -1f), new(1f, 1f), new(-1f, 1f)];

    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private readonly Font _font;
    private readonly Font _mono;
    private readonly List<Vector2> _buffer = new();
    private readonly List<UIBox2> _taken = new();
    private readonly List<RescueCarPlace> _sorted = new();

    private Vector2 _centre;
    private Vector2 _grabbed;
    private float _zoom;
    private bool _follow = true;
    private bool _held;
    private bool _moved;
    private NetEntity? _hover;

    public List<RescueCarPlace> Places = new();
    public Vector2 Me;
    public Angle Nose;
    public NetEntity? Goal;
    public Vector2? Aim;
    public float Range;
    public bool Routed;
    public Func<float, string> Measured = far => string.Empty;

    public event Action<RescueCarPlace?, Vector2>? OnPicked;

    public RescueCarNavView()
    {
        var cache = IoCManager.Resolve<IResourceCache>();
        _font = LobbyHudStyles.UiFont(cache, 13, "Medium");
        _mono = LobbyHudStyles.MonoFont(cache, 12);
        MouseFilter = MouseFilterMode.Stop;
        RectClipContent = true;
        DefaultCursorShape = CursorShape.Crosshair;
        HorizontalExpand = true;
        VerticalExpand = true;
    }

    public void Follow()
    {
        _follow = true;
    }

    public void Show(Vector2 spot)
    {
        var off = Vector2.Abs(spot - Me);
        var room = Vector2.Max(Size / 2f - new Vector2(50f, 34f), Vector2.One);
        var fit = MathF.Min(room.X / MathF.Max(off.X, 1f), room.Y / MathF.Max(off.Y, 1f));
        _zoom = Math.Clamp(MathF.Min(_zoom, fit), MinZoom, MaxZoom);
        _follow = true;
    }

    public void Magnify(float step, Vector2? around = null)
    {
        var old = _zoom;
        _zoom = Math.Clamp(_zoom * step, MinZoom, MaxZoom);
        if (_follow || around is not { } at || old <= 0f)
            return;

        var off = at - Size / 2f;
        _centre += new Vector2(off.X, -off.Y) * (1f / old - 1f / _zoom);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_zoom <= 0f && Range > 0f && Size.X > 0f && Size.Y > 0f)
        {
            _zoom = Math.Clamp(MathF.Min(Size.X, Size.Y) / 2f * FitShare / Range, MinZoom, MaxZoom);
            _centre = Me;
        }

        if (!_follow)
            return;

        var gap = Me - _centre;
        _centre = gap.Length() * _zoom > Size.X * 2f ? Me : _centre + gap * MathF.Min(1f, args.DeltaSeconds * Glide);
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick || _zoom <= 0f)
            return;

        args.Handle();
        _held = true;
        _moved = false;
        _grabbed = args.RelativePosition;
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function != EngineKeyFunctions.UIClick || !_held)
            return;

        args.Handle();
        _held = false;
        if (_moved)
            return;

        var off = (args.RelativePosition - Size / 2f) / _zoom;
        OnPicked?.Invoke(Find(args.RelativePosition), _centre + new Vector2(off.X, -off.Y));
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        _hover = Find(args.RelativePosition)?.Grid;
        if (!_held)
            return;

        var off = args.RelativePosition - _grabbed;
        if (!_moved && off.Length() < Slack)
            return;

        _moved = true;
        _follow = false;
        _grabbed = args.RelativePosition;
        _centre -= new Vector2(off.X, -off.Y) / _zoom;
    }

    protected override void MouseExited()
    {
        base.MouseExited();
        _hover = null;
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);
        args.Handle();
        if (args.Delta.Y != 0f)
            Magnify(args.Delta.Y > 0f ? WheelStep : 1f / WheelStep, args.RelativePosition);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        handle.DrawRect(PixelSizeBox, HudPalette.Background);
        if (_zoom <= 0f)
            return;

        var step = _zoom > 0.2f ? 200f : _zoom > 0.09f ? 500f : _zoom > 0.035f ? 1000f : _zoom > 0.014f ? 2000f : 5000f;
        DrawMesh(handle, step);
        DrawRing(handle);
        var car = Spot(Me);
        if (Routed && Aim is { } aim)
            DrawRoute(handle, car, Spot(aim));

        _taken.Clear();
        _taken.Add(new UIBox2(Size.X - 44f, 0f, Size.X, 118f));
        _taken.Add(new UIBox2(0f, Size.Y - 30f, 110f, Size.Y));
        _taken.Add(UIBox2.FromDimensions(car - new Vector2(12f), new Vector2(24f)));
        foreach (var place in Places)
        {
            if (place.Ship)
                DrawShip(handle, Spot(place.Position));
        }

        _sorted.Clear();
        _sorted.AddRange(Places);
        _sorted.Sort((a, b) => Weight(b).CompareTo(Weight(a)));
        foreach (var place in _sorted)
        {
            if (!place.Ship)
                DrawStation(handle, place);
        }

        DrawCar(handle, car);
        DrawScale(handle, step);
    }

    private int Weight(RescueCarPlace place)
    {
        return place.Grid == Goal ? 2 : place.Grid == _hover ? 1 : 0;
    }

    private Vector2 Spot(Vector2 world)
    {
        var off = (world - _centre) * _zoom;
        return Size / 2f + new Vector2(off.X, -off.Y);
    }

    private RescueCarPlace? Find(Vector2 at)
    {
        RescueCarPlace? best = null;
        var least = Reach;
        foreach (var place in Places)
        {
            var far = (Spot(place.Position) - at).Length();
            if (place.Ship || far >= least)
                continue;

            least = far;
            best = place;
        }

        return best;
    }

    private void DrawMesh(DrawingHandleScreen handle, float step)
    {
        var low = _centre - Size / 2f / _zoom;
        var high = _centre + Size / 2f / _zoom;
        for (var x = MathF.Ceiling(low.X / step) * step; x < high.X; x += step)
        {
            var at = MathF.Floor(Spot(new Vector2(x, 0f)).X * UIScale);
            handle.DrawRect(new UIBox2(at, 0, at + 1, PixelSize.Y), MeshColor);
        }

        for (var y = MathF.Ceiling(low.Y / step) * step; y < high.Y; y += step)
        {
            var at = MathF.Floor(Spot(new Vector2(0f, y)).Y * UIScale);
            handle.DrawRect(new UIBox2(0, at, PixelSize.X, at + 1), MeshColor);
        }
    }

    private void DrawRing(DrawingHandleScreen handle)
    {
        var radius = Range * _zoom;
        var parts = Math.Clamp((int) (MathF.Tau * radius / RingDash), RingLeast, RingMost) / 2 * 2;
        var centre = Spot(Me);
        var room = new UIBox2(-RingDash, -RingDash, Size.X + RingDash, Size.Y + RingDash);
        _buffer.Clear();
        for (var i = 0; i < parts; i += 2)
        {
            var from = centre + Side(MathF.Tau * i / parts) * radius;
            var to = centre + Side(MathF.Tau * (i + 1) / parts) * radius;
            if (room.Contains(from) || room.Contains(to))
                Stroke(from, to, 1f);
        }

        Flush(handle, HudPalette.FgDim);
    }

    private void DrawRoute(DrawingHandleScreen handle, Vector2 from, Vector2 to)
    {
        var way = to - from;
        var far = way.Length();
        _buffer.Clear();
        if (far > 1f)
        {
            way /= far;
            var reach = Size.Length();
            var middle = Vector2.Dot(Size / 2f - from, way);
            var period = Dash + DashGap;
            var shift = (float) (_timing.RealTime.TotalSeconds * DashPace % period);
            var start = MathF.Max(0f, middle - reach);
            var end = MathF.Min(far, middle + reach);
            for (var at = MathF.Floor(start / period) * period + shift - period; at < end; at += period)
            {
                var head = MathF.Max(at, start);
                var tail = MathF.Min(at + Dash, end);
                if (tail > head)
                    Stroke(from + way * head, from + way * tail, 1.5f);
            }
        }

        foreach (var corner in Corners)
        {
            var at = to + corner * Corner;
            Stroke(at + new Vector2(corner.X, 0f), at - new Vector2(corner.X * CornerLeg, 0f), 2f);
            Stroke(at, at - new Vector2(0f, corner.Y * CornerLeg), 2f);
        }

        Flush(handle, HudPalette.Fg);
    }

    private void DrawShip(DrawingHandleScreen handle, Vector2 at)
    {
        if (!IsSeen(at))
            return;

        Polygon(handle, at, 5.5f, 3, -MathF.PI / 2f, Quiet);
        Polygon(handle, at, 3.2f, 3, -MathF.PI / 2f, HudPalette.Background);
    }

    private void DrawStation(DrawingHandleScreen handle, RescueCarPlace place)
    {
        var at = Spot(place.Position);
        if (!IsSeen(at))
            return;

        Polygon(handle, at, 8f, HexSides, MathF.PI / 6f, place.Color);
        Polygon(handle, at, 5.7f, HexSides, MathF.PI / 6f, HudPalette.Panel);
        var size = handle.GetDimensions(_font, place.Label, UIScale) / UIScale;
        if (Tag(handle, place, size, at + new Vector2(-size.X / 2f, 12f)))
            return;

        if (Tag(handle, place, size, at + new Vector2(-size.X / 2f, -12f - size.Y)))
            return;

        if (!Tag(handle, place, size, at + new Vector2(15f, -size.Y / 2f)))
            Tag(handle, place, size, at + new Vector2(-15f - size.X, -size.Y / 2f));
    }

    private bool Tag(DrawingHandleScreen handle, RescueCarPlace place, Vector2 size, Vector2 at)
    {
        var box = UIBox2.FromDimensions(at - new Vector2(3f, 1f), size + new Vector2(6f, 2f));
        if (box.Left < 2f || box.Top < 2f || box.Right > Size.X - 2f || box.Bottom > Size.Y - 2f)
            return false;

        foreach (var taken in _taken)
        {
            if (taken.Intersects(box))
                return false;
        }

        _taken.Add(box);
        var from = at * UIScale;
        handle.DrawString(
            _font,
            new Vector2(MathF.Round(from.X), MathF.Round(from.Y)),
            place.Label,
            UIScale,
            Weight(place) > 0 ? Color.White : HudPalette.Text);
        return true;
    }

    private void DrawCar(DrawingHandleScreen handle, Vector2 at)
    {
        DrawArrow(handle, at, 1.3f, HudPalette.Background);
        DrawArrow(handle, at, 1f, HudPalette.Fg);
    }

    private void DrawArrow(DrawingHandleScreen handle, Vector2 at, float grow, Color color)
    {
        var turn = new Angle(-Nose.Theta);
        _buffer.Clear();
        for (var i = 1; i < Arrow.Length - 1; i++)
        {
            _buffer.Add((at + turn.RotateVec(Arrow[0]) * grow) * UIScale);
            _buffer.Add((at + turn.RotateVec(Arrow[i]) * grow) * UIScale);
            _buffer.Add((at + turn.RotateVec(Arrow[i + 1]) * grow) * UIScale);
        }

        Flush(handle, color);
    }

    private void DrawScale(DrawingHandleScreen handle, float step)
    {
        var bar = step * _zoom;
        var low = Size.Y - 10f;
        _buffer.Clear();
        Stroke(new Vector2(10f, low), new Vector2(10f + bar, low), 1f);
        Stroke(new Vector2(10.5f, low - 4f), new Vector2(10.5f, low), 1f);
        Stroke(new Vector2(9.5f + bar, low - 4f), new Vector2(9.5f + bar, low), 1f);
        Flush(handle, Quiet);
        handle.DrawString(_mono, new Vector2(16f, low - 5f - _mono.GetLineHeight(1f)) * UIScale, Measured(step), UIScale, Quiet);
    }

    private bool IsSeen(Vector2 at)
    {
        return at.X > -8f && at.Y > -8f && at.X < Size.X + 8f && at.Y < Size.Y + 8f;
    }

    private static Vector2 Side(float angle)
    {
        return new Vector2(MathF.Cos(angle), MathF.Sin(angle));
    }

    private void Polygon(DrawingHandleScreen handle, Vector2 at, float radius, int sides, float turn, Color color)
    {
        _buffer.Clear();
        for (var i = 0; i < sides; i++)
        {
            _buffer.Add(at * UIScale);
            _buffer.Add((at + Side(turn + MathF.Tau * i / sides) * radius) * UIScale);
            _buffer.Add((at + Side(turn + MathF.Tau * (i + 1) / sides) * radius) * UIScale);
        }

        Flush(handle, color);
    }

    private void Stroke(Vector2 from, Vector2 to, float width)
    {
        var way = to - from;
        var far = way.Length();
        if (far < 0.01f)
            return;

        var side = new Vector2(-way.Y, way.X) / far * (width / 2f);
        var a = (from + side) * UIScale;
        var b = (to + side) * UIScale;
        var c = (to - side) * UIScale;
        var d = (from - side) * UIScale;
        _buffer.Add(a);
        _buffer.Add(b);
        _buffer.Add(c);
        _buffer.Add(a);
        _buffer.Add(c);
        _buffer.Add(d);
    }

    private void Flush(DrawingHandleScreen handle, Color color)
    {
        if (_buffer.Count > 0)
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _buffer, StyleBoxHud.Flat(color));
    }
}
