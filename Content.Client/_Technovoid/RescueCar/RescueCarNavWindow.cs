using System.Linq;
using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Content.Shared._Technovoid.RescueCar;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.RescueCar;

public sealed class RescueCarNavWindow : BaseWindow
{
    private const float ResizeMargin = 6;
    private const float ToolSide = 30;
    private const float ToolGap = 4;
    private const float ToolEdge = 8;
    private const float ButtonHeight = 40;
    private const float PointReach = 12f;
    private const float Step = 1.35f;
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(0.1);
    private static readonly TimeSpan PickTime = TimeSpan.FromSeconds(0.7);

    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private readonly RescueCarNavView _view = new();
    private readonly RescueCarNavGoal _goal = new();
    private readonly PanelContainer _list = new() { PanelOverride = new StyleBoxFlat(HudPalette.Panel), Visible = false };
    private readonly BoxContainer _rows = HudParts.Column();
    private readonly Dictionary<NetEntity, RescueCarNavRow> _known = new();
    private readonly Button _jump;
    private readonly Button _fly;

    private RescueCarNavMessage? _state;
    private RescueCarOrder _jumpOrder;
    private RescueCarOrder _flyOrder;
    private TimeSpan _next;
    private TimeSpan _picked;
    private NetEntity? _grid;
    private Vector2? _spot;

    public EntityUid Seat;

    public event Action<NetEntity?, Vector2>? OnGoal;
    public event Action<RescueCarOrder>? OnOrder;

    public RescueCarNavWindow()
    {
        MouseFilter = MouseFilterMode.Stop;
        MinSize = new Vector2(400, 380);
        SetSize = new Vector2(440, 480);
        _jump = Order(() => _jumpOrder);
        _fly = Order(() => _flyOrder);

        var head = HudParts.Row();
        head.AddChild(new HudHeader { Title = Loc.GetString("rescue-car-nav-title") });
        head.AddChild(HudParts.Glyph(HudIconKind.Close, Loc.GetString("rescue-car-nav-close"), Close));

        var column = HudParts.Column();
        column.AddChild(head);
        column.AddChild(BuildMap());
        column.AddChild(HudParts.Line());
        column.AddChild(BuildFoot());
        var panel = new PanelContainer { StyleClasses = { LobbyHudStyles.Window }, HorizontalExpand = true, VerticalExpand = true };
        panel.AddChild(column);
        AddChild(panel);

        _view.Measured = Far;
        _view.OnPicked += Pick;
        _goal.OnPressed += _ => Toggle(!_list.Visible);
        Refresh();
    }

    public void Load(RescueCarNavMessage state)
    {
        _state = state;
        _view.Places = state.Places;
        _view.Range = state.Range;
        if (_timing.RealTime >= _picked)
        {
            _grid = state.Goal;
            _spot = state.Spot;
        }

        Refresh();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_state is not { } state)
            return;

        _view.Me = state.Position;
        if (_entities.TryGetComponent(Seat, out TransformComponent? seat)
            && _entities.TryGetComponent(seat.GridUid, out MapGridComponent? grid)
            && seat.MapUid == _entities.GetEntity(state.Chart))
        {
            var (_, turn, matrix) = _entities.System<SharedTransformSystem>().GetWorldPositionRotationMatrix(seat.GridUid!.Value);
            _view.Me = Vector2.Transform(grid.LocalAABB.Center, matrix);
            _view.Nose = turn;
        }

        if (_timing.RealTime < _next)
            return;

