using Content.Shared._Technovoid.Mapping.Assist;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.NodeContainer.NodeGroups;

namespace Content.Server._Technovoid.Mapping.Assist;

public sealed class MapAssistWork
{
    public const int Directions = 4;
    public const byte Sealed = 15;
    private const int Arrived = -1;
    private const int Unreached = -2;

    public readonly MapAssistReportEvent Report = new();
    public readonly Dictionary<EntityUid, List<EntityUid>> Links = new();

    public readonly List<int> Cells = new();
    public readonly List<Region> Rooms = new();
    public readonly List<Cable> Cables = new();
    public readonly List<Pipe> Pipes = new();
    public readonly List<Device> Generators = new();
    public readonly List<Device> Transfers = new();
    public readonly List<Device> Receivers = new();
    public readonly List<Device> Vents = new();
    public readonly List<Device> Scrubbers = new();
    public readonly List<Device> Alarms = new();
    public readonly List<(int Cell, INodeGroup? Group)> Outlets = new();
    public readonly List<(INodeGroup Group, bool Filled)> Canisters = new();
    public readonly List<(int Cell, string? Name, string? Key)> Beacons = new();
    public readonly List<(int Cell, EntityUid Uid)> Monitors = new();
    public readonly List<int> Miners = new();
    public readonly List<int> Doors = new();
    public readonly HashSet<int> Firelocks = new();
    public readonly HashSet<INodeGroup> Live = new();
    public readonly HashSet<INodeGroup> Cabled = new();
    public float ConsumerLoad;

    public bool[] Floor = Array.Empty<bool>();
    public bool[] Present = Array.Empty<bool>();
    public byte[] Blocked = Array.Empty<byte>();
    public int[] Room = Array.Empty<int>();
    public MapAssistTile[] Flags = Array.Empty<MapAssistTile>();
    public MapAssistFlow[] Flow = Array.Empty<MapAssistFlow>();

    private readonly Dictionary<INodeGroup, INodeGroup> _joined = new();
    private readonly int[] _offsets = new int[Directions];
    private readonly Dictionary<MapAssistTile, int[]> _cableTraces = new();
    private readonly Dictionary<MapAssistFlow, int[]> _pipeTraces = new();
    private Vector2i _origin;
    private int _width;
    private int _height;

    public void Resize(Vector2i min, Vector2i max)
    {
        _origin = min - Vector2i.One;
        _width = max.X - min.X + 3;
        _height = max.Y - min.Y + 3;
        _offsets[0] = _width;
        _offsets[1] = -_width;
        _offsets[2] = 1;
        _offsets[3] = -1;

        var area = _width * _height;
        Floor = new bool[area];
        Present = new bool[area];
        Blocked = new byte[area];
        Room = new int[area];
        Flags = new MapAssistTile[area];
        Flow = new MapAssistFlow[area];
        Array.Fill(Room, MapAssist.NoRoom);
    }

    public bool TryIndex(Vector2i tile, out int cell)
    {
        var local = tile - _origin;
        cell = local.X + local.Y * _width;
        return local.X > 0 && local.Y > 0 && local.X < _width - 1 && local.Y < _height - 1;
    }

    public Vector2i Tile(int cell)
    {
        return _origin + new Vector2i(cell % _width, cell / _width);
    }

    public Vector2i[] Tiles(IReadOnlyList<int> cells, int limit = int.MaxValue)
    {
        var tiles = new Vector2i[Math.Min(cells.Count, limit)];
        for (var i = 0; i < tiles.Length; i++)
            tiles[i] = Tile(cells[i]);
        return tiles;
    }

    public int Neighbor(int cell, int direction)
    {
        return cell + _offsets[direction];
    }

    public int Neighbor(int cell, Direction direction)
    {
        return direction switch
        {
            Direction.North => cell + _offsets[0],
            Direction.South => cell + _offsets[1],
            Direction.East => cell + _offsets[2],
            _ => cell + _offsets[3],
        };
    }

    public float Distance(int from, int to)
    {
        return (Tile(from) - Tile(to)).Length;
    }

    public int RoomOf(int cell, Direction facing)
    {
        if (Room[cell] != MapAssist.NoRoom)
            return Room[cell];

        var front = Room[Neighbor(cell, facing)];
        for (var i = 0; front == MapAssist.NoRoom && i < Directions; i++)
            front = Room[Neighbor(cell, i)];
        return front;
    }

    public INodeGroup Root(INodeGroup group)
    {
        while (_joined.TryGetValue(group, out var parent))
            group = parent;
        return group;
    }

    public void Join(INodeGroup first, INodeGroup second)
    {
        first = Root(first);
        second = Root(second);
        if (!ReferenceEquals(first, second))
            _joined[first] = second;
    }

    public List<int> PathToCable(int from, MapAssistTile live)
    {
        if (!_cableTraces.TryGetValue(live, out var trace))
            _cableTraces[live] = trace = Trace(cell => (Flags[cell] & live) != 0);
        return Follow(trace, from);
    }

    public List<int> PathToPipe(int from, MapAssistFlow flow)
    {
        if (!_pipeTraces.TryGetValue(flow, out var trace))
            _pipeTraces[flow] = trace = Trace(cell => (Flow[cell] & flow) != 0);
        return Follow(trace, from);
    }

    private int[] Trace(Func<int, bool> goal)
    {
        var trace = new int[Floor.Length];
        Array.Fill(trace, Unreached);
        var queue = new Queue<int>();
        foreach (var cell in Cells)
        {
            if (!goal(cell))
                continue;

            trace[cell] = Arrived;
            queue.Enqueue(cell);
        }

        while (queue.TryDequeue(out var cell))
        {
            for (var i = 0; i < Directions; i++)
            {
                var next = Neighbor(cell, i);
                if (!Present[next] || trace[next] != Unreached)
                    continue;

                trace[next] = cell;
                queue.Enqueue(next);
            }
        }

        return trace;
    }

    private static List<int> Follow(int[] trace, int from)
    {
        var path = new List<int>();
        if (trace[from] == Unreached)
            return path;

        for (var cell = from; cell != Arrived; cell = trace[cell])
            path.Add(cell);
        return path;
    }

    public sealed class Region
    {
        public readonly List<int> Cells = new();
        public readonly HashSet<int> Holes = new();
        public readonly MapAssistRoom Info = new();
        public bool Miner;
        public int Exposed;
        public bool Counted => !Info.Minor;
    }

    public sealed class Device
    {
        public EntityUid Uid;
        public int Cell;
        public Direction Facing;
        public MapAssistDeviceKind Kind;
        public INodeGroup? Input;
        public INodeGroup? Output;
        public INodeGroup? Duct;
        public float Watts;
        public int Reach;
        public int Served;
        public bool Powered;
        public bool Linked;
    }

    public readonly record struct Cable(int Cell, MapAssistTile Kind, INodeGroup Group, int Reach);

    public readonly record struct Pipe(EntityUid Uid, int Cell, PipeDirection Links, AtmosPipeLayer Layer, INodeGroup Group, bool Plain);
}
