using Content.Shared._Technovoid.Mapping.Assist;
using Robust.Shared.Utility;

namespace Content.Client._Technovoid.Mapping.Assist;

public sealed class MapAssistView
{
    public static readonly Vector2i[] Sides = { new(0, 1), new(0, -1), new(1, 0), new(-1, 0) };

    public readonly MapAssistReportEvent Report;
    public readonly EntityUid Grid;
    public readonly Dictionary<Vector2i, List<MapAssistPipe>> Pipes = new();
    public readonly Dictionary<Vector2i, List<MapAssistDevice>> Devices = new();
    public readonly List<Draft> Drafts = new();
    public readonly HashSet<Vector2i> Holes = new();
    public readonly Vector2i Min = new(int.MaxValue, int.MaxValue);
    public readonly Vector2i Max = new(int.MinValue, int.MinValue);

    private readonly Dictionary<Vector2i, int> _index = new();
    private readonly MapAssistTile _present;

    public MapAssistView(MapAssistReportEvent report, EntityUid grid)
    {
        Report = report;
        Grid = grid;
        for (var i = 0; i < report.Tiles.Length; i++)
        {
            var tile = report.Tiles[i];
            _index[tile] = i;
            _present |= report.TileFlags[i];
            Min = Vector2i.ComponentMin(Min, tile);
            Max = Vector2i.ComponentMax(Max, tile);
        }

        foreach (var pipe in report.Pipes)
            Pipes.GetOrNew(pipe.Tile).Add(pipe);

        foreach (var device in report.Devices)
            Devices.GetOrNew(device.Tile).Add(device);

        foreach (var step in report.Atmos)
        {
            foreach (var issue in step.Issues)
            {
                if (issue.Problem != MapAssistProblem.HullLeak)
                    continue;

                Holes.UnionWith(issue.Cells);
                Drafts.Add(TraceDraft(issue));
            }
        }
    }

    public bool Has(Vector2i tile)
    {
        return _index.ContainsKey(tile);
    }

    public bool Any(MapAssistTile flag)
    {
        return (_present & flag) != 0;
    }

    public bool Any(MapAssistFlow flow)
    {
        foreach (var pipe in Report.Pipes)
        {
            if ((pipe.Flow & flow) != 0)
                return true;
        }

        return false;
    }

    public MapAssistTile Flags(Vector2i tile)
    {
        return _index.TryGetValue(tile, out var index) ? Report.TileFlags[index] : MapAssistTile.None;
    }

    public bool IsSolid(Vector2i tile)
    {
        return (Flags(tile) & MapAssistTile.Solid) != 0;
    }

    public MapAssistFlow Flow(Vector2i tile)
    {
        var flow = MapAssistFlow.None;
        if (!Pipes.TryGetValue(tile, out var pipes))
            return flow;

        foreach (var pipe in pipes)
            flow |= pipe.Flow;
        return flow;
    }

    public int Room(Vector2i tile)
    {
        return _index.TryGetValue(tile, out var index) ? Report.TileRooms[index] : MapAssist.NoRoom;
    }

    public int RoomNear(Vector2i tile)
    {
        var room = Room(tile);
        for (var i = 0; room == MapAssist.NoRoom && i < Sides.Length; i++)
            room = Room(tile + Sides[i]);
        return room;
    }

    public bool Touches(Vector2i tile, MapAssistTile flag)
    {
        if ((Flags(tile) & flag) != 0)
            return true;

        foreach (var side in Sides)
        {
            if ((Flags(tile + side) & flag) != 0)
                return true;
        }

        return false;
    }

    public bool HasDevice(Vector2i tile, MapAssistDeviceKind kind)
    {
        if (!Devices.TryGetValue(tile, out var devices))
            return false;

        foreach (var device in devices)
        {
            if (device.Kind == kind)
                return true;
        }

        return false;
    }

    public bool RoomHas(int room, MapAssistDeviceKind kind)
    {
        foreach (var device in Report.Devices)
        {
            if (device.Kind == kind && Room(device.Tile) == room)
                return true;
        }

        return false;
    }

    public int Hungry(Vector2i tile)
    {
        var count = 0;
        foreach (var device in Report.Devices)
        {
            if (!device.Input && device.Kind >= MapAssistDeviceKind.Receiver && (device.Tile - tile).Length <= MapAssist.Reach)
                count++;
        }

        return count;
    }

    public Vector2i? Nearest(Vector2i from, MapAssistTile flag, out float distance)
    {
        Vector2i? nearest = null;
        distance = float.MaxValue;
        for (var i = 0; i < Report.Tiles.Length; i++)
        {
            if ((Report.TileFlags[i] & flag) == 0)
                continue;

            var length = (Report.Tiles[i] - from).Length;
            if (length >= distance)
                continue;

            distance = length;
            nearest = Report.Tiles[i];
        }

        return nearest;
    }

    public Vector2i[] Route(Vector2i from, Func<Vector2i, bool> goal)
    {
        var previous = new Dictionary<Vector2i, Vector2i> { [from] = from };
        var queue = new Queue<Vector2i>();
        queue.Enqueue(from);
        while (queue.TryDequeue(out var tile))
        {
            if (goal(tile))
            {
                var path = new List<Vector2i> { tile };
                while (tile != from)
                {
                    tile = previous[tile];
                    path.Add(tile);
                }

                path.Reverse();
                return path.ToArray();
            }

            foreach (var side in Sides)
            {
                var next = tile + side;
                if (Has(next) && previous.TryAdd(next, tile))
                    queue.Enqueue(next);
            }
        }

        return Array.Empty<Vector2i>();
    }

    private Draft TraceDraft(MapAssistIssue issue)
    {
        var draft = new Draft();
        var queue = new Queue<Vector2i>();
        foreach (var hole in issue.Cells)
        {
            draft.Depth[hole] = 0;
            queue.Enqueue(hole);
        }

        while (queue.TryDequeue(out var tile))
        {
            foreach (var side in Sides)
            {
                var next = tile + side;
                if (Room(next) != issue.Room || !draft.Depth.TryAdd(next, draft.Depth[tile] + 1))
                    continue;

                draft.Next[next] = tile;
                draft.Cells.Add(next);
                queue.Enqueue(next);
            }
        }

        return draft;
    }

    public sealed class Draft
    {
        public readonly List<Vector2i> Cells = new();
        public readonly Dictionary<Vector2i, Vector2i> Next = new();
        public readonly Dictionary<Vector2i, int> Depth = new();
    }
}
