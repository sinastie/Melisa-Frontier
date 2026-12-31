using System.Linq;
using System.Numerics;
using Content.Shared._Technovoid.Mapping.Assist;
using Content.Shared.Popups;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Placement;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Enums;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Mapping.Assist;

public sealed partial class MapAssistSystem : EntitySystem
{
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlacementManager _placement = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private const float ScreenMargin = 12;
    private static readonly Vector2 TagOffset = new(22, 18);

    public MapAssistView? View { get; private set; }
    public MapAssistIssue? Selected { get; private set; }
    public MapAssistHint? Hint { get; private set; }
    public Vector2i? Hover { get; private set; }
    public bool Atmos { get; private set; }
    public bool Open => _open;
    public bool ShowNets { get; set; } = true;
    public bool ShowZones { get; set; } = true;
    public bool ShowDim { get; set; } = true;

    private MapAssistReportEvent _report = new();
    private MapAssistPanel? _panel;
    private MapAssistTag? _tag;
    private MapAssistOverlay? _overlay;
    private (MapAssistView View, Vector2i Tile, string? Item, Direction Facing, bool Atmos)? _hinted;
    private bool _open;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<MapAssistToggleEvent>(_ => SetOpen(!_open));
        SubscribeNetworkEvent<MapAssistReportEvent>(OnReport);
        SubscribeNetworkEvent<MapAssistLinkedEvent>(OnLinked);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _open = false;
        Clear();
    }

    public void SetOpen(bool open)
    {
        if (_open == open)
            return;

        _open = open;
        RaiseNetworkEvent(new MapAssistWatchEvent(open));
        if (!open)
            Clear();
    }

    public MapAssistStep[] Steps()
    {
        return Atmos ? _report.Atmos : _report.Power;
    }

    public void SwitchTab(bool atmos)
    {
        Atmos = atmos;
        Selected = null;
        _panel?.Rebuild(_report);
    }

    public void Select(MapAssistIssue issue)
    {
        Selected = issue;
        _panel?.Rebuild(_report);
        if (issue.Cells.Length == 0)
            return;

        var sum = Vector2i.Zero;
        foreach (var cell in issue.Cells)
            sum += cell;
        RaiseNetworkEvent(new MapAssistGotoEvent(sum / issue.Cells.Length));
    }

    public void Link(MapAssistIssue issue)
    {
        if (issue.Target is { } alarm)
            RaiseNetworkEvent(new MapAssistLinkEvent(alarm));
    }

    public void Take(EntProtoId id)
    {
        if (!_prototypes.TryIndex(id, out var prototype))
            return;

        if (_placement.Eraser)
            _placement.ToggleEraser();

        _placement.BeginPlacing(new PlacementInformation
        {
            EntityType = prototype.ID,
            PlacementOption = prototype.PlacementMode,
            IsTile = false,
        });
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_tag == null)
            return;

        Hover = FindHover();
        UpdateHint();
        _tag.Visible = Hint != null;
        if (Hint != null)
            LayoutContainer.SetPosition(_tag, FindTagPosition(_tag.DesiredSize));
    }

    private Vector2 FindTagPosition(Vector2 size)
    {
        var mouse = _ui.MousePositionScaled.Position;
        var spot = mouse + TagOffset;
        if (spot.X + size.X > _ui.PopupRoot.Width)
            spot.X = mouse.X - size.X - TagOffset.X;
        return new Vector2(spot.X, MathF.Min(spot.Y, _ui.PopupRoot.Height - size.Y));
    }

    private Vector2i? FindHover()
    {
        if (View == null
            || _ui.CurrentlyHovered is not IViewportControl
            || !TryComp(View.Grid, out MapGridComponent? grid)
            || !TryComp(View.Grid, out TransformComponent? xform))
        {
            return null;
        }

        var position = _eye.PixelToMap(_input.MouseScreenPosition);
        return position.MapId == xform.MapID ? _map.WorldToTile(View.Grid, grid, position.Position) : null;
    }

    private void UpdateHint()
    {
        if (View is not { } view || Hover is not { } tile)
        {
            Hint = null;
            _hinted = null;
            return;
        }

        var item = _placement.IsActive && !_placement.Eraser && _placement.CurrentPermission is { IsTile: false } held
            ? held.EntityType
            : null;
        var key = (view, tile, item, _placement.Direction, Atmos);
        if (_hinted == key)
            return;

        _hinted = key;
        Hint = item == null ? Inspect(view, tile) : Advise(view, tile, item);
        if (Hint != null)
            _tag?.Fill(Hint);
    }

    private void OnReport(MapAssistReportEvent args)
    {
        if (!_open)
            return;

        _report = args;
        View = !args.TooBig && TryGetEntity(args.Grid, out var grid) ? new MapAssistView(args, grid.Value) : null;
        if (Selected is { } old)
        {
            Selected = Steps()
                .SelectMany(step => step.Issues)
                .FirstOrDefault(issue => issue.Problem == old.Problem && issue.Room == old.Room && issue.Cells.FirstOrDefault() == old.Cells.FirstOrDefault());
        }

        Ensure().Rebuild(args);
    }

    private void OnLinked(MapAssistLinkedEvent args)
    {
        _popup.PopupCursor(args.Count > 0
            ? Loc.GetString("map-assist-linked", ("count", args.Count))
            : Loc.GetString("map-assist-linked-none"));
    }

    private MapAssistPanel Ensure()
    {
        if (_panel != null)
            return _panel;

        _panel = new MapAssistPanel(this, _prototypes);
        _ui.WindowRoot.AddChild(_panel);
        LayoutContainer.SetAnchorPreset(_panel, LayoutContainer.LayoutPreset.TopRight);
        LayoutContainer.SetGrowHorizontal(_panel, LayoutContainer.GrowDirection.Begin);
        LayoutContainer.SetMarginTop(_panel, ScreenMargin);
        LayoutContainer.SetMarginRight(_panel, -ScreenMargin);

        _tag = new MapAssistTag { Visible = false };
        _ui.PopupRoot.AddChild(_tag);

        _overlay = new MapAssistOverlay(EntityManager, _eye, _timing, _resources, _ui, this);
        _overlays.AddOverlay(_overlay);
        return _panel;
    }

    private void Clear()
    {
        _panel?.Orphan();
        _tag?.Orphan();
        if (_overlay != null)
            _overlays.RemoveOverlay(_overlay);

        _panel = null;
        _tag = null;
        _overlay = null;
        _hinted = null;
        _report = new MapAssistReportEvent();
        View = null;
        Selected = null;
        Hint = null;
        Hover = null;
    }
}
