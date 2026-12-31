using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Content.Shared._Technovoid.WarpMap;
using Content.Shared.Mobs;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.WarpMap;

public sealed class WarpMapView : Control
{
    private const float MinZoom = 0.05f;
    private const float MaxZoom = 8f;
    private const float WheelStep = 1.15f;
    private const float FitShare = 0.92f;
    private const float FitLeast = 150f;
    private const float Slack = 4f;
    private const float Mesh = 500f;
    private const float MeshLeast = 24f;
    private const float PersonReach = 14f;
    private const float PlaceReach = 10f;
    private const float PlaceReachMost = 30f;
    private const float PlaceLeast = 7f;
    private const float PointSide = 5f;
    private const float PointZoom = 1f;
    private const float NameZoom = 0.32f;
    private const float Stroke = 1.5f;
    private const int Stars = 160;
    private const int RingParts = 72;

    private static readonly Color Back = Color.FromHex("#05080A");
    private static readonly Color MeshColor = Color.FromHex("#121A1E");
    private static readonly Color StarColor = Color.FromHex("#C8D7DC");

    private readonly IConfigurationManager _config = IoCManager.Resolve<IConfigurationManager>();
    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private readonly Font _placeFont;
    private readonly Font _personFont;
    private readonly List<Vector2> _buffer = new();
    private readonly List<UIBox2> _taken = new();

    private Vector2 _centre;
    private Vector2 _grabbedCentre;
    private Vector2 _grabbed;
    private Vector2 _clicked;
    private TimeSpan _clickedAt;
    private float _zoom = 1f;
    private float _least = MinZoom;
    private bool _held;
    private bool _moved;
    private bool _fit;
    private float _fitZoom = 1f;
    private Vector2? _fitCentre;

    public List<WarpMapPlace> Places = new();
    public List<WarpMapPerson> People = new();
    public WarpMapWorld? World;
    public WarpMapPlanet? Planet;
    public WarpMapTarget? Target;
    public NetEntity Mine;
    public Vector2 Me;

    public event Action<WarpMapTarget>? OnPicked;
    public event Action? OnJump;

    private bool Ground => World?.Layer is WarpMapLayer.Air or WarpMapLayer.Surface or WarpMapLayer.Cave;

    public WarpMapView()
    {
        var cache = IoCManager.Resolve<IResourceCache>();
        _placeFont = LobbyHudStyles.UiFont(cache, 13, "Medium");
        _personFont = LobbyHudStyles.UiFont(cache, 12, "Regular");
        MouseFilter = MouseFilterMode.Stop;
        RectClipContent = true;
        DefaultCursorShape = CursorShape.Crosshair;
        HorizontalExpand = true;
        VerticalExpand = true;
    }

    public void Fit(Vector2? centre = null, float zoom = 1f)
    {
        _fit = true;
        _fitCentre = centre;
        _fitZoom = zoom;
    }

    public void Look(Vector2 at)
    {
        if (_fit)
            _fitCentre = at;
        else
            _centre = at;
    }

    public void Magnify(float step, Vector2? around = null)
    {
        var offset = (around ?? Size / 2f) - Size / 2f;
        offset.Y = -offset.Y;
        var held = _centre + offset / _zoom;
        _zoom = Math.Clamp(_zoom * step, _least, MaxZoom);
        _centre = held - offset / _zoom;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick || World == null)
            return;

