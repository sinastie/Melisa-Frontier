using System.Linq;
using System.Numerics;
using Content.Server.Construction.Commands;
using Content.Server.Power.Components;
using Content.Shared._Technovoid.Mapping.Lab;
using Content.Shared.Construction;
using Content.Shared.Ghost;
using Content.Shared.Maps;
using Content.Shared.Tag;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._Technovoid.Mapping.Lab;

public sealed partial class MapLabSystem
{
    [Dependency] private GridGlueSystem _glue = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private MapLoaderSystem _loader = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private TileSystem _variants = default!;
    [Dependency] private TurfSystem _turf = default!;

    private const int FreshSide = 5;
    private const float Edge = 100000f;
    private static readonly TimeSpan TrashLife = TimeSpan.FromSeconds(MapLab.UndoSeconds + 3);
    private static readonly ProtoId<TagPrototype> ForceFix = "ForceFixRotations";
    private static readonly ProtoId<TagPrototype> ForceNoFix = "ForceNoFixRotations";
    private static readonly ProtoId<TagPrototype> Diagonal = "Diagonal";

    private readonly List<Trash> _trash = new();
    private MapId? _bin;

    private void ListenGrids()
    {
        Listen<MapLabGridEvent>(OnAction);
        Listen<MapLabRenameEvent>(OnRename);
        Listen<MapLabMoveEvent>(OnMove);
        Listen<MapLabSwapTileEvent>(OnSwapTile);
        Listen<MapLabNewGridEvent>(OnNewGrid);
        Listen<MapLabUndoEvent>(OnUndo);
        Listen<MapLabSaveAllEvent>(OnSaveAll);
    }

    private void OnAction(MapLabGridEvent ev, ICommonSession session)
    {
        if (!TryGrid(session, ev.Grid, out var target))
            return;

        var grid = target.Value;
        switch (ev.Action)
        {
            case MapLabAction.Save:
                TrySave(grid, session);
                break;
            case MapLabAction.Fly:
                Fly(session, grid);
                break;
            case MapLabAction.Rotate:
                Rotate(grid);
                Touch(grid.Owner, session);
                break;
            case MapLabAction.Copy:
                Copy(grid, session);
                break;
            case MapLabAction.Delete:
                Discard(grid, session);
                break;
            case MapLabAction.Sew:
                Sew(grid, session);
                break;
            case MapLabAction.TileWalls:
                Report(grid, session, "maplab-notice-walls", TileWalls(grid));
                break;
            case MapLabAction.FixRotations:
                Report(grid, session, "maplab-notice-rotations", FixRotations(grid));
                break;
            case MapLabAction.Variantize:
                Report(grid, session, "maplab-notice-variants", Variantize(grid));
                break;
        }
    }

    private void OnRename(MapLabRenameEvent ev, ICommonSession session)
    {
        if (!TryGrid(session, ev.Grid, out var target) || !Enum.IsDefined(ev.Kind))
            return;

        var uid = target.Value.Owner;
        var grid = _grids.GetOrNew(uid);
        var label = MapLab.CleanName(ev.Label);
        if (label == Label(uid) && ev.Kind == grid.Kind)
            return;

        if (label.Length > 0 && Taken(Transform(uid).MapID, label, uid))
        {
            Tell(session, Loc.GetString("maplab-name-taken"), MapLabNoticeKind.Bad, uid, focus: true);
            return;
        }

        if (label != Label(uid))
            _meta.SetEntityName(uid, label.Length == 0 ? FreshName : label);

        if (label.Length > 0)
            EnsureComp<MapLabGridComponent>(uid);

        grid.Kind = ev.Kind;
        Touch(uid, session);
    }

    private void OnMove(MapLabMoveEvent ev, ICommonSession session)
    {
        if (!TryGrid(session, ev.Grid, out var target) || !float.IsFinite(ev.Position.X) || !float.IsFinite(ev.Position.Y))
            return;

        var uid = target.Value.Owner;
        var spot = Vector2.Clamp(ev.Position, new Vector2(-Edge), new Vector2(Edge));
        var rotation = _transform.GetWorldRotation(uid);
        if (ev.Final)
        {
            spot = new Vector2(MathF.Round(spot.X), MathF.Round(spot.Y));
            rotation = Square(rotation);
        }

        Shift(uid, () => _transform.SetLocalPositionRotation(uid, spot, rotation));
    }

