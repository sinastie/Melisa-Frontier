using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server._NF.GameRule;
using Content.Server.Construction.Commands;
using Content.Server.Power.Components;
using Content.Shared._Technovoid.Mapping.Lab;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.Doors.Components;
using Content.Shared.Light.Components;
using Content.Shared.Maps;
using Content.Shared.Tag;
using Robust.Shared.ContentPack;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._Technovoid.Mapping.Lab;

public sealed partial class MapLabSystem
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private const int HeadLines = 40;
    private static readonly ResPath Maps = new("/Maps/");
    private static readonly ProtoId<TagPrototype> WindowTag = "Window";
    private static readonly string[] Wrecks = { "ruin", "wreck", "debris", "salvage" };

    private readonly Dictionary<(string File, int Version), MapLabPlan> _plans = new();
    private readonly Dictionary<(string File, int Version), HashSet<ICommonSession>> _waiting = new();
    private Dictionary<string, MapLabCell>? _shapes;
    private Dictionary<string, MapLabCell> _floors = new();
    private Dictionary<string, MapLabFile>? _game;
    private Task _scans = Task.CompletedTask;
    private bool _gameAsked;

    private void ListenPlans()
    {
        Listen<MapLabPlanRequestEvent>(OnPlanRequest);
    }

    private void OnPrototypes(PrototypesReloadedEventArgs args)
    {
        _shapes = null;
    }

    private void OnPlanRequest(MapLabPlanRequestEvent ev, ICommonSession session)
    {
        var key = (ev.File, ev.Version);
        if (_plans.TryGetValue(key, out var plan))
        {
            RaiseNetworkEvent(new MapLabFilePlanEvent(ev.File, ev.Version, plan), session);
            return;
        }

        if (_waiting.TryGetValue(key, out var others))
        {
            others.Add(session);
            return;
        }

        Func<StreamReader> open;
        if (_game?.ContainsKey(ev.File) == true)
            open = () => _resources.ContentFileReadText(new ResPath(ev.File[MapLab.GamePrefix.Length..]));
        else if (_works.TryGetValue(ev.File, out var work) && work.Versions.Exists(version => version.Number == ev.Version))
            open = () => _resources.UserData.OpenText(FileOf(work.Id, ev.Version));
        else
            return;

        _waiting[key] = new HashSet<ICommonSession> { session };
        var shapes = Shapes();
        var floors = _floors;
        _scans = _scans.ContinueWith(_ =>
        {
            MapLabPlan? drawn = null;
            try
            {
                using var reader = open();
                drawn = Scan(reader, shapes, floors);
            }
            catch (Exception e)
            {
                Log.Warning($"Failed to draw {ev.File} version {ev.Version}: {e.Message}");
            }

            _done.Enqueue(() => FinishPlan(key, drawn));
        }, TaskScheduler.Default);
    }

    private void FinishPlan((string File, int Version) key, MapLabPlan? plan)
    {
        if (plan != null)
            _plans[key] = plan;

        if (!_waiting.Remove(key, out var sessions))
            return;

        foreach (var session in sessions.Where(_viewers.ContainsKey))
            RaiseNetworkEvent(new MapLabFilePlanEvent(key.File, key.Version, plan), session);
    }

    private void ShowPlans(MapId map, ICommonSession session, Viewer viewer)
    {
        foreach (var entry in GridsOn(map))
        {
            var plan = Draw(entry, _grids.GetOrNew(entry.Owner));
            if (viewer.Plans.GetValueOrDefault(entry.Owner) == plan)
                continue;

            viewer.Plans[entry.Owner] = plan;
            RaiseNetworkEvent(new MapLabGridPlanEvent(GetNetEntity(entry), plan), session);
        }
    }

    private MapLabPlan Draw(Entity<MapGridComponent> entry, LabGrid grid)
    {
        var turns = (int) Math.Round(_transform.GetWorldRotation(entry.Owner).Theta / (Math.PI / 2));
        var key = (grid.Edits, _map.GetFilledTileCount(entry), turns & 3);
        if (grid.Plan != null && (grid.PlanKey == key || grid.PlanDue > _timing.CurTime))
            return grid.Plan;

        var shapes = Shapes();
        var cells = new Dictionary<Vector2i, MapLabCell>();
        foreach (var tile in _map.GetAllTiles(entry.Owner, entry.Comp))
            cells[tile.GridIndices] = _floors.GetValueOrDefault(_tiles[tile.Tile.TypeId].ID, MapLabCell.Floor);

        var children = Transform(entry).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (Prototype(child)?.ID is { } id && shapes.TryGetValue(id, out var shape))
                Raise(cells, Transform(child).LocalPosition.Floored(), shape);
        }

        grid.PlanKey = key;
        grid.PlanDue = _timing.CurTime + PlanRest;
        return grid.Plan = Raster(cells, turns & 3);
    }

    private Dictionary<string, MapLabCell> Shapes()
    {
        if (_shapes != null)
            return _shapes;

        var floors = new Dictionary<string, MapLabCell>();
        foreach (var tile in _tiles.OfType<ContentTileDefinition>())
            floors[tile.ID] = tile.ID == ContentTileDefinition.SpaceID ? MapLabCell.Space : tile.IsSubFloor ? MapLabCell.Hull : MapLabCell.Floor;

        var shapes = new Dictionary<string, MapLabCell>();
        foreach (var proto in _prototypes.EnumeratePrototypes<EntityPrototype>())
        {
            if (ShapeOf(proto) is { } shape)
                shapes[proto.ID] = shape;
        }

        _floors = floors;
        return _shapes = shapes;
    }

    private MapLabCell? ShapeOf(EntityPrototype proto)
    {
        if (proto.TryGetComponent<TagComponent>(out var tags, _factory))
        {
            if (_tags.HasTag(tags, TileWallsCommand.WallTag))
                return MapLabCell.Wall;

            if (_tags.HasTag(tags, WindowTag))
                return MapLabCell.Window;
        }

        if (proto.HasComp<DoorComponent>(_factory))
            return proto.HasComp<FirelockComponent>(_factory) ? null : MapLabCell.Door;

        return proto.HasComp<ApcPowerReceiverComponent>(_factory) && !proto.HasComp<PoweredLightComponent>(_factory) ? MapLabCell.Machine : null;
    }

    private void ScanGame()
    {
        if (_gameAsked)
            return;

        _gameAsked = true;
        var known = new Dictionary<string, (string Label, MapLabKind Kind)>();
        foreach (var point in _prototypes.EnumeratePrototypes<PointOfInterestPrototype>())
            known[point.GridPath.ToString()] = (point.Name, MapLabKind.Station);

        foreach (var vessel in _prototypes.EnumeratePrototypes<VesselPrototype>())
            known[vessel.ShuttlePath.ToString()] = (vessel.LocName.Length > 0 ? Loc.GetString(vessel.LocName) : vessel.Name, MapLabKind.Ship);

        Task.Run(() =>
        {
            var files = new Dictionary<string, MapLabFile>();
            try
            {
                foreach (var path in _resources.ContentFindFiles(Maps))
                {
                    if (path.Extension != "yml")
                        continue;

                    var name = path.ToString();
                    var listed = known.TryGetValue(name, out var info);
                    if (!listed && (name.Contains("/Test/", StringComparison.Ordinal) || !HoldsGrid(path)))
                        continue;

                    var wreck = Wrecks.Any(word => name.Contains(word, StringComparison.OrdinalIgnoreCase));
                    var id = MapLab.GamePrefix + name;
                    files[id] = new MapLabFile
                    {
                        Id = id,
                        Label = listed && info.Label.Length > 0 ? info.Label : path.FilenameWithoutExtension,
                        Kind = listed ? info.Kind : wreck ? MapLabKind.Debris : MapLabKind.Station,
                    };
                }
            }
            catch (Exception e)
            {
                Log.Error($"Failed to list game maps: {e}");
            }

            _done.Enqueue(() => _game = files);
        });
    }

    private bool HoldsGrid(ResPath path)
    {
        using var reader = _resources.ContentFileReadText(path);
        for (var i = 0; i < HeadLines && reader.ReadLine() is { } line; i++)
        {
            if (line.Contains("category: Grid", StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static MapLabPlan? Scan(TextReader reader, Dictionary<string, MapLabCell> shapes, Dictionary<string, MapLabCell> floors)
    {
        var names = new Dictionary<int, string>();
        var cells = new Dictionary<Vector2i, MapLabCell>();
        var walls = new List<(Vector2 Spot, string Parent, MapLabCell Shape)>();
        var naming = false;
        var chunk = Vector2i.Zero;
        var shape = MapLabCell.Space;
        var grid = string.Empty;
        var uid = string.Empty;
        Vector2? spot = null;

        while (reader.ReadLine() is { } raw)
        {
            var line = raw.AsSpan().Trim();
            if (raw.Length > 0 && raw[0] is not (' ' or '-'))
            {
                naming = raw.StartsWith("tilemap:", StringComparison.Ordinal);
                continue;
            }

            if (naming)
            {
                var split = line.IndexOf(':');
                if (split > 0 && int.TryParse(line[..split], out var id))
                    names[id] = line[(split + 1)..].Trim().ToString();
            }
            else if (line.StartsWith("- proto:"))
            {
                shape = shapes.GetValueOrDefault(line[8..].Trim().Trim('"').ToString());
            }
            else if (line.StartsWith("- uid:"))
            {
                uid = line[6..].Trim().ToString();
                spot = null;
            }
            else if (line.SequenceEqual("- type: MapGrid"))
            {
                if (grid.Length > 0)
                    return null;

                grid = uid;
            }
            else if (line.StartsWith("ind:"))
            {
                if (Pair(line[4..]) is { } index)
                    chunk = index.Floored();
            }
            else if (line.StartsWith("tiles:"))
            {
                Lay(cells, chunk, Convert.FromBase64String(line[6..].Trim().ToString()), names, floors);
            }
            else if (shape != MapLabCell.Space && line.StartsWith("pos:"))
            {
                spot = Pair(line[4..]);
            }
            else if (shape != MapLabCell.Space && line.StartsWith("parent:") && spot is { } place)
            {
                walls.Add((place, line[7..].Trim().ToString(), shape));
                spot = null;
            }
        }

        foreach (var wall in walls)
        {
            if (wall.Parent == grid)
                Raise(cells, wall.Spot.Floored(), wall.Shape);
        }

        return Raster(cells, 0);
    }

    private static void Lay(Dictionary<Vector2i, MapLabCell> cells, Vector2i chunk, byte[] data, Dictionary<int, string> names, Dictionary<string, MapLabCell> floors)
    {
        const int side = 16;
        var size = data.Length / (side * side);
        if (size < 4)
            return;

        for (var i = 0; i < side * side; i++)
        {
            var type = size == 4 ? BitConverter.ToUInt16(data, i * size) : BitConverter.ToInt32(data, i * size);
            if (!names.TryGetValue(type, out var name))
                continue;

            var cell = floors.GetValueOrDefault(name, MapLabCell.Floor);
            if (cell != MapLabCell.Space)
                cells[chunk * side + new Vector2i(i % side, i / side)] = cell;
        }
    }

    private static Vector2? Pair(ReadOnlySpan<char> text)
    {
        var split = text.IndexOf(',');
        return split > 0 && Parse.TryFloat(text[..split].Trim(), out var x) && Parse.TryFloat(text[(split + 1)..].Trim(), out var y)
            ? new Vector2(x, y)
            : null;
    }

    private static void Raise(Dictionary<Vector2i, MapLabCell> cells, Vector2i index, MapLabCell shape)
    {
        if (cells.GetValueOrDefault(index) < shape)
            cells[index] = shape;
    }

    private static MapLabPlan Raster(Dictionary<Vector2i, MapLabCell> cells, int turns)
    {
        if (cells.Count == 0)
            return new MapLabPlan(Vector2i.Zero, Vector2i.Zero, Array.Empty<byte>());

        var turned = cells.Select(pair => (Index: Turn(pair.Key, turns), pair.Value)).ToList();
        var low = turned.Aggregate(turned[0].Index, (min, pair) => Vector2i.ComponentMin(min, pair.Index));
        var high = turned.Aggregate(turned[0].Index, (max, pair) => Vector2i.ComponentMax(max, pair.Index));
        var tiles = high - low + Vector2i.One;
        var step = Math.Max(1, (Math.Max(tiles.X, tiles.Y) + MapLab.PlanSide - 1) / MapLab.PlanSide);
        var size = new Vector2i((tiles.X + step - 1) / step, (tiles.Y + step - 1) / step);
        var raster = new byte[size.X * size.Y];
        foreach (var (index, cell) in turned)
        {
            var spot = (index - low) / step;
            var at = spot.Y * size.X + spot.X;
            raster[at] = Math.Max(raster[at], (byte) cell);
        }

        return new MapLabPlan(tiles, size, raster);
    }

    private static Vector2i Turn(Vector2i index, int turns)
    {
        for (var i = 0; i < turns; i++)
            index = new Vector2i(-index.Y - 1, index.X);

        return index;
    }
}
