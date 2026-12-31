using System.Linq;
using System.Numerics;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Mapping.Lab;

public static class MapLab
{
    public const int NameLength = 48;
    public const int PlanSide = 128;
    public const float SewReach = 3f;
    public const float UndoSeconds = 9f;
    public const string GamePrefix = "game:";

    public static string CleanName(string name)
    {
        name = new string(name.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return name.Length > NameLength ? name[..NameLength].TrimEnd() : name;
    }
}

[Serializable, NetSerializable]
public enum MapLabKind : byte
{
    Ship,
    Station,
    Debris,
    Draft,
}

[Serializable, NetSerializable]
public enum MapLabCell : byte
{
    Space,
    Floor,
    Hull,
    Machine,
    Door,
    Window,
    Wall,
}

[Serializable, NetSerializable]
public enum MapLabStatus : byte
{
    Foreign,
    Never,
    Dirty,
    Saved,
}

[Serializable, NetSerializable]
public enum MapLabAction : byte
{
    Save,
    Fly,
    Rotate,
    Copy,
    Delete,
    Sew,
    TileWalls,
    FixRotations,
    Variantize,
}

[Serializable, NetSerializable]
public enum MapLabNoticeKind : byte
{
    Good,
    Info,
    Bad,
}

[Serializable, NetSerializable]
public sealed class MapLabPlan(Vector2i tiles, Vector2i size, byte[] cells)
{
    public readonly Vector2i Tiles = tiles;
    public readonly Vector2i Size = size;
    public readonly byte[] Cells = cells;
}

[Serializable, NetSerializable]
public sealed class MapLabRoomInfo(int map, string name, string? owner, int grids)
{
    public readonly int Map = map;
    public readonly string Name = name;
    public readonly string? Owner = owner;
    public readonly int Grids = grids;
}

[Serializable, NetSerializable]
public sealed class MapLabGridInfo
{
    public NetEntity Grid;
    public string Label = string.Empty;
    public string? Author;
    public MapLabKind Kind;
    public MapLabStatus Status;
    public bool Mine;
    public int Version;
    public double SavedAgo;
}

[Serializable, NetSerializable]
public sealed class MapLabRoom
{
    public int Map;
    public string Label = string.Empty;
    public double AutosaveIn;
    public int Light;
    public List<MapLabGridInfo> Grids = new();
}

[Serializable, NetSerializable]
public sealed class MapLabVersion(int number, double ago, bool auto)
{
    public readonly int Number = number;
    public readonly double Ago = ago;
    public readonly bool Auto = auto;
}

[Serializable, NetSerializable]
public sealed class MapLabFile
{
    public string Id = string.Empty;
    public string Label = string.Empty;
    public string? Author;
    public bool Mine;
    public MapLabKind Kind;
    public List<MapLabVersion> Versions = new();

    public bool Game => Author == null;
}

[Serializable, NetSerializable]
public sealed class MapLabWatchEvent(bool open) : EntityEventArgs
{
    public readonly bool Open = open;
}

[Serializable, NetSerializable]
public sealed class MapLabCreateEvent(string label) : EntityEventArgs
{
    public readonly string Label = label;
}

[Serializable, NetSerializable]
public sealed class MapLabVisitEvent(int map) : EntityEventArgs
{
    public readonly int Map = map;
}

[Serializable, NetSerializable]
public sealed class MapLabLeaveEvent(bool save) : EntityEventArgs
{
    public readonly bool Save = save;
}

[Serializable, NetSerializable]
public sealed class MapLabPlaceEvent(string file, int version, bool newRoom) : EntityEventArgs
{
    public readonly string File = file;
    public readonly int Version = version;
    public readonly bool NewRoom = newRoom;
}

[Serializable, NetSerializable]
public sealed class MapLabGridEvent(NetEntity grid, MapLabAction action) : EntityEventArgs
{
    public readonly NetEntity Grid = grid;
    public readonly MapLabAction Action = action;
}

[Serializable, NetSerializable]
public sealed class MapLabRenameEvent(NetEntity grid, string label, MapLabKind kind) : EntityEventArgs
{
    public readonly NetEntity Grid = grid;
    public readonly string Label = label;
    public readonly MapLabKind Kind = kind;
}

[Serializable, NetSerializable]
public sealed class MapLabMoveEvent(NetEntity grid, Vector2 position, bool final) : EntityEventArgs
{
    public readonly NetEntity Grid = grid;
    public readonly Vector2 Position = position;
    public readonly bool Final = final;
}

[Serializable, NetSerializable]
public sealed class MapLabSwapTileEvent(NetEntity grid, string from, string to) : EntityEventArgs
{
    public readonly NetEntity Grid = grid;
    public readonly string From = from;
    public readonly string To = to;
}

[Serializable, NetSerializable]
public sealed class MapLabNewGridEvent : EntityEventArgs;

[Serializable, NetSerializable]
public sealed class MapLabUndoEvent : EntityEventArgs;

[Serializable, NetSerializable]
public sealed class MapLabSaveAllEvent : EntityEventArgs;

[Serializable, NetSerializable]
public sealed class MapLabRoomNameEvent(string label) : EntityEventArgs
{
    public readonly string Label = label;
}

[Serializable, NetSerializable]
public sealed class MapLabLightEvent(int light) : EntityEventArgs
{
    public readonly int Light = light;
}

[Serializable, NetSerializable]
public sealed class MapLabPlanRequestEvent(string file, int version) : EntityEventArgs
{
    public readonly string File = file;
    public readonly int Version = version;
}

[Serializable, NetSerializable]
public sealed class MapLabStateEvent(MapLabRoom? room, List<MapLabRoomInfo> rooms) : EntityEventArgs
{
    public readonly MapLabRoom? Room = room;
    public readonly List<MapLabRoomInfo> Rooms = rooms;
}

[Serializable, NetSerializable]
public sealed class MapLabFilesEvent(List<MapLabFile> files, bool game) : EntityEventArgs
{
    public readonly List<MapLabFile> Files = files;
    public readonly bool Game = game;
}

[Serializable, NetSerializable]
public sealed class MapLabFilePlanEvent(string file, int version, MapLabPlan? plan) : EntityEventArgs
{
    public readonly string File = file;
    public readonly int Version = version;
    public readonly MapLabPlan? Plan = plan;
}

[Serializable, NetSerializable]
public sealed class MapLabGridPlanEvent(NetEntity grid, MapLabPlan plan) : EntityEventArgs
{
    public readonly NetEntity Grid = grid;
    public readonly MapLabPlan Plan = plan;
}

[Serializable, NetSerializable]
public sealed class MapLabNoticeEvent(string text, MapLabNoticeKind kind, NetEntity? grid = null, bool wave = false, bool undo = false, bool focus = false) : EntityEventArgs
{
    public readonly string Text = text;
    public readonly MapLabNoticeKind Kind = kind;
    public readonly NetEntity? Grid = grid;
    public readonly bool Wave = wave;
    public readonly bool Undo = undo;
    public readonly bool Focus = focus;
}