        _next = _timing.RealTime + Interval;
        Refresh();
    }

    protected override DragMode GetDragModeFor(Vector2 relativeMousePos)
    {
        var mode = DragMode.None;
        if (relativeMousePos.Y < ResizeMargin)
            mode = DragMode.Top;
        else if (relativeMousePos.Y > Size.Y - ResizeMargin)
            mode = DragMode.Bottom;

        if (relativeMousePos.X < ResizeMargin)
            mode |= DragMode.Left;
        else if (relativeMousePos.X > Size.X - ResizeMargin)
            mode |= DragMode.Right;

        return mode == DragMode.None && relativeMousePos.Y < StyleBoxHud.WindowHeader ? DragMode.Move : mode;
    }

    private Control BuildMap()
    {
        var tools = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = (int) ToolGap,
            HorizontalAlignment = HAlignment.Right,
            VerticalAlignment = VAlignment.Top,
            Margin = new Thickness(0, ToolEdge, ToolEdge, 0),
        };
        tools.AddChild(Tool(HudIconKind.Closer, "rescue-car-nav-closer", () => _view.Magnify(Step)));
        tools.AddChild(Tool(HudIconKind.Farther, "rescue-car-nav-farther", () => _view.Magnify(1f / Step)));
        tools.AddChild(Tool(HudIconKind.Locate, "rescue-car-nav-me", _view.Follow));

        _rows.Margin = new Thickness(6);
        _list.AddChild(HudParts.Scroll(_rows, false));
        var holder = new Control { HorizontalExpand = true, VerticalExpand = true };
        holder.AddChild(_view);
        holder.AddChild(tools);
        holder.AddChild(_list);
        return holder;
    }

    private Control BuildFoot()
    {
        var pair = HudParts.Row();
        pair.AddChild(_jump);
        pair.AddChild(_fly);
        var column = HudParts.Column(8);
        column.Margin = new Thickness(6, 8, 6, 6);
        column.AddChild(_goal);
        column.AddChild(pair);
        return column;
    }

    private Button Order(Func<RescueCarOrder> order)
    {
        var button = HudParts.Press(string.Empty, LobbyHudStyles.Button, () => OnOrder?.Invoke(order()));
        button.HorizontalExpand = true;
        button.ClipText = true;
        button.SetHeight = ButtonHeight;
        return button;
    }

    private static Button Tool(HudIconKind kind, LocId hint, Action act)
    {
        var button = HudParts.Glyph(kind, Loc.GetString(hint), act);
        button.SetSize = new Vector2(ToolSide, ToolSide);
        return button;
    }

    private void Toggle(bool open)
    {
        _list.Visible = open;
        _goal.On = open;
        if (!open)
            return;

        _rows.RemoveAllChildren();
        _known.Clear();
        foreach (var place in _view.Places.Where(place => !place.Ship).OrderBy(place => (place.Position - _view.Me).Length()))
        {
            var row = new RescueCarNavRow();
            var grid = place.Grid;
            row.OnPressed += _ => Choose(grid);
            _known.Add(grid, row);
            _rows.AddChild(row);
        }

        if (_known.Count == 0)
        {
            var empty = HudParts.Say(Loc.GetString("rescue-car-nav-empty"), color: HudPalette.TextDim);
            empty.Margin = new Thickness(8);
            _rows.AddChild(empty);
        }

        Refresh();
    }

    private void Choose(NetEntity grid)
    {
        if (GetPlace(grid) is not { } place)
            return;

        Toggle(false);
        Pick(place, place.Position);
        _view.Show(place.Position);
    }

    private void Pick(RescueCarPlace? place, Vector2 spot)
    {
        if (_state is not { Phase: RescueCarPhase.Idle or RescueCarPhase.Flying or RescueCarPhase.Docked })
            return;

        _grid = place?.Grid;
        _spot = place == null ? spot : null;
        _picked = _timing.RealTime + PickTime;
        OnGoal?.Invoke(_grid, spot);
        Refresh();
    }

    private RescueCarPlace? GetPlace(NetEntity? grid)
    {
        foreach (var place in _view.Places)
        {
            if (place.Grid == grid)
                return place;
        }

        return null;
    }

    private void Refresh()
    {
        var phase = _state?.Phase ?? RescueCarPhase.Idle;
        var place = GetPlace(_grid);
        var aim = place?.Position ?? _spot;
        var far = aim is { } at ? (at - _view.Me).Length() : 0f;
        var near = aim != null && far <= (place?.Reach ?? PointReach);
        var away = aim != null && far > _view.Range;
        var docked = phase == RescueCarPhase.Docked;
        _view.Goal = place?.Grid;
        _view.Aim = aim;
        _view.Routed = !docked;

        var title = place?.Label ?? Loc.GetString(aim == null ? "rescue-car-nav-where" : "rescue-car-nav-point");
        var note = Describe(phase, aim != null, place != null, near, away, far);
        _goal.Set(title, aim == null ? string.Empty : Far(far), note, away && phase == RescueCarPhase.Idle && !near);

        var wait = Left(_state?.Ready ?? TimeSpan.Zero);
        _jumpOrder = phase == RescueCarPhase.Charging ? RescueCarOrder.Cancel : RescueCarOrder.Jump;
        Press(
            _jump,
            phase switch
            {
                RescueCarPhase.Charging => Loc.GetString("rescue-car-nav-cancel", ("seconds", Left(_state!.Until))),
                RescueCarPhase.Jumping => Loc.GetString("rescue-car-nav-jumping"),
                _ when wait > 0 => Loc.GetString("rescue-car-nav-cooling", ("seconds", wait)),
                _ => Loc.GetString("rescue-car-nav-jump"),
            },
            phase == RescueCarPhase.Charging
            || phase is RescueCarPhase.Idle or RescueCarPhase.Flying && wait <= 0 && aim != null && !away && !near,
            phase == RescueCarPhase.Charging);

        var moving = phase is RescueCarPhase.Flying or RescueCarPhase.Docking;
        var berth = near && place != null;
        _flyOrder = docked ? RescueCarOrder.Undock : moving ? RescueCarOrder.Stop : berth ? RescueCarOrder.Dock : RescueCarOrder.Fly;
        var ready = docked || moving || phase == RescueCarPhase.Idle && aim != null && (!near || berth);
        Press(
            _fly,
            Loc.GetString(_flyOrder switch
            {
                RescueCarOrder.Undock => "rescue-car-nav-undock",
                RescueCarOrder.Stop => "rescue-car-nav-halt",
                RescueCarOrder.Dock => "rescue-car-nav-dock",
                _ => "rescue-car-nav-fly",
            }),
            ready,
            ready);

        if (!_list.Visible)
            return;

        foreach (var (grid, row) in _known)
        {
            if (GetPlace(grid) is { } known)
                row.Set(known.Label, Far((known.Position - _view.Me).Length()), known.Color, grid == _grid);
        }
    }

    private string Describe(RescueCarPhase phase, bool aimed, bool station, bool near, bool away, float far)
    {
        switch (phase)
        {
            case RescueCarPhase.Charging:
                return Loc.GetString("rescue-car-nav-note-charging");
            case RescueCarPhase.Jumping:
                return Loc.GetString("rescue-car-nav-note-jumping");
            case RescueCarPhase.Docking:
                return Loc.GetString("rescue-car-nav-note-docking");
            case RescueCarPhase.Docked:
                return _state!.Dock == null || _state.Dock == _grid
                    ? Loc.GetString("rescue-car-nav-note-docked")
                    : Loc.GetString("rescue-car-nav-note-docked-to", ("place", _state.DockLabel));
        }

        if (!aimed)
            return Loc.GetString("rescue-car-nav-hint");

        if (near)
            return Loc.GetString(station ? "rescue-car-nav-note-here-dock" : "rescue-car-nav-note-here");

        var seconds = (int) MathF.Max(1f, MathF.Round(far / MathF.Max(_state?.Pace ?? 1f, 1f)));
        var time = Loc.GetString("rescue-car-nav-time", ("minutes", seconds / 60), ("seconds", seconds % 60));
        if (phase == RescueCarPhase.Flying)
            return Loc.GetString("rescue-car-nav-note-flying", ("time", time));

        return away
            ? Loc.GetString("rescue-car-nav-note-away", ("range", Far(_view.Range)), ("time", time))
            : Loc.GetString("rescue-car-nav-note-ready", ("time", time));
    }

    private int Left(TimeSpan until)
    {
        return (int) Math.Ceiling((until - _timing.CurTime).TotalSeconds);
    }

    private static string Far(float far)
    {
        return far < 995f
            ? Loc.GetString("rescue-car-nav-metres", ("value", (int) MathF.Round(far / 10f) * 10))
            : Loc.GetString("rescue-car-nav-kilometres", ("value", Math.Round(far / 1000.0, 1)));
    }

    private static void Press(Button button, string text, bool ready, bool main)
    {
        if (button.Text != text)
            button.Text = text;

        button.Disabled = !ready;
        var style = main ? LobbyHudStyles.Primary : LobbyHudStyles.Button;
        if (button.HasStyleClass(style))
            return;

        button.RemoveStyleClass(main ? LobbyHudStyles.Button : LobbyHudStyles.Primary);
        button.AddStyleClass(style);
    }
}
