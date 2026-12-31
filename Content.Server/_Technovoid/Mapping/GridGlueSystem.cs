using System.Linq;
using System.Numerics;
using Content.Server.Decals;
using Content.Server._Technovoid.Mapping.Lab;
using Content.Server.StationEvents.Components;
using Content.Server.Worldgen.Components.Debris;
using Content.Shared._LuaM.CCVar;
using Content.Shared._Technovoid.Mapping;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared.Decals;
using Content.Shared.Shuttles.Components;
using Content.Shared.Station.Components;
using Robust.Server.Physics;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Map.Events;
using Robust.Shared.Network;
using Robust.Shared.Placement;
using Robust.Shared.Utility;

namespace Content.Server._Technovoid.Mapping;

public sealed partial class GridGlueSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private GridFixtureSystem _fixtures = default!;
    [Dependency] private DecalSystem _decals = default!;

    private const double Skew = Math.PI / 12;
    private const float LiveReach = 32f;
    private const int FxLimit = 512;
    private const string FreshName = "grid";
    private static readonly Vector2i[] Sides = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    private readonly Dictionary<EntityUid, List<(Vector2i GridIndices, Tile Tile)>> _stitches = new();
    private readonly List<(EntityUid First, EntityUid Second, NetUserId? User)> _bridges = new();
    private readonly Dictionary<EntityUid, EntityUid> _spent = new();
    private readonly Dictionary<NetUserId, GridGlueFxEvent> _fx = new();
    private bool _enabled;
    private float _reach;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlacementTileEvent>(OnTile);
        SubscribeLocalEvent<BeforeSerializationEvent>(_ => SetSplitting(true));
        SubscribeLocalEvent<AfterSerializationEvent>(_ => SetSplitting(false));
        Subs.CVar(_cfg, LuaMCVars.GridGlue, value => _enabled = value, true);
        Subs.CVar(_cfg, LuaMCVars.GridGlueReach, value => _reach = value, true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        foreach (var (host, tiles) in _stitches)
        {
            if (TerminatingOrDeleted(host) || !TryComp(host, out MapGridComponent? grid))
                continue;

            _map.SetTiles(host, grid, tiles);
        }

        _stitches.Clear();

        foreach (var (piece, host) in _spent)
            Discard(piece, host);

        foreach (var (first, second, user) in _bridges)
            Sew(first, second, user);

        _bridges.Clear();
        _spent.Clear();

        foreach (var (user, fx) in _fx)
        {
            if (fx.Glued.Count + fx.Loose.Count > 0 && _players.TryGetSessionById(user, out var session))
                RaiseNetworkEvent(fx, session);
        }

        _fx.Clear();
    }

    public (int Joined, int Left) JoinAll(EntityUid map, Vector2? center = null)
    {
        var live = _map.IsInitialized(map);
        var grids = new List<Entity<MapGridComponent>>();
        var query = AllEntityQuery<MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var grid, out var xform))
        {
            if (xform.MapUid == map && uid != map && (!live || Joinable(uid) &&
                    (HasComp<GluedGridComponent>(uid) || center is { } spot && Gap((uid, grid), spot) <= LiveReach)))
                grids.Add((uid, grid));
        }

        var total = grids.Count;
        var joined = 0;
        while (grids.Count > 1)
        {
            var host = grids.MaxBy(_map.GetFilledTileCount);
            grids.Remove(host);

            int next;
            while ((next = grids.FindIndex(piece => (!live || Gap(host, piece) <= _reach) && Aligned(host, piece, out _))) >= 0)
            {
                Hold(host);
                Join(host, grids[next]);
                grids.RemoveAt(next);
                joined++;
            }
        }

        return (joined, Math.Max(0, total - joined - 1));
    }

    public EntityUid? SewNearest(EntityUid uid, float reach, NetUserId user)
    {
        if (!TryComp(uid, out MapGridComponent? grid))
            return null;

        var map = Transform(uid).MapUid;
        EntityUid? nearest = null;
        var query = AllEntityQuery<MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var other, out var otherGrid, out var xform))
        {
            if (other == uid || xform.MapUid != map || !Usable(other) || !Aligned(uid, other, out _))
                continue;

            var gap = Gap((uid, grid), (other, otherGrid));
            if (gap > reach)
                continue;

            reach = gap;
            nearest = other;
        }

        if (nearest is not { } piece)
            return null;

        Sew(uid, piece, user);
        return Merged(uid);
    }

    private void OnTile(PlacementTileEvent args)
    {
        if (args.TileType == 0 || !_enabled)
            return;

        var spot = _transform.ToMapCoordinates(args.Coordinates);
        if (!_map.TryFindGridAt(spot, out var uid, out var grid) || !Usable(uid))
            return;

        if (args.PlacerNetUserId is { } user)
            _fx.GetOrNew(user).Center = spot.Position;

        var live = _map.IsInitialized(spot.MapId);
        var placed = new Entity<MapGridComponent>(uid, grid);
        var index = _map.TileIndicesFor(placed, spot);
        if (_map.GetFilledTileCount(placed) > 1)
        {
            Bridge(placed, index, live, spot, args.PlacerNetUserId);
            return;
        }

        if (Nearest(uid, spot, live) is { } host)
        {
            if (!live || HasComp<GluedGridComponent>(host))
                Hold(host);

            var hostIndex = _map.TileIndicesFor(host, spot);
            _stitches.GetOrNew(host.Owner).Add((hostIndex, _map.GetTileRef(uid, grid, index).Tile));
            _spent[uid] = host;
            Note(args.PlacerNetUserId, _map.GridTileToLocal(host, host.Comp, hostIndex), true);
            Bridge(host, hostIndex, live, spot, args.PlacerNetUserId);
            return;
        }

        var corner = _transform.GetWorldPosition(uid);
        _transform.SetWorldPosition(uid, new Vector2(Cell(corner.X), Cell(corner.Y)));
        Hold(placed);
        Note(args.PlacerNetUserId, _map.GridTileToLocal(uid, grid, index), false);
        Bridge(placed, index, live, spot, args.PlacerNetUserId);
    }

    private void Hold(Entity<MapGridComponent> grid)
    {
        if (!grid.Comp.CanSplit)
            return;

        grid.Comp.CanSplit = false;
        EnsureComp<GluedGridComponent>(grid);
    }

    private void Discard(EntityUid piece, EntityUid host)
    {
        if (TerminatingOrDeleted(piece))
            return;

        var home = TerminatingOrDeleted(host) ? Transform(piece).MapUid : host;
        var children = new List<EntityUid>();
        var enumerator = Transform(piece).ChildEnumerator;
        while (enumerator.MoveNext(out var child))
            children.Add(child);

        foreach (var child in children)
        {
            if (home is { } parent)
                _transform.SetCoordinates(child, _transform.ToCoordinates(parent, _transform.GetMapCoordinates(child)));
        }

        Del(piece);
    }

    private void SetSplitting(bool value)
    {
        var query = AllEntityQuery<GluedGridComponent, MapGridComponent>();
        while (query.MoveNext(out _, out var grid))
            grid.CanSplit = value;
    }

    private void Bridge(Entity<MapGridComponent> host, Vector2i index, bool live, MapCoordinates spot, NetUserId? user)
    {
        if (HasComp<MapLabGridComponent>(host) || live && !Joinable(host))
            return;

        var matrix = _transform.GetWorldMatrix(host);
        var map = _transform.GetMapId(host.Owner);
        foreach (var side in Sides)
        {
            var world = new MapCoordinates(Vector2.Transform((Vector2) (index + side) + host.Comp.TileSizeHalfVector, matrix), map);
            if (_map.TryFindGridAt(world, out var other, out _) && other != host.Owner && Usable(other) &&
                !HasComp<MapLabGridComponent>(other) && (!live || Joinable(other)))
                _bridges.Add((host, other, user));
        }

        if (!Built(host))
            return;

        var query = AllEntityQuery<MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var grid, out var xform))
        {
            if (uid != host.Owner && xform.MapID == spot.MapId && Usable(uid) && Built(uid) &&
                !HasComp<MapLabGridComponent>(uid) && Gap((uid, grid), spot.Position) <= LiveReach)
                _bridges.Add((host, uid, user));
        }
    }

    private void Sew(EntityUid first, EntityUid second, NetUserId? user)
    {
        first = Merged(first);
        second = Merged(second);
        if (first == second || TerminatingOrDeleted(first) || TerminatingOrDeleted(second) ||
            !TryComp(first, out MapGridComponent? firstGrid) || !TryComp(second, out MapGridComponent? secondGrid))
            return;

        var host = new Entity<MapGridComponent>(first, firstGrid);
        var piece = new Entity<MapGridComponent>(second, secondGrid);
        if (_map.GetFilledTileCount(piece) > _map.GetFilledTileCount(host))
            (host, piece) = (piece, host);

        var matrix = _transform.GetWorldMatrix(piece);
        var centers = _map.GetAllTiles(piece, piece.Comp)
            .Take(FxLimit)
            .Select(tile => Vector2.Transform((Vector2) tile.GridIndices + piece.Comp.TileSizeHalfVector, matrix))
            .ToList();

        if (!Aligned(host, piece, out _))
            return;

        if (HasComp<GluedGridComponent>(piece) || Built(host) || !_map.IsInitialized(_transform.GetMapId(host.Owner)))
            Hold(host);

        Join(host, piece);
        _spent[piece] = host;

        var inverse = _transform.GetInvWorldMatrix(host);
        foreach (var center in centers)
            Note(user, new EntityCoordinates(host, Vector2.Transform(center, inverse)), true);
    }

    private bool Aligned(EntityUid host, EntityUid piece, out Angle square)
    {
        var turn = Angle.ShortestDistance(_transform.GetWorldRotation(host), _transform.GetWorldRotation(piece)).Theta;
        square = new Angle(Math.Round(turn / (Math.PI / 2)) * (Math.PI / 2));
        return Math.Abs(turn - square.Theta) <= Skew;
    }

    private void Join(Entity<MapGridComponent> host, Entity<MapGridComponent> piece)
    {
        Aligned(host, piece, out var square);
        var origin = Vector2.Transform(_transform.GetWorldPosition(piece), _transform.GetInvWorldMatrix(host));
        var matrix = Matrix3Helpers.CreateTransform(new Vector2(Cell(origin.X), Cell(origin.Y)), square);
        var decals = TryComp<DecalGridComponent>(piece, out var comp)
            ? comp.ChunkCollection.ChunkCollection.Values.SelectMany(chunk => chunk.Decals.Values).ToList()
            : new List<Decal>();

        _fixtures.Merge(host, piece, matrix, host.Comp, piece.Comp);

        foreach (var decal in decals)
        {
            var center = Vector2.Transform(decal.Coordinates + host.Comp.TileSizeHalfVector, matrix);
            _decals.TryAddDecal(
                decal.WithCoordinates(center - host.Comp.TileSizeHalfVector).WithRotation(decal.Angle + square),
                new EntityCoordinates(host, center),
                out _);
        }
    }

    private void Note(NetUserId? user, EntityCoordinates spot, bool glued)
    {
        if (user is not { } id)
            return;

        var fx = _fx.GetOrNew(id);
        var list = glued ? fx.Glued : fx.Loose;
        if (list.Count < FxLimit)
            list.Add(GetNetCoordinates(spot));
    }

    private bool Usable(EntityUid uid)
    {
        return !_spent.ContainsKey(uid) && !HasComp<MapComponent>(uid);
    }

    private EntityUid Merged(EntityUid uid)
    {
        while (_spent.TryGetValue(uid, out var host))
            uid = host;

        return uid;
    }

    private bool Built(EntityUid uid)
    {
        return Joinable(uid) && (HasComp<GluedGridComponent>(uid) || Name(uid) == FreshName);
    }

    private bool Joinable(EntityUid uid)
    {
        return !HasComp<ShuttleDeedComponent>(uid) &&
               !HasComp<StationMemberComponent>(uid) &&
               !HasComp<FTLComponent>(uid) &&
               !HasComp<OwnedDebrisComponent>(uid) &&
               !HasComp<LinkedLifecycleGridParentComponent>(uid);
    }

    private bool Touches(Entity<MapGridComponent> grid, MapCoordinates spot)
    {
        var index = _map.TileIndicesFor(grid, spot);
        return Sides.Any(side => _map.TryGetTileRef(grid, grid.Comp, index + side, out var tile) && !tile.Tile.IsEmpty);
    }

    private float Gap(Entity<MapGridComponent> grid, Vector2 spot)
    {
        var local = Vector2.Transform(spot, _transform.GetInvWorldMatrix(grid));
        return (grid.Comp.LocalAABB.ClosestPoint(local) - local).Length();
    }

    private float Gap(Entity<MapGridComponent> first, Entity<MapGridComponent> second)
    {
        var a = _transform.GetWorldMatrix(first).TransformBox(first.Comp.LocalAABB);
        var b = _transform.GetWorldMatrix(second).TransformBox(second.Comp.LocalAABB);
        var x = MathF.Max(0f, MathF.Max(a.Left - b.Right, b.Left - a.Right));
        var y = MathF.Max(0f, MathF.Max(a.Bottom - b.Top, b.Bottom - a.Top));
        return new Vector2(x, y).Length();
    }

    private Entity<MapGridComponent>? Nearest(EntityUid skip, MapCoordinates spot, bool live)
    {
        Entity<MapGridComponent>? best = null;
        var least = _reach;
        var query = AllEntityQuery<MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var grid, out var xform))
        {
            if (uid == skip || xform.MapID != spot.MapId || !Usable(uid))
                continue;

            var gap = Gap((uid, grid), spot.Position);
            if (gap > least || live && !HasComp<GluedGridComponent>(uid) && !Touches((uid, grid), spot))
                continue;

            least = gap;
            best = (uid, grid);
        }

        return best;
    }

    private static int Cell(float value)
    {
        return (int) MathF.Floor(value + 0.51f);
    }
}
