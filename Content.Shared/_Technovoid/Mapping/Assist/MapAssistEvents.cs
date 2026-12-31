using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Mapping.Assist;

[Serializable, NetSerializable]
public sealed class MapAssistToggleEvent : EntityEventArgs;

[Serializable, NetSerializable]
public sealed class MapAssistWatchEvent : EntityEventArgs
{
    public readonly bool Open;

    public MapAssistWatchEvent(bool open)
    {
        Open = open;
    }
}

[Serializable, NetSerializable]
public sealed class MapAssistGotoEvent : EntityEventArgs
{
    public readonly Vector2i Tile;

    public MapAssistGotoEvent(Vector2i tile)
    {
        Tile = tile;
    }
}

[Serializable, NetSerializable]
public sealed class MapAssistLinkEvent : EntityEventArgs
{
    public readonly NetEntity Alarm;

    public MapAssistLinkEvent(NetEntity alarm)
    {
        Alarm = alarm;
    }
}

[Serializable, NetSerializable]
public sealed class MapAssistLinkedEvent : EntityEventArgs
{
    public readonly int Count;

    public MapAssistLinkedEvent(int count)
    {
        Count = count;
    }
}

[Serializable, NetSerializable]
public sealed class MapAssistReportEvent : EntityEventArgs
{
    public NetEntity? Grid;
    public bool TooBig;
    public MapAssistStep[] Power = Array.Empty<MapAssistStep>();
    public MapAssistStep[] Atmos = Array.Empty<MapAssistStep>();
    public MapAssistRoom[] Rooms = Array.Empty<MapAssistRoom>();
    public Vector2i[] Tiles = Array.Empty<Vector2i>();
    public MapAssistTile[] TileFlags = Array.Empty<MapAssistTile>();
    public short[] TileRooms = Array.Empty<short>();
    public MapAssistPipe[] Pipes = Array.Empty<MapAssistPipe>();
    public MapAssistDevice[] Devices = Array.Empty<MapAssistDevice>();
    public float Load;
    public float Supply;
}
