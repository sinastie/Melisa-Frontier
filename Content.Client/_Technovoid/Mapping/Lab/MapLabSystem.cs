using System.Linq;
using System.Numerics;
using Content.Client._Technovoid.Mapping.Assist;
using Content.Client.Administration.Managers;
using Content.Client.Gameplay;
using Content.Client.Markers;
using Content.Client.SubFloor;
using Content.Client.UserInterface.Systems.DecalPlacer;
using Content.Shared._Technovoid.Mapping.Lab;
using Content.Shared.Administration;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Placement;
using Robust.Client.Placement.Modes;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers.Implementations;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Enums;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Mapping.Lab;

public enum MapLabTool : byte
{
    None,
    Pick,
    Move,
}

public sealed partial class MapLabSystem : EntitySystem
{
    [Dependency] private IClientAdminManager _admin = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private ILightManager _light = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlacementManager _placement = default!;
    [Dependency] private IStateManager _states = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private InputSystem _keys = default!;
    [Dependency] private MapAssistSystem _assist = default!;
    [Dependency] private MarkerSystem _markers = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SubFloorHideSystem _floors = default!;

    private const float Edge = 12f;
    private const float WindowTop = 78f;
    private static readonly TimeSpan MovePause = TimeSpan.FromSeconds(0.05);

    private readonly Dictionary<NetEntity, MapLabPlan> _plans = new();
    private readonly Dictionary<(string File, int Version), MapLabPlan?> _filePlans = new();
    private readonly Dictionary<NetEntity, TimeSpan> _waves = new();

    private MapLabHud? _hud;
    private MapLabStartWindow? _start;
    private MapLabOverlay? _overlay;
    private TimeSpan _stateAt;
    private TimeSpan _filesAt;
    private TimeSpan _movedAt;
    private NetEntity? _awaited;
    private NetEntity? _fallback;
    private (NetEntity Grid, Vector2 Grip)? _drag;
    private bool _held;
    private bool _saveHeld;
    private bool _leaving;

    public MapLabRoom? Room { get; private set; }
    public List<MapLabRoomInfo> Rooms { get; private set; } = new();
    public List<MapLabFile> Files { get; private set; } = new();
    public List<MapLabFile> GameFiles { get; private set; } = new();
    public NetEntity? Selected { get; private set; }
    public NetEntity? Focused { get; set; }
    public MapLabTool Tool { get; private set; }
    public bool ShowNames { get; set; } = true;
    public bool ShowMesh { get; set; }

    public MapLabGridInfo? Current => Room?.Grids.Find(grid => grid.Grid == Selected);
    public int Unsaved => Room?.Grids.Count(MapLabParts.Unsaved) ?? 0;
    public IReadOnlyDictionary<NetEntity, TimeSpan> Waves => _waves;
    public bool Allowed => _admin.HasFlag(AdminFlags.Mapping);
    public double AutosaveIn => Math.Max(0, (Room?.AutosaveIn ?? 0) - (_timing.RealTime - _stateAt).TotalSeconds);
    public bool HelperOpen => _assist.Open;
    public bool Erasing => _placement.Eraser;
    public bool? PlacingTile => _placement is { IsActive: true, Eraser: false, CurrentPermission: { } held } ? held.IsTile : null;

    public bool ShowMarkers
    {
        get => _markers.MarkersVisible;
        set => _markers.MarkersVisible = value;
    }

    public bool ShowPipes
    {
        get => _floors.ShowAll;
        set => _floors.ShowAll = value;
    }

    public bool ShowLight
    {
        get => _light.Enabled;
        set => _light.Enabled = value;
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<MapLabStateEvent>(OnState);
        SubscribeNetworkEvent<MapLabFilesEvent>(OnFiles);
        SubscribeNetworkEvent<MapLabFilePlanEvent>(OnFilePlan);
        SubscribeNetworkEvent<MapLabGridPlanEvent>(ev => _plans[ev.Grid] = ev.Plan);
        SubscribeNetworkEvent<MapLabNoticeEvent>(OnNotice);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _start?.Close();
        Clear();
    }

