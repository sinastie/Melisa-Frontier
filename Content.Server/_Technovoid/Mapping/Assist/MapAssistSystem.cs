using System.Linq;
using Content.Server.Administration.Managers;
using Content.Server.Atmos.EntitySystems;
using Content.Server.DeviceNetwork.Systems;
using Content.Server.NodeContainer.EntitySystems;
using Content.Shared._Technovoid.Mapping.Assist;
using Content.Shared.Administration;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.DeviceNetwork.Systems;
using Content.Shared.Ghost;
using Content.Shared.Maps;
using Robust.Shared.Enums;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.Mapping.Assist;

public sealed partial class MapAssistSystem : EntitySystem
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private DeviceListSystem _devices = default!;
    [Dependency] private MapperGuardSystem _mapper = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    private const int TileLimit = 20000;
    private const int AreaLimit = 512 * 512;
    private const double TickBudget = 2;
    private static readonly TimeSpan Delay = TimeSpan.FromSeconds(0.5);

    private readonly Dictionary<ICommonSession, EntityUid?> _viewers = new();
    private readonly Dictionary<EntityUid, GridState> _grids = new();
    private readonly Stopwatch _stopwatch = new();
    private TimeSpan _nextLook;

    public override void Initialize()
    {
        base.Initialize();
        InitializeQueries();
        SubscribeNetworkEvent<MapAssistWatchEvent>(OnWatch);
        SubscribeNetworkEvent<MapAssistGotoEvent>(OnGoto);
        SubscribeNetworkEvent<MapAssistLinkEvent>(OnLink);
        SubscribeLocalEvent<TileChangedEvent>(OnTileChanged);
        SubscribeLocalEvent<AnchorStateChangedEvent>(OnAnchorChanged);
        SubscribeLocalEvent<NodeGroupsRebuilt>(OnNodesRebuilt);
        SubscribeLocalEvent<AirtightChanged>(OnAirtightChanged);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _viewers.Clear();
        _grids.Clear();
    }

    public void Toggle(ICommonSession player)
    {
        RaiseNetworkEvent(new MapAssistToggleEvent(), player);
    }

    public MapAssistReportEvent Check(Entity<MapGridComponent> grid)
    {
        var work = new MapAssistWork();
        using var steps = Analyze(grid, work).GetEnumerator();
        while (steps.MoveNext())
        {
        }

        return work.Report;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_viewers.Count == 0)
            return;

        var now = _timing.RealTime;
        if (now >= _nextLook)
        {
            _nextLook = now + Delay;
            LookAround(now);
        }

        _stopwatch.Restart();
        foreach (var (uid, state) in _grids)
        {
            if (!TryComp(uid, out MapGridComponent? grid))
                continue;

            if (state.Steps == null)
            {
                if (state.Due is not { } due || due > now)
                    continue;

                state.Due = null;
                state.Work = new MapAssistWork();
                state.Steps = Analyze((uid, grid), state.Work).GetEnumerator();
            }

            while (_stopwatch.Elapsed.TotalMilliseconds < TickBudget)
            {
                if (state.Steps.MoveNext())
                    continue;

                state.Steps.Dispose();
                state.Steps = null;
                state.Ready = state.Work;
                state.Work = null;
                foreach (var (session, watched) in _viewers)
                {
                    if (watched == uid && state.Ready != null)
                        RaiseNetworkEvent(state.Ready.Report, session);
                }

                break;
            }
        }
    }

    private void LookAround(TimeSpan now)
    {
        foreach (var (session, current) in _viewers.ToArray())
        {
            if (session.Status != SessionStatus.InGame || !Allowed(session))
            {
                _viewers.Remove(session);
                continue;
            }

            var grid = FindGrid(session, current);
            if (grid == current)
                continue;

            _viewers[session] = grid;
            if (grid is not { } uid)
            {
                RaiseNetworkEvent(new MapAssistReportEvent(), session);
                continue;
            }

            if (!_grids.TryGetValue(uid, out var state))
                _grids[uid] = new GridState { Due = now };
            else if (state.Ready != null)
                RaiseNetworkEvent(state.Ready.Report, session);
        }

        foreach (var uid in _grids.Keys.ToArray())
        {
            if (!_viewers.ContainsValue(uid))
                _grids.Remove(uid);
        }
    }

    private EntityUid? FindGrid(ICommonSession session, EntityUid? current)
    {
        if (!TryComp(session.AttachedEntity, out TransformComponent? xform) || xform.MapUid is not { } map)
            return null;

        if (xform.GridUid is { } grid)
            return grid;

        if (TryComp(current, out TransformComponent? old) && old.MapUid == map)
            return current;

        EntityUid? nearest = null;
        var best = float.MaxValue;
        var position = _transform.GetWorldPosition(xform);
        var query = AllEntityQuery<MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var gridXform))
        {
            if (gridXform.MapUid != map || uid == map)
                continue;

            var distance = (_transform.GetWorldPosition(gridXform) - position).LengthSquared();
            if (distance >= best)
                continue;

            best = distance;
            nearest = uid;
        }

        return nearest;
    }

    private bool Allowed(ICommonSession session)
    {
        return _admin.HasAdminFlag(session, AdminFlags.Mapping) && (!_mapper.Narrowed(session) || _mapper.Frozen(session.AttachedEntity));
    }

    private void OnWatch(MapAssistWatchEvent args, EntitySessionEventArgs session)
    {
        if (!args.Open)
        {
            _viewers.Remove(session.SenderSession);
            if (_viewers.Count == 0)
                _grids.Clear();
            return;
        }

        if (!Allowed(session.SenderSession))
            return;

        _viewers[session.SenderSession] = null;
        _nextLook = TimeSpan.Zero;
        if (FindGrid(session.SenderSession, null) == null)
            RaiseNetworkEvent(new MapAssistReportEvent(), session.SenderSession);
    }

    private void OnGoto(MapAssistGotoEvent args, EntitySessionEventArgs session)
    {
        if (!Allowed(session.SenderSession)
            || !_viewers.TryGetValue(session.SenderSession, out var watched)
            || !TryComp(watched, out MapGridComponent? grid)
            || session.SenderSession.AttachedEntity is not { } player
            || !HasComp<GhostComponent>(player)
            || !grid.LocalAABB.Enlarged(2f).Contains(args.Tile))
        {
            return;
        }

        _transform.SetCoordinates(player, _map.GridTileToLocal(watched.Value, grid, args.Tile));
    }

    private void OnLink(MapAssistLinkEvent args, EntitySessionEventArgs session)
    {
        if (!Allowed(session.SenderSession)
            || !_viewers.TryGetValue(session.SenderSession, out var watched)
            || watched is not { } grid
            || !_grids.TryGetValue(grid, out var state)
            || state.Ready is not { } work
            || !TryGetEntity(args.Alarm, out var alarm)
            || !work.Links.TryGetValue(alarm.Value, out var found)
            || !TryComp(alarm, out DeviceListComponent? list))
        {
            return;
        }

        var devices = found.Where(uid => Exists(uid)).Take(list.DeviceLimit).ToList();
        if (_devices.UpdateDeviceList(alarm.Value, devices, deviceList: list) != DeviceListUpdateResult.UpdateOk)
            devices.Clear();

        RaiseNetworkEvent(new MapAssistLinkedEvent(devices.Count), session.SenderSession);
        MarkDirty(grid);
    }

    private void OnTileChanged(ref TileChangedEvent args)
    {
        MarkDirty(args.Entity.Owner);
    }

    private void OnAnchorChanged(ref AnchorStateChangedEvent args)
    {
        MarkDirty(args.Transform.GridUid);
    }

    private void OnNodesRebuilt(ref NodeGroupsRebuilt args)
    {
        if (_grids.Count > 0 && TryComp(args.NodeOwner, out TransformComponent? xform))
            MarkDirty(xform.GridUid);
    }

    private void OnAirtightChanged(ref AirtightChanged args)
    {
        MarkDirty(args.Position.Grid);
    }

    private void MarkDirty(EntityUid? grid)
    {
        if (grid is { } uid && _grids.TryGetValue(uid, out var state))
            state.Due ??= _timing.RealTime + Delay;
    }

    private sealed class GridState
    {
        public TimeSpan? Due;
        public IEnumerator<bool>? Steps;
        public MapAssistWork? Work;
        public MapAssistWork? Ready;
    }
}