        args.Handle();
        _held = true;
        _moved = false;
        _grabbed = args.RelativePosition;
        _grabbedCentre = _centre;
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function != EngineKeyFunctions.UIClick || !_held)
            return;

        args.Handle();
        _held = false;
        if (_moved || World is not { } world)
            return;

        var at = args.RelativePosition;
        var again = _timing.RealTime - _clickedAt <= TimeSpan.FromMilliseconds(_config.GetCVar(CVars.DoubleClickDelay))
            && (at - _clicked).Length() <= _config.GetCVar(CVars.DoubleClickRange);
        _clicked = at;
        _clickedAt = again ? TimeSpan.Zero : _timing.RealTime;
        if (again && Target != null)
            OnJump?.Invoke();
        else
            OnPicked?.Invoke(Pick(world, at));
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        if (!_held)
            return;

        var offset = args.RelativePosition - _grabbed;
        _moved |= offset.Length() > Slack;
        if (_moved)
            _centre = _grabbedCentre - new Vector2(offset.X, -offset.Y) / _zoom;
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
        handle.DrawRect(PixelSizeBox, Back);
        if (World is not { } world)
            return;

        if (_fit)
            Settle(world);

        _taken.Clear();
        if (Ground)
            DrawGround(handle, world);
        else
            DrawSpace(handle);

        foreach (var place in Places)
        {
            if (place.Map == world.Map && (place.Kind != WarpMapPlaceKind.Point || _zoom >= PointZoom))
                DrawPlace(handle, place);
        }

        foreach (var person in People)
        {
            if (person.Map == world.Map)
                DrawPerson(handle, person);
        }

        if (Mine == world.Map)
            DrawMe(handle);

        if (Target is { } target && target.Map == world.Map)
            DrawTarget(handle, target);
    }

    private void Settle(WarpMapWorld world)
    {
        if (Size.X <= 0f || Size.Y <= 0f || Ground && Planet == null)
            return;

        _fit = false;
        var centre = Vector2.Zero;
        var reach = FitLeast;
        if (Ground && Planet is { } planet)
        {
            centre = planet.Centre;
            reach = planet.Radius;
        }
        else
        {
            Box2? box = Mine == world.Map ? new Box2(Me, Me) : null;
            foreach (var place in Places)
            {
                if (place.Map != world.Map || place.Kind is WarpMapPlaceKind.Point)
                    continue;

                var spot = Box2.CenteredAround(place.Position, new Vector2(place.Side));
                box = box?.Union(spot) ?? spot;
            }

            if (box is { } all)
            {
                centre = all.Center;
                reach = MathF.Max(reach, MathF.Max(all.Width, all.Height) / 2f);
            }
        }

        var whole = MathF.Min(Size.X, Size.Y) / 2f / MathF.Max(reach, 1f) * FitShare;
        _least = MathF.Min(MinZoom, whole / 2f);
        _zoom = Math.Clamp(whole * _fitZoom, _least, MaxZoom);
        _centre = _fitCentre ?? centre;
        _fitCentre = null;
        _fitZoom = 1f;
    }

    private WarpMapTarget Pick(WarpMapWorld world, Vector2 at)
    {
        WarpMapTarget? hit = null;
        var best = PersonReach;
        foreach (var person in People)
        {
            var away = (Spot(person.Position) - at).Length();
            if (person.Map != world.Map || away >= best)
                continue;

            best = away;
            hit = new WarpMapTarget(world.Map, person.Position, person.Name, person.Entity);
        }

        if (hit != null)
            return hit.Value;

        best = float.MaxValue;
        foreach (var place in Places)
        {
            if (place.Map != world.Map || place.Kind == WarpMapPlaceKind.Point && _zoom < PointZoom)
                continue;

            var away = (Spot(place.Position) - at).Length();
            if (away >= best || away >= Math.Clamp(place.Side * _zoom / 2f, PlaceReach, PlaceReachMost))
                continue;

            best = away;
            hit = new WarpMapTarget(world.Map, place.Position, place.Name, place.Entity);
        }

        var offset = (at - Size / 2f) / _zoom;
        return hit ?? new WarpMapTarget(
            world.Map,
            _centre + new Vector2(offset.X, -offset.Y),
            Loc.GetString("warp-map-point"),
            null);
    }

    private Vector2 Spot(Vector2 world)
    {
        var offset = (world - _centre) * _zoom;
        return Size / 2f + new Vector2(offset.X, -offset.Y);
    }

    private void DrawSpace(DrawingHandleScreen handle)
    {
        for (var i = 0; i < Stars; i++)
        {
            var at = new Vector2(Noise(i, 1), Noise(i, 2)) * PixelSize;
            handle.DrawRect(
                UIBox2.FromDimensions(at, new Vector2(1.4f * UIScale)),
                StarColor.WithAlpha(0.12f + Noise(i, 3) * 0.3f));
        }

        var step = Mesh;
        while (step * _zoom < MeshLeast)
            step *= 5f;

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

    private void DrawGround(DrawingHandleScreen handle, WarpMapWorld world)
    {
        if (Planet is not { } planet)
            return;

        var zoom = _zoom * UIScale;
        var view = new Matrix3x2(
            zoom,
            0f,
            0f,
            -zoom,
            PixelSize.X / 2f - _centre.X * zoom,
            PixelSize.Y / 2f + _centre.Y * zoom);
        var reach = Size / 2f / _zoom;
        planet.Draw(handle, view, new Box2(_centre - reach, _centre + reach), zoom, world.Layer, Back);
        if (planet.Bounded)
            Ring(handle, Spot(planet.Centre), planet.Radius * _zoom, HudPalette.FgDim);
    }

    private void DrawPlace(DrawingHandleScreen handle, WarpMapPlace place)
    {
        var at = Spot(place.Position);
        var side = place.Kind == WarpMapPlaceKind.Point ? PointSide : MathF.Max(PlaceLeast, place.Side * _zoom);
        var box = UIBox2.FromDimensions((at - new Vector2(side / 2f)) * UIScale, new Vector2(side * UIScale));
        if (!box.Intersects(PixelSizeBox))
            return;

        handle.DrawRect(box, place.Color.WithAlpha(0.15f));
        Frame(handle, box, Stroke * UIScale, place.Color);
        Tag(handle, _placeFont, place.Name, at + new Vector2(0f, side / 2f + 3f), HudPalette.Cream, false);
    }

    private void DrawPerson(DrawingHandleScreen handle, WarpMapPerson person)
    {
        var at = Spot(person.Position);
        if (!PixelSizeBox.Contains((Vector2i) (at * UIScale)))
            return;

        var color = StateColor(person.State);
        if (person.Flying)
        {
            Arrow(handle, at, 1.5f, Back);
            Arrow(handle, at, 0f, color);
        }
        else
        {
            handle.DrawCircle(at * UIScale, 6f * UIScale, StyleBoxHud.Flat(Back));
            handle.DrawCircle(at * UIScale, 4.5f * UIScale, StyleBoxHud.Flat(color));
        }

        if (_zoom > NameZoom || Ground)
            Tag(handle, _personFont, person.Name, at - new Vector2(0f, 9f), HudPalette.Text, true);
    }

    private void DrawMe(DrawingHandleScreen handle)
    {
        var at = Spot(Me);
        var box = UIBox2.FromDimensions((at - new Vector2(7f)) * UIScale, new Vector2(14f * UIScale));
        Frame(handle, box, 2f * UIScale, HudPalette.Fg);
        handle.DrawRect(UIBox2.FromDimensions((at - new Vector2(2f)) * UIScale, new Vector2(4f * UIScale)), HudPalette.Fg);
    }

    private void DrawTarget(DrawingHandleScreen handle, WarpMapTarget target)
    {
        var at = Spot(target.Position);
        Ring(handle, at, 14f, Color.White);
        var half = Stroke / 2f;
        Bar(handle, at + new Vector2(-22f, -half), at + new Vector2(-9f, half));
        Bar(handle, at + new Vector2(9f, -half), at + new Vector2(22f, half));
        Bar(handle, at + new Vector2(-half, -22f), at + new Vector2(half, -9f));
        Bar(handle, at + new Vector2(-half, 9f), at + new Vector2(half, 22f));
    }

    private void Bar(DrawingHandleScreen handle, Vector2 low, Vector2 high)
    {
        handle.DrawRect(new UIBox2(low * UIScale, high * UIScale), Color.White);
    }

    private void Arrow(DrawingHandleScreen handle, Vector2 at, float edge, Color color)
    {
        _buffer.Clear();
        _buffer.Add((at + new Vector2(0f, -7f - edge * 1.6f)) * UIScale);
        _buffer.Add((at + new Vector2(6f + edge * 1.4f, 5f + edge)) * UIScale);
        _buffer.Add((at + new Vector2(-6f - edge * 1.4f, 5f + edge)) * UIScale);
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _buffer, StyleBoxHud.Flat(color));
    }

    private void Ring(DrawingHandleScreen handle, Vector2 at, float radius, Color color)
    {
        _buffer.Clear();
        for (var i = 0; i <= RingParts; i++)
        {
            var angle = MathF.Tau * i / RingParts;
            var side = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            _buffer.Add((at + side * (radius - Stroke / 2f)) * UIScale);
            _buffer.Add((at + side * (radius + Stroke / 2f)) * UIScale);
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, _buffer, StyleBoxHud.Flat(color));
    }

    private void Tag(DrawingHandleScreen handle, Font font, string text, Vector2 at, Color color, bool above)
    {
        var size = handle.GetDimensions(font, text, UIScale);
        var from = at * UIScale - new Vector2(size.X / 2f, above ? size.Y : 0f);
        var box = UIBox2.FromDimensions(new Vector2(MathF.Round(from.X), MathF.Round(from.Y)), size);
        foreach (var taken in _taken)
        {
            if (taken.Intersects(box))
                return;
        }

        _taken.Add(box);
        handle.DrawString(font, box.TopLeft, text, UIScale, color);
    }

    private static void Frame(DrawingHandleScreen handle, UIBox2 box, float width, Color color)
    {
        handle.DrawRect(new UIBox2(box.Left, box.Top, box.Right, box.Top + width), color);
        handle.DrawRect(new UIBox2(box.Left, box.Bottom - width, box.Right, box.Bottom), color);
        handle.DrawRect(new UIBox2(box.Left, box.Top + width, box.Left + width, box.Bottom - width), color);
        handle.DrawRect(new UIBox2(box.Right - width, box.Top + width, box.Right, box.Bottom - width), color);
    }

    public static Color StateColor(MobState state)
    {
        return state switch
        {
            MobState.Dead => HudPalette.Bad,
            MobState.Critical => HudPalette.Caution,
            _ => HudPalette.Good,
        };
    }

    private static float Noise(float x, float y)
    {
        var value = MathF.Sin(x * 12.9898f + y * 78.233f) * 43758.5453f;
        return value - MathF.Floor(value);
    }
}