    public void ToggleStart()
    {
        if (Room != null)
        {
            _hud?.Panel.Reveal();
            return;
        }

        if (_start is { IsOpen: true })
        {
            _start.Close();
            return;
        }

        if (Allowed)
            OpenStart();
    }

    public double SavedAgo(MapLabGridInfo grid)
    {
        return grid.SavedAgo + (_timing.RealTime - _stateAt).TotalSeconds;
    }

    public double SavedAgo(MapLabVersion version)
    {
        return version.Ago + (_timing.RealTime - _filesAt).TotalSeconds;
    }

    public MapLabPlan? Plan(NetEntity grid)
    {
        return _plans.GetValueOrDefault(grid);
    }

    public MapLabPlan? Plan(string file, int version)
    {
        if (_filePlans.TryGetValue((file, version), out var plan))
            return plan;

        _filePlans[(file, version)] = null;
        RaiseNetworkEvent(new MapLabPlanRequestEvent(file, version));
        return null;
    }

    public LocId? NameError(NetEntity grid, string text)
    {
        var name = MapLab.CleanName(text);
        if (name.Length == 0)
            return "maplab-name-empty";

        return Room?.Grids.Any(other => other.Grid != grid && string.Equals(other.Label, name, StringComparison.OrdinalIgnoreCase)) == true
            ? "maplab-name-taken"
            : null;
    }

    public void Select(NetEntity? grid)
    {
        Selected = grid;
        _hud?.Refresh();
    }

    public void Rename(MapLabGridInfo grid, string text)
    {
        var name = MapLab.CleanName(text);
        if (name == grid.Label || NameError(grid.Grid, name) != null)
            return;

        grid.Label = name;
        RaiseNetworkEvent(new MapLabRenameEvent(grid.Grid, name, grid.Kind));
        _hud?.Refresh();
    }

    public void SetKind(MapLabGridInfo grid, MapLabKind kind)
    {
        grid.Kind = kind;
        RaiseNetworkEvent(new MapLabRenameEvent(grid.Grid, grid.Label, kind));
    }

    public void Act(MapLabAction action)
    {
        if (Current is not { } grid)
        {
            _hud?.Toast.Say(Loc.GetString("maplab-notice-pick-grid"), true);
            return;
        }

        if (action == MapLabAction.Save && _hud?.Panel.Commit(grid.Grid) == false)
            return;

        RaiseNetworkEvent(new MapLabGridEvent(grid.Grid, action));
    }

    public void Swap(string from, string to)
    {
        if (Selected is { } grid)
            RaiseNetworkEvent(new MapLabSwapTileEvent(grid, from, to));
    }

    public void NewGrid()
    {
        RaiseNetworkEvent(new MapLabNewGridEvent());
    }

    public void SaveAll()
    {
        if (Selected is { } grid && _hud?.Panel.Commit(grid) == false)
            return;

        RaiseNetworkEvent(new MapLabSaveAllEvent());
    }

    public void Undo()
    {
        RaiseNetworkEvent(new MapLabUndoEvent());
    }

    public void NameRoom(string text)
    {
        if (Room is not { } room || MapLab.CleanName(text) is not { Length: > 0 } name)
            return;

        room.Label = name;
        RaiseNetworkEvent(new MapLabRoomNameEvent(name));
    }

    public void SetSpaceLight(int light)
    {
        if (Room is not { } room || room.Light == light)
            return;

        room.Light = light;
        RaiseNetworkEvent(new MapLabLightEvent(light));
    }

    public void Create(string text)
    {
        RaiseNetworkEvent(new MapLabCreateEvent(MapLab.CleanName(text)));
    }

    public void Visit(int map)
    {
        RaiseNetworkEvent(new MapLabVisitEvent(map));
    }

    public void Place(MapLabFile file, int version, bool newRoom)
    {
        RaiseNetworkEvent(new MapLabPlaceEvent(file.Id, version, newRoom));
    }

    public void Leave(bool save)
    {
        _leaving = true;
        RaiseNetworkEvent(new MapLabLeaveEvent(save));
    }

