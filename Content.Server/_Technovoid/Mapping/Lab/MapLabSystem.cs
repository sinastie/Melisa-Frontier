using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Content.Server.Administration.Managers;
using Content.Server.GameTicking;
using Content.Shared._Technovoid.Mapping.Lab;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Content.Shared.Decals;
using Content.Shared.GameTicking;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Placement;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._Technovoid.Mapping.Lab;

public sealed partial class MapLabSystem : EntitySystem
{
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private MapperGuardSystem _guard = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const string FreshName = "grid";
    private static readonly TimeSpan Beat = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan Settling = TimeSpan.FromSeconds(0.1);
    private static readonly TimeSpan PlanRest = TimeSpan.FromSeconds(2);

    private readonly ConcurrentQueue<Action> _done = new();
    private readonly Dictionary<MapId, LabRoom> _rooms = new();
    private readonly Dictionary<EntityUid, LabGrid> _grids = new();
    private readonly Dictionary<ICommonSession, Viewer> _viewers = new();
    private readonly List<(MapCoordinates Spot, ICommonSession User, TimeSpan Due)> _touches = new();
    private TimeSpan _beat;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlacementEntityEvent>(OnPlaced);
        SubscribeLocalEvent<PlacementTileEvent>(OnTile);
        SubscribeLocalEvent<MapperEditedEvent>(OnCarried);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypes);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);
        Listen<RequestDecalPlacementEvent>((ev, session) => Touch(ev.Coordinates, session));
        Listen<RequestDecalRemovalEvent>((ev, session) => Touch(ev.Coordinates, session));
        Listen<MapLabWatchEvent>(OnWatch);
        ListenRooms();
        ListenGrids();
        ListenPlans();
        _players.PlayerStatusChanged += OnStatus;
        LoadWorks();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _players.PlayerStatusChanged -= OnStatus;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        while (_done.TryDequeue(out var finish))
            finish();

        var now = _timing.CurTime;
        for (var i = _touches.Count - 1; i >= 0; i--)
        {
            var (spot, user, due) = _touches[i];
            if (due > now)
                continue;

            _touches.RemoveAt(i);
            Touch(spot, user);
        }

        if (now < _beat)
            return;

        _beat = now + Beat;
        Tidy(now);
        foreach (var session in _players.Sessions)
            Show(session);
    }

    private void Listen<T>(Action<T, ICommonSession> handler) where T : EntityEventArgs
    {
        SubscribeNetworkEvent<T>((ev, args) =>
        {
            if (_admins.HasAdminFlag(args.SenderSession, AdminFlags.Mapping))
                handler(ev, args.SenderSession);
        });
    }

    private void OnWatch(MapLabWatchEvent ev, ICommonSession session)
    {
        var viewer = _viewers.GetOrNew(session);
        viewer.Open = ev.Open;
        viewer.Hash = 0;
        if (!ev.Open)
            return;

        viewer.Files = -1;
        viewer.Game = false;
        viewer.Plans.Clear();
        ScanGame();
    }

    private void OnStatus(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus != SessionStatus.Disconnected)
            return;

        _viewers.Remove(args.Session);
        foreach (var uid in _grids.Keys.ToArray())
            Keep(uid, args.Session.UserId);
    }

    private void OnCleanup(RoundRestartCleanupEvent args)
    {
        KeepAll();
        _rooms.Clear();
        _grids.Clear();
        _touches.Clear();
        _trash.Clear();
        _bin = null;
    }

    private void OnPlaced(PlacementEntityEvent args)
    {
        if (args.PlacerNetUserId is { } user && _players.TryGetSessionById(user, out var session) && TryComp(args.EditedEntity, out TransformComponent? xform))
            Touch(xform.GridUid, session);
    }

    private void OnCarried(ref MapperEditedEvent args)
    {
        Touch(args.Grid, args.User);
    }

    private void OnTile(PlacementTileEvent args)
    {
        if (args.PlacerNetUserId is not { } user || !_players.TryGetSessionById(user, out var session))
            return;

        Touch(_transform.GetGrid(args.Coordinates), session);
        _touches.Add((_transform.ToMapCoordinates(args.Coordinates), session, _timing.CurTime + Settling));
    }

    private void Touch(NetCoordinates coordinates, ICommonSession session)
    {
        var spot = GetCoordinates(coordinates);
        if (spot.IsValid(EntityManager))
            Touch(_transform.GetGrid(spot), session);
    }

    private void Touch(MapCoordinates spot, ICommonSession session)
    {
        if (_map.TryFindGridAt(spot, out var uid, out _))
            Touch(uid, session);
    }

    private void Touch(EntityUid? target, ICommonSession session)
    {
        if (target is not { } uid || !HasComp<MapGridComponent>(uid) || HasComp<MapComponent>(uid) || !_guard.Frozen(uid))
            return;

        var grid = _grids.GetOrNew(uid);
        grid.Edits++;
        grid.Author ??= session.Name;
        grid.Builders[session.UserId] = session.Name;
    }

    private void Tidy(TimeSpan now)
    {
        foreach (var uid in _grids.Keys.ToArray())
        {
            if (TerminatingOrDeleted(uid))
                _grids.Remove(uid);
        }

        Sweep(now);
        foreach (var (map, room) in _rooms.ToArray())
        {
            if (!_guard.Frozen(map))
            {
                _rooms.Remove(map);
                continue;
            }

            if (now < room.Autosave)
                continue;

            room.Autosave = now + Pause;
            foreach (var grid in GridsOn(map))
                Keep(grid);
        }
    }

    private void Show(ICommonSession session)
    {
        var map = RoomOf(session);
        if (!_viewers.TryGetValue(session, out var viewer) && map == null)
            return;

        if (!_admins.HasAdminFlag(session, AdminFlags.Mapping))
        {
            if (_viewers.Remove(session))
                RaiseNetworkEvent(new MapLabStateEvent(null, new List<MapLabRoomInfo>()), session);

            if (map is not { } closed || !HasComp<MapperGhostComponent>(session.AttachedEntity))
                return;

            foreach (var uid in Unsaved(closed, session))
                Keep(uid, session.UserId);

            _guard.Leave(session.AttachedEntity!.Value);
            return;
        }

        if (viewer == null)
        {
            _viewers[session] = viewer = new Viewer();
            ScanGame();
        }

        var hash = new HashCode();
        var room = map is { } id ? Describe(id, session, ref hash) : null;
        var rooms = Rooms(ref hash);
        var code = hash.ToHashCode();
        if (viewer.Hash != code)
        {
            viewer.Hash = code;
            RaiseNetworkEvent(new MapLabStateEvent(room, rooms), session);
        }

        if (map == null && !viewer.Open)
        {
            _viewers.Remove(session);
            return;
        }

        if (viewer.Files != _revision)
        {
            viewer.Files = _revision;
            RaiseNetworkEvent(new MapLabFilesEvent(Works(session), false), session);
        }

        if (!viewer.Game && _game is { } game)
        {
            viewer.Game = true;
            RaiseNetworkEvent(new MapLabFilesEvent(game.Values.OrderBy(file => file.Label).ToList(), true), session);
        }

        if (map is { } place)
            ShowPlans(place, session, viewer);
    }

    private MapLabRoom Describe(MapId map, ICommonSession session, ref HashCode hash)
    {
        var room = Room(map);
        var info = new MapLabRoom
        {
            Map = (int) map,
            Label = room.Label,
            Light = room.Light,
            AutosaveIn = Math.Max(0, (room.Autosave - _timing.CurTime).TotalSeconds),
        };

        hash.Add(map);
        hash.Add(room.Label);
        hash.Add(room.Light);
        hash.Add(room.Autosave);
        foreach (var uid in GridsOn(map).Select(grid => grid.Owner).Order())
        {
            var grid = _grids.GetOrNew(uid);
            var stamp = grid.Stamps.GetValueOrDefault(session.UserId);
            var entry = new MapLabGridInfo
            {
                Grid = GetNetEntity(uid),
                Label = Label(uid),
                Author = grid.Author,
                Kind = grid.Kind,
                Mine = grid.Builders.ContainsKey(session.UserId),
                Version = stamp?.Version ?? 0,
                SavedAgo = stamp == null ? 0 : (DateTime.UtcNow - stamp.At).TotalSeconds,
            };

            if (stamp is { Version: > 0 })
                entry.Status = stamp.Edits == grid.Edits ? MapLabStatus.Saved : MapLabStatus.Dirty;
            else
                entry.Status = entry.Mine ? MapLabStatus.Never : MapLabStatus.Foreign;

            info.Grids.Add(entry);
            hash.Add(entry.Grid);
            hash.Add(entry.Label);
            hash.Add(entry.Author);
            hash.Add(entry.Kind);
            hash.Add(entry.Status);
            hash.Add(entry.Mine);
            hash.Add(entry.Version);
        }

        return info;
    }

    private List<MapLabRoomInfo> Rooms(ref HashCode hash)
    {
        var rooms = new List<MapLabRoomInfo>();
        foreach (var map in _guard.Opened.Where(_guard.Frozen).OrderBy(map => (int) map))
        {
            var room = Room(map);
            var info = new MapLabRoomInfo((int) map, room.Label, room.Owner, GridsOn(map).Count);
            rooms.Add(info);
            hash.Add(info.Map);
            hash.Add(info.Name);
            hash.Add(info.Grids);
        }

        return rooms;
    }

    private void Tell(ICommonSession session, string text, MapLabNoticeKind kind = MapLabNoticeKind.Good, EntityUid? grid = null, bool wave = false, bool undo = false, bool focus = false)
    {
        RaiseNetworkEvent(new MapLabNoticeEvent(text, kind, GetNetEntity(grid), wave, undo, focus), session);
    }

    private TimeSpan Pause => TimeSpan.FromSeconds(Math.Max(60f, _cfg.GetCVar(CCVars.AutosaveInterval)));

    private MapId? RoomOf(ICommonSession session)
    {
        return TryComp(session.AttachedEntity, out TransformComponent? xform) && _guard.Frozen(xform.MapID) ? xform.MapID : null;
    }

    private LabRoom Room(MapId map)
    {
        if (_rooms.TryGetValue(map, out var room))
            return room;

        room = new LabRoom
        {
            Label = Loc.GetString("maplab-room-default", ("map", ((int) map).ToString())),
            Autosave = _timing.CurTime + Pause,
        };
        _rooms[map] = room;
        return room;
    }

    private List<Entity<MapGridComponent>> GridsOn(MapId map)
    {
        var grids = new List<Entity<MapGridComponent>>();
        var query = AllEntityQuery<MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var grid, out var xform))
        {
            if (xform.MapID == map && xform.MapUid != uid && !TerminatingOrDeleted(uid))
                grids.Add((uid, grid));
        }

        return grids;
    }

    private bool TryGrid(ICommonSession session, NetEntity target, [NotNullWhen(true)] out Entity<MapGridComponent>? grid)
    {
        grid = null;
        if (RoomOf(session) is not { } map || !TryGetEntity(target, out var uid) || TerminatingOrDeleted(uid) ||
            !TryComp(uid, out MapGridComponent? comp) || HasComp<MapComponent>(uid) || Transform(uid.Value).MapID != map)
            return false;

        grid = (uid.Value, comp);
        return true;
    }

    private string Label(EntityUid uid)
    {
        var name = Name(uid).Trim();
        return name == FreshName ? string.Empty : name;
    }

    private Box2 WorldBox(Entity<MapGridComponent> grid)
    {
        return _transform.GetWorldMatrix(grid.Owner).TransformBox(grid.Comp.LocalAABB);
    }

    private sealed class LabRoom
    {
        public string Label = string.Empty;
        public string? Owner;
        public int Light;
        public TimeSpan Autosave;
    }

    private sealed class LabGrid
    {
        public string? Author;
        public MapLabKind Kind;
        public int Edits;
        public readonly Dictionary<NetUserId, string> Builders = new();
        public readonly Dictionary<NetUserId, Stamp> Stamps = new();
        public MapLabPlan? Plan;
        public (int Edits, int Tiles, int Turns) PlanKey;
        public TimeSpan PlanDue;
    }

    private sealed class Viewer
    {
        public bool Open;
        public int Hash;
        public int Files = -1;
        public bool Game;
        public readonly Dictionary<EntityUid, MapLabPlan> Plans = new();
    }
}
