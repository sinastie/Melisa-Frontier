using System.Linq;
using System.Numerics;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Server.Popups;
using Content.Server.StationEvents.Components;
using Content.Server.Worldgen.Components.Debris;
using Content.Server._Mono.Cleanup;
using Content.Server._NF.PublicTransit.Components;
using Content.Shared.Administration;
using Content.Shared.Popups;
using Content.Shared.Station.Components;
using Content.Shared._LuaM.CCVar;
using Content.Shared._NF.Shipyard.Components;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Map.Components;
using Robust.Shared.Placement;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.Mapping;

public sealed partial class GridKeepSystem : EntitySystem
{
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const string Loose = "grid-";

    private readonly Dictionary<EntityUid, (EntityUid Grid, string Key)> _moved = new();
    private readonly HashSet<EntityUid> _lifted = new();
    private bool _enabled;
    private TimeSpan _delay;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GridKeepMarkerComponent, MapInitEvent>(OnMarkerInit);
        SubscribeLocalEvent<GridKeepMarkerComponent, EntParentChangedMessage>(OnMarkerMoved);
        SubscribeLocalEvent<GridKeepMarkerComponent, EntityTerminatingEvent>(OnMarkerGone);
        SubscribeLocalEvent<PlacementEntityEvent>(OnPlaced);
        SubscribeLocalEvent<PlacementTileEvent>(OnTile);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevel);
        Subs.CVar(_cfg, LuaMCVars.GridKeep, value => _enabled = value, true);
        Subs.CVar(_cfg, LuaMCVars.GridKeepMinutes, value => _delay = TimeSpan.FromMinutes(value), true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        foreach (var (marker, (grid, key)) in _moved.ToArray())
            Settle(marker, grid, key);

        _moved.Clear();

        foreach (var uid in _lifted.ToArray())
        {
            if (!TerminatingOrDeleted(uid) && TryComp<KeptGridComponent>(uid, out var kept) && TerminatingOrDeleted(kept.Marker))
                Unmark((uid, kept));
        }

        _lifted.Clear();

        var query = AllEntityQuery<KeptGridComponent>();
        while (query.MoveNext(out var uid, out var kept))
        {
            if (kept.Due is not { } due || due > _timing.CurTime)
                continue;

            Save((uid, kept));
            return;
        }
    }

    public Entity<KeptGridComponent>? Find(string key)
    {
        var query = AllEntityQuery<KeptGridComponent>();
        while (query.MoveNext(out var uid, out var kept))
        {
            if (kept.Key == key && !TerminatingOrDeleted(uid))
                return (uid, kept);
        }

        return null;
    }

    public bool IsKept(Entity<StationDataComponent> station)
    {
        return station.Comp.Grids.Any(grid => HasComp<KeptGridComponent>(grid));
    }

    public void Freeze()
    {
        if (_ticker.RunLevel == GameRunLevel.InRound)
            SaveAll();

        _writes.Wait();
    }

    private void OnRunLevel(GameRunLevelChangedEvent args)
    {
        if (args.Old == GameRunLevel.InRound && args.New != GameRunLevel.InRound)
            SaveAll();
    }

    private void OnMarkerInit(Entity<GridKeepMarkerComponent> ent, ref MapInitEvent args)
    {
        var grid = Transform(ent).GridUid;
        ent.Comp.Refusal = Refusal(grid);
        if (grid is { } uid && ent.Comp.Refusal == null)
            Mark(ent, uid, Origin(uid) ?? $"{Loose}{Guid.NewGuid().ToString("N")[..8]}");
        else
            QueueDel(ent);
    }

    private void OnMarkerMoved(Entity<GridKeepMarkerComponent> ent, ref EntParentChangedMessage args)
    {
        if (args.OldParent is { } old && TryComp<KeptGridComponent>(old, out var kept) && kept.Marker == ent.Owner)
            _moved.TryAdd(ent, (old, kept.Key));
    }

    private void OnMarkerGone(Entity<GridKeepMarkerComponent> ent, ref EntityTerminatingEvent args)
    {
        if (Transform(ent).GridUid is { } grid && TryComp<KeptGridComponent>(grid, out var kept) && kept.Marker == ent.Owner)
            _lifted.Add(grid);
    }

    private void OnPlaced(PlacementEntityEvent args)
    {
        if (args.PlacementEventAction == PlacementEventAction.Create && TryComp<GridKeepMarkerComponent>(args.EditedEntity, out var marker))
        {
            if (args.PlacerNetUserId is { } user && _players.TryGetSessionById(user, out var session))
                _popup.PopupCursor(Loc.GetString(marker.Refusal ?? "grid-keep-marked"), session, marker.Refusal == null ? PopupType.Medium : PopupType.MediumCaution);

            return;
        }

        if (TryComp(args.EditedEntity, out TransformComponent? xform))
            Touch(xform.GridUid);
    }

    private void OnTile(PlacementTileEvent args)
    {
        Touch(_transform.GetGrid(args.Coordinates));
    }

    private void Touch(EntityUid? grid)
    {
        if (TryComp<KeptGridComponent>(grid, out var kept))
            kept.Due ??= _timing.CurTime + _delay;
    }

    private string? Origin(EntityUid grid)
    {
        return CompOrNull<GridOriginComponent>(grid)?.Key;
    }

    private string? Refusal(EntityUid? uid)
    {
        if (!_enabled)
            return "grid-keep-refusal-off";

        if (uid is not { } grid)
            return "grid-keep-refusal-no-grid";

        if (HasComp<MapComponent>(grid))
            return "grid-keep-refusal-planet";

        if (Transform(grid).MapID != _ticker.DefaultMap)
            return "grid-keep-refusal-other-map";

        if (HasComp<ShuttleDeedComponent>(grid))
            return "grid-keep-refusal-ship";

        if (HasComp<OwnedDebrisComponent>(grid) || HasComp<LinkedLifecycleGridParentComponent>(grid) || HasComp<TransitShuttleComponent>(grid))
            return "grid-keep-refusal-temporary";

        if (HasComp<KeptGridComponent>(grid))
            return "grid-keep-refusal-already";

        return Origin(grid) is { } key && Find(key) != null ? "grid-keep-refusal-twin" : null;
    }

    private void Mark(EntityUid marker, EntityUid grid, string key)
    {
        var kept = EnsureComp<KeptGridComponent>(grid);
        kept.Key = key;
        kept.Marker = marker;
        kept.Due = _timing.CurTime;
        EnsureComp<CleanupImmuneComponent>(grid);
    }

    private void Unmark(Entity<KeptGridComponent> ent)
    {
        var key = ent.Comp.Key;
        Announce("grid-keep-lifted", key, Name(ent));
        RemComp<KeptGridComponent>(ent);
        if (key.StartsWith(Loose, StringComparison.Ordinal))
            RemComp<CleanupImmuneComponent>(ent);

        Retire(key);
    }

    private void Settle(EntityUid marker, EntityUid home, string key)
    {
        if (TerminatingOrDeleted(marker) || Transform(marker).GridUid == home)
            return;

        if (!TerminatingOrDeleted(home) && TryComp<MapGridComponent>(home, out var grid) && _map.GetAllTiles(home, grid).ToArray() is { Length: > 0 } tiles)
        {
            var spot = _transform.ToCoordinates(home, _transform.GetMapCoordinates(marker)).Position;
            var nearest = tiles.MinBy(tile => Vector2.DistanceSquared(_map.TileCenterToVector(home, grid, tile.GridIndices), spot));
            _transform.SetCoordinates(marker, _map.GridTileToLocal(home, grid, nearest.GridIndices));
            return;
        }

        if (!TerminatingOrDeleted(home))
            RemComp<KeptGridComponent>(home);

        if (Transform(marker).GridUid is not { } host || Refusal(host) != null)
        {
            QueueDel(marker);
            return;
        }

        var fresh = Origin(host) ?? key;
        Mark(marker, host, fresh);
        if (fresh != key)
            Retire(key);
    }

    private void Announce(string message, string key, string name)
    {
        _chat.SendAdminAnnouncement(Loc.GetString(message, ("key", key), ("name", name)), flagWhitelist: AdminFlags.Mapping);
    }
}