    public void Preset(bool build)
    {
        ShowNames = build;
        ShowMarkers = build;
        ShowLight = !build;
        ShowPipes = false;
        ShowMesh = false;
        _hud?.Refresh();
    }

    public void OpenItems()
    {
        Tool = MapLabTool.None;
        _ui.GetUIController<EntitySpawningUIController>().ToggleWindow();
    }

    public void OpenTiles()
    {
        Tool = MapLabTool.None;
        _ui.GetUIController<TileSpawningUIController>().ToggleWindow();
    }

    public void OpenDecals()
    {
        Tool = MapLabTool.None;
        _ui.GetUIController<DecalPlacerUIController>().ToggleWindow();
    }

    public void ToggleEraser()
    {
        Tool = MapLabTool.None;
        _placement.ToggleEraser();
    }

    public void ToggleHelper()
    {
        _assist.SetOpen(!_assist.Open);
    }

    public void ToggleTool(MapLabTool tool)
    {
        _drag = null;
        Tool = Tool == tool ? MapLabTool.None : tool;
        if (Tool == MapLabTool.None)
            return;

        _placement.Clear();
        _hud?.Toast.Say(Loc.GetString(Tool == MapLabTool.Move ? "maplab-hint-move" : "maplab-hint-pick"));
    }

    public UIBox2 WorkArea()
    {
        var area = _eye.MainViewport is Control view ? view.GlobalRect : _ui.WindowRoot.GlobalRect;
        if (_hud?.Panel is { } panel && panel.Position.X < Edge * 3)
            area.Left = MathF.Min(MathF.Max(area.Left, panel.GlobalRect.Right), area.Right);

        return area;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (Room == null)
            return;

        foreach (var (grid, start) in _waves.ToArray())
        {
            if (_timing.RealTime - start > MapLabOverlay.WaveLength)
                _waves.Remove(grid);
        }

        if (Tool != MapLabTool.None && _placement.IsActive)
            Tool = MapLabTool.None;

        var save = _input.IsKeyDown(Keyboard.Key.S) && (_input.IsKeyDown(Keyboard.Key.Control) || _input.IsKeyDown(Keyboard.Key.LSystem));
        if (save && !_saveHeld && Selected != null)
            Act(MapLabAction.Save);

        _saveHeld = save;
        FollowMouse();
        _hud?.Arrange();
    }

    private void FollowMouse()
    {
        var held = _keys.CmdStates.GetState(EngineKeyFunctions.Use) == BoundKeyState.Down;
        var pressed = held && !_held;
        _held = held;
        if (_drag is { } drag)
        {
            Drag(drag.Grid, drag.Grip, !held);
            return;
        }

        if (!pressed || _placement.IsActive || _ui.CurrentlyHovered is not IViewportControl)
            return;

        var mouse = _eye.PixelToMap(_input.MouseScreenPosition);
        if (Tool == MapLabTool.Pick)
        {
            Pick(mouse);
            return;
        }

        if (!_map.TryFindGridAt(mouse, out var uid, out _))
            return;

        var grid = GetNetEntity(uid);
        if (Room?.Grids.Any(entry => entry.Grid == grid) != true)
            return;

        Select(grid);
        if (Tool == MapLabTool.Move)
            _drag = (grid, Vector2.Transform(mouse.Position, _transform.GetInvWorldMatrix(uid)));
    }

    private void Drag(NetEntity grid, Vector2 grip, bool final)
    {
        if (final)
            _drag = null;
        else if (_timing.RealTime - _movedAt < MovePause)
            return;

        if (!TryGetEntity(grid, out var uid) || !TryComp(uid, out TransformComponent? xform))
        {
            _drag = null;
            return;
        }

        var mouse = _eye.PixelToMap(_input.MouseScreenPosition);
        if (mouse.MapId != xform.MapID)
            return;

        _movedAt = _timing.RealTime;
        var origin = mouse.Position - _transform.GetWorldRotation(xform).RotateVec(grip);
        RaiseNetworkEvent(new MapLabMoveEvent(grid, origin, final));
    }