    private void OnSwapTile(MapLabSwapTileEvent ev, ICommonSession session)
    {
        if (!TryGrid(session, ev.Grid, out var target) ||
            !_tiles.TryGetDefinition(ev.From, out var old) || !_tiles.TryGetDefinition(ev.To, out var fresh))
            return;

        var grid = target.Value;
        var swapped = _map.GetAllTiles(grid.Owner, grid.Comp)
            .Where(tile => tile.Tile.TypeId == old.TileId)
            .Select(tile => (tile.GridIndices, new Tile(fresh.TileId, variant: _variants.PickVariant((ContentTileDefinition) fresh))))
            .ToList();

        if (swapped.Count == 0 || old.TileId == fresh.TileId || fresh.TileId == Tile.Empty.TypeId)
        {
            Tell(session, Loc.GetString("maplab-notice-no-tile"), MapLabNoticeKind.Info, grid);
            return;
        }

        _map.SetTiles(grid, swapped);
        Report(grid, session, "maplab-notice-swapped", swapped.Count);
    }

    private void OnNewGrid(MapLabNewGridEvent ev, ICommonSession session)
    {
        if (RoomOf(session) is not { } map)
            return;

        var grid = _map.CreateGridEntity(map);
        var plating = new Tile(_tiles[TileWallsCommand.TilePrototypeId].TileId);
        var floor = new List<(Vector2i GridIndices, Tile Tile)>();
        for (var x = 0; x < FreshSide; x++)
        {
            for (var y = 0; y < FreshSide; y++)
                floor.Add((new Vector2i(x, y), plating));
        }

        _map.SetTiles(grid, floor);
        EnsureComp<MapLabGridComponent>(grid);
        Park(grid, map);
        Touch(grid.Owner, session);
        Fly(session, grid);
        Tell(session, Loc.GetString("maplab-notice-new"), grid: grid, focus: true);
    }

    private void OnSaveAll(MapLabSaveAllEvent ev, ICommonSession session)
    {
        if (RoomOf(session) is not { } map)
            return;

        foreach (var uid in Unsaved(map, session).OrderBy(uid => Label(uid).Length == 0))
        {
            if (!TryGrid(session, GetNetEntity(uid), out var grid) || !TrySave(grid.Value, session))
                return;
        }
    }

    private bool TrySave(Entity<MapGridComponent> grid, ICommonSession session)
    {
        if (Label(grid).Length == 0)
        {
            Tell(session, Loc.GetString("maplab-notice-name-first"), MapLabNoticeKind.Bad, grid, focus: true);
            return false;
        }

        if (Save(grid, session))
            return true;

        Tell(session, Loc.GetString("maplab-notice-save-failed", ("name", Label(grid))), MapLabNoticeKind.Bad, grid);
        return false;
    }

    private void Rotate(Entity<MapGridComponent> grid)
    {
        var center = WorldBox(grid).Center;
        var rotation = Square(_transform.GetWorldRotation(grid.Owner)) + Angle.FromDegrees(-90);
        var spot = center - rotation.RotateVec(grid.Comp.LocalAABB.Center);
        Shift(grid, () => _transform.SetLocalPositionRotation(grid.Owner, new Vector2(MathF.Round(spot.X), MathF.Round(spot.Y)), rotation));
    }

    private void Copy(Entity<MapGridComponent> source, ICommonSession session)
    {
        var map = Transform(source).MapID;
        var options = new MapLoadOptions { MergeMap = map, ExpectedCategory = FileCategory.Grid };
        if (_keep.Snapshot(source, out _) is not { } node ||
            !_loader.TryLoadGeneric(node, "map lab copy", out var result, options) || result.Grids.Count != 1)
        {
            Tell(session, Loc.GetString("maplab-notice-copy-failed"), MapLabNoticeKind.Bad, source);
            return;
        }

        var copy = result.Grids.Single();
        EnsureComp<MapLabGridComponent>(copy);
        if (Label(source) is { Length: > 0 } label)
            _meta.SetEntityName(copy, Free(map, label, copy));

        _grids.GetOrNew(copy.Owner).Kind = _grids.GetOrNew(source.Owner).Kind;
        Park(copy, map);
        Touch(copy.Owner, session);
        Fly(session, copy);
        Tell(session, Loc.GetString("maplab-notice-copied", ("name", Label(copy))), grid: copy, wave: true);
    }

    private void Discard(Entity<MapGridComponent> grid, ICommonSession session)
    {
        Keep(grid);
        var xform = Transform(grid);
        var entry = new Trash(grid, xform.MapID, _transform.GetWorldPosition(xform), _transform.GetWorldRotation(xform), session.UserId, _timing.CurTime + TrashLife);
        if (_bin is not { } bin || !_map.MapExists(bin))
        {
            _map.CreateMap(out bin, false);
            _bin = bin;
        }

        Shift(grid, () => _transform.SetCoordinates(grid.Owner, new EntityCoordinates(_map.GetMap(bin), entry.Position)));
        _trash.Add(entry);
        Log.Info($"{session.Name} removed {ToPrettyString(grid.Owner)} from map {entry.Home}");
        Tell(session, Loc.GetString("maplab-notice-deleted"), MapLabNoticeKind.Info, undo: true);
    }

