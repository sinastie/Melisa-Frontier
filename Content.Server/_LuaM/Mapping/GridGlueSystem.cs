using System.Linq;
using System.Numerics;
using Content.Server.Decals;
using Content.Shared._LuaM.CCVar;
using Content.Shared._LuaM.Mapping;
using Content.Shared.Decals;
using Robust.Server.Physics;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Map.Events;
using Robust.Shared.Network;
using Robust.Shared.Placement;
using Robust.Shared.Utility;

namespace Content.Server._LuaM.Mapping;

public sealed partial class GridGlueSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private GridFixtureSystem _fixtures = default!;
    [Dependency] private DecalSystem _decals = default!;

    private const double Skew = 0.02;
    private const int FxLimit = 512;
    private static readonly Vector2i[] Sides = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    private readonly Dictionary<EntityUid, List<(Vector2i GridIndices, Tile Tile)>> _stitches = new();
    private readonly List<(EntityUid First, EntityUid Second, NetUserId? User)> _bridges = new();
    private readonly HashSet<EntityUid> _spent = new();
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

            Hold((host, grid));
            _map.SetTiles(host, grid, tiles);
        }

        _stitches.Clear();

        foreach (var (first, second, user) in _bridges)
            Sew(first, second, user);

        _bridges.Clear();
        _spent.Clear();

        foreach (var (user, fx) in _fx)
        {
            if (_players.TryGetSessionById(user, out var session))
                RaiseNetworkEvent(fx, session);
        }

        _fx.Clear();
    }

    public (int Joined, int Skipped) JoinAll(EntityUid map)
    {
        var grids = new List<Entity<MapGridComponent>>();
        var query = AllEntityQuery<MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var grid, out var xform))
        {
            if (xform.MapUid == map && uid != map)
                grids.Add((uid, grid));
        }

        if (grids.Count < 2)
            return (0, 0);

        var host = grids.MaxBy(_map.GetFilledTileCount);
        var joined = grids.Count(piece => piece.Owner != host.Owner && Join(host, piece));
        return (joined, grids.Count - 1 - joined);
    }

    private void OnTile(PlacementTileEvent args)
    {
        if (args.TileType == 0 || !_enabled)
            return;

        var spot = _transform.ToMapCoordinates(args.Coordinates);
        if (_map.IsInitialized(spot.MapId) ||
            !_map.TryFindGridAt(spot, out var uid, out var grid) ||
            !Usable(uid))
            return;

        var placed = new Entity<MapGridComponent>(uid, grid);
        var index = _map.TileIndicesFor(placed, spot);
        if (_map.GetFilledTileCount(placed) > 1)
        {
            Bridge(placed, index, args.PlacerNetUserId);
            return;
        }

        if (Nearest(uid, spot) is { } host)
        {
            var hostIndex = _map.TileIndicesFor(host, spot);
            _stitches.GetOrNew(host.Owner).Add((hostIndex, _map.GetTileRef(uid, grid, index).Tile));
            _spent.Add(uid);
            QueueDel(uid);
            Note(args.PlacerNetUserId, _map.GridTileToLocal(host, host.Comp, hostIndex), true);
            Bridge(host, hostIndex, args.PlacerNetUserId);
            return;
        }

        var corner = _transform.GetWorldPosition(uid);
        _transform.SetWorldPosition(uid, new Vector2(Cell(corner.X), Cell(corner.Y)));
        Hold(placed);
        Note(args.PlacerNetUserId, _map.GridTileToLocal(uid, grid, index), false);
    }

    private void Hold(Entity<MapGridComponent> grid)
    {
        if (!grid.Comp.CanSplit)
            return;

        grid.Comp.CanSplit = false;
        EnsureComp<GluedGridComponent>(grid);
    }

    private void SetSplitting(bool value)
    {
        var query = AllEntityQuery<GluedGridComponent, MapGridComponent>();
        while (query.MoveNext(out _, out var grid))
            grid.CanSplit = value;
    }

    private void Bridge(Entity<MapGridComponent> host, Vector2i index, NetUserId? user)
    {
        var matrix = _transform.GetWorldMatrix(host);
        var map = _transform.GetMapId(host.Owner);
        foreach (var side in Sides)
        {
            var world = new MapCoordinates(Vector2.Transform((Vector2) (index + side) + host.Comp.TileSizeHalfVector, matrix), map);
            if (_map.TryFindGridAt(world, out var other, out _) && other != host.Owner && Usable(other))
                _bridges.Add((host, other, user));
        }
    }

    private void Sew(EntityUid first, EntityUid second, NetUserId? user)
    {
        if (TerminatingOrDeleted(first) || TerminatingOrDeleted(second) ||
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

        if (!Join(host, piece))
            return;

        var inverse = _transform.GetInvWorldMatrix(host);
        foreach (var center in centers)
            Note(user, new EntityCoordinates(host, Vector2.Transform(center, inverse)), true);
    }

    private bool Join(Entity<MapGridComponent> host, Entity<MapGridComponent> piece)
    {
        var turn = Angle.ShortestDistance(_transform.GetWorldRotation(host), _transform.GetWorldRotation(piece)).Theta;
        var square = new Angle(Math.Round(turn / (Math.PI / 2)) * (Math.PI / 2));
        if (Math.Abs(turn - square.Theta) > Skew)
            return false;

        var origin = Vector2.Transform(_transform.GetWorldPosition(piece), _transform.GetInvWorldMatrix(host));
        var matrix = Matrix3Helpers.CreateTransform(new Vector2(Cell(origin.X), Cell(origin.Y)), square);
        var decals = TryComp<DecalGridComponent>(piece, out var comp)
            ? comp.ChunkCollection.ChunkCollection.Values.SelectMany(chunk => chunk.Decals.Values).ToList()
            : new List<Decal>();

        Hold(host);
        _fixtures.Merge(host, piece, matrix, host.Comp, piece.Comp);

        foreach (var decal in decals)
        {
            var center = Vector2.Transform(decal.Coordinates + host.Comp.TileSizeHalfVector, matrix);
            _decals.TryAddDecal(
                decal.WithCoordinates(center - host.Comp.TileSizeHalfVector).WithRotation(decal.Angle + square),
                new EntityCoordinates(host, center),
                out _);
        }

        return true;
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
        return !_spent.Contains(uid) && !HasComp<MapComponent>(uid);
    }

    private Entity<MapGridComponent>? Nearest(EntityUid skip, MapCoordinates spot)
    {
        Entity<MapGridComponent>? best = null;
        var least = _reach;
        var query = AllEntityQuery<MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var grid, out var xform))
        {
            if (uid == skip || xform.MapID != spot.MapId || !Usable(uid))
                continue;

            var local = Vector2.Transform(spot.Position, _transform.GetInvWorldMatrix(xform));
            var gap = (grid.LocalAABB.ClosestPoint(local) - local).Length();
            if (gap > least)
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