    private void Pick(MapCoordinates mouse)
    {
        Tool = MapLabTool.None;
        if (_states.CurrentState is GameplayStateBase state && state.GetClickedEntity(mouse) is { } target &&
            Prototype(target) is { HideSpawnMenu: false, Abstract: false } prototype)
        {
            _placement.BeginPlacing(new PlacementInformation
            {
                EntityType = prototype.ID,
                PlacementOption = prototype.PlacementMode,
                IsTile = false,
            });
            return;
        }

        if (!_map.TryFindGridAt(mouse, out var uid, out var grid) || !_map.TryGetTileRef(uid, grid, mouse.Position, out var tile))
            return;

        _placement.BeginPlacing(new PlacementInformation
        {
            IsTile = true,
            TileType = tile.Tile.TypeId,
            PlacementOption = nameof(AlignTileAny),
        });
    }

    private void OnState(MapLabStateEvent ev)
    {
        var entered = ev.Room != null && ev.Room.Map != Room?.Map;
        var left = ev.Room == null && Room != null;
        _stateAt = _timing.RealTime;
        Room = ev.Room;
        Rooms = ev.Rooms;
        if (left)
        {
            Clear();
            if (_leaving && Allowed)
                OpenStart();

            _leaving = false;
            return;
        }

        if (entered)
        {
            _start?.Close();
            _leaving = false;
            Selected = _awaited ?? Room!.Grids.FirstOrDefault()?.Grid;
            if (_hud == null)
            {
                _hud = new MapLabHud(this);
                _overlay = new MapLabOverlay(this, EntityManager, _timing);
                _overlays.AddOverlay(_overlay);
            }

            Preset(true);
        }

        if (Room != null && Current == null && Selected != _awaited)
            Selected = Room.Grids.Any(grid => grid.Grid == _fallback) ? _fallback : null;

        if (Current != null)
            _awaited = null;

        _hud?.Refresh();
        _start?.Refresh();
    }

    private void OnFiles(MapLabFilesEvent ev)
    {
        _filesAt = _timing.RealTime;
        if (ev.Game)
            GameFiles = ev.Files;
        else
            Files = ev.Files;

        _hud?.RefreshFiles();
        _start?.RefreshFiles();
    }

    private void OnFilePlan(MapLabFilePlanEvent ev)
    {
        _filePlans[(ev.File, ev.Version)] = ev.Plan;
    }

    private void OnNotice(MapLabNoticeEvent ev)
    {
        if (ev.Grid is { } grid)
        {
            if (ev.Wave)
                _waves[grid] = _timing.RealTime;

            _fallback = grid;
            if (ev.Focus || Room?.Grids.Any(entry => entry.Grid == grid) != true)
            {
                Selected = grid;
                _awaited = grid;
            }

            if (ev.Focus)
            {
                Focused = grid;
                _hud?.Panel.Reveal();
            }

            _hud?.Refresh();
        }

        if (_hud != null)
            _hud.Toast.Say(ev.Text, ev.Kind == MapLabNoticeKind.Bad, ev.Undo);
        else
            _start?.Say(ev.Text);
    }

    private void OpenStart()
    {
        if (_start is { IsOpen: true })
            return;

        _start = new MapLabStartWindow(this);
        _start.OnClose += () =>
        {
            _start = null;
            RaiseNetworkEvent(new MapLabWatchEvent(false));
        };
        RaiseNetworkEvent(new MapLabWatchEvent(true));
        _start.OpenCentered();
    }

    private void Clear()
    {
        if (_hud == null)
            return;

        _hud.Remove();
        _hud = null;
        if (_overlay != null)
            _overlays.RemoveOverlay(_overlay);

        _overlay = null;
        _drag = null;
        _awaited = null;
        _fallback = null;
        _plans.Clear();
        _waves.Clear();
        Room = null;
        Selected = null;
        Focused = null;
        Tool = MapLabTool.None;
        _placement.Clear();
        _assist.SetOpen(false);
        ShowMarkers = false;
        ShowPipes = false;
        ShowLight = true;
    }
}