    private void OnUndo(MapLabUndoEvent ev, ICommonSession session)
    {
        if (_trash.FindLast(entry => entry.User == session.UserId) is not { } entry)
            return;

        _trash.Remove(entry);
        if (TerminatingOrDeleted(entry.Grid) || !_guard.Frozen(entry.Home))
        {
            Tell(session, Loc.GetString("maplab-notice-room-gone"), MapLabNoticeKind.Bad);
            return;
        }

        var label = Label(entry.Grid);
        if (label.Length > 0)
            _meta.SetEntityName(entry.Grid, Free(entry.Home, label, entry.Grid));

        _transform.SetCoordinates(entry.Grid, new EntityCoordinates(_map.GetMap(entry.Home), entry.Position));
        _transform.SetLocalPositionRotation(entry.Grid, entry.Position, entry.Rotation);
        Tell(session, Loc.GetString("maplab-notice-restored"), grid: entry.Grid, wave: true);
    }

    private void Sweep(TimeSpan now)
    {
        foreach (var entry in _trash.Where(entry => entry.Until <= now).ToArray())
        {
            _trash.Remove(entry);
            QueueDel(entry.Grid);
        }
    }

    private void Sew(Entity<MapGridComponent> grid, ICommonSession session)
    {
        var label = Label(grid);
        var state = _grids.GetOrNew(grid.Owner);
        if (_glue.SewNearest(grid, MapLab.SewReach, session.UserId) is not { } host)
        {
            Tell(session, Loc.GetString("maplab-notice-no-neighbour"), MapLabNoticeKind.Info, grid);
            return;
        }

        if (host != grid.Owner && Label(host).Length == 0)
        {
            _grids[host] = state;
            if (label.Length > 0)
                _meta.SetEntityName(host, label);
        }

        EnsureComp<MapLabGridComponent>(host);
        Touch(host, session);
        Tell(session, Loc.GetString("maplab-notice-sewn"), grid: host, wave: true);
    }

    private void Report(Entity<MapGridComponent> grid, ICommonSession session, string message, int count)
    {
        if (count > 0)
            Touch(grid.Owner, session);

        Tell(session, Loc.GetString(message, ("count", count)), grid: grid, wave: count > 0);
    }

    private int TileWalls(Entity<MapGridComponent> grid)
    {
        var plating = new Tile(_tiles[TileWallsCommand.TilePrototypeId].TileId);
        var changes = new Dictionary<Vector2i, Tile>();
        var children = Transform(grid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            var xform = Transform(child);
            if (!xform.Anchored || !_tags.HasTag(child, TileWallsCommand.WallTag))
                continue;

            var tile = _map.GetTileRef(grid.Owner, grid.Comp, xform.Coordinates);
            if (tile.Tile.TypeId != plating.TypeId)
                changes[tile.GridIndices] = plating;
        }

        _map.SetTiles(grid, changes.Select(pair => (pair.Key, pair.Value)).ToList());
        return changes.Count;
    }

    private int FixRotations(Entity<MapGridComponent> grid)
    {
        var turned = new List<EntityUid>();
        var children = Transform(grid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            var fits = TryComp<OccluderComponent>(child, out var occluder) && occluder.Enabled ||
                       HasComp<SharedCanBuildWindowOnTopComponent>(child) ||
                       HasComp<CableComponent>(child) ||
                       _tags.HasTag(child, ForceFix);

            if (fits && !_tags.HasTag(child, ForceNoFix) && !_tags.HasTag(child, Diagonal) && Transform(child).LocalRotation != Angle.Zero)
                turned.Add(child);
        }

        foreach (var child in turned)
            _transform.SetLocalRotation(child, Angle.Zero);

        return turned.Count;
    }

    private int Variantize(Entity<MapGridComponent> grid)
    {
        var changes = _map.GetAllTiles(grid.Owner, grid.Comp)
            .Select(tile => (tile.GridIndices, new Tile(tile.Tile.TypeId, tile.Tile.Flags, _variants.PickVariant(_turf.GetContentTileDefinition(tile)), tile.Tile.RotationMirroring)))
            .ToList();

        _map.SetTiles(grid, changes);
        return changes.Count;
    }

    private void Shift(EntityUid grid, Action move)
    {
        var riders = new List<(EntityUid Rider, MapCoordinates Spot)>();
        var children = Transform(grid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (HasComp<GhostComponent>(child) || HasComp<ActorComponent>(child))
                riders.Add((child, _transform.GetMapCoordinates(child)));
        }

        move();
        foreach (var (rider, spot) in riders)
            _transform.SetMapCoordinates(rider, spot);
    }

    private sealed record Trash(EntityUid Grid, MapId Home, Vector2 Position, Angle Rotation, NetUserId User, TimeSpan Until);
}
