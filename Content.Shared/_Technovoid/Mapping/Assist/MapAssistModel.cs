using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Mapping.Assist;

public static class MapAssist
{
    public const int Reach = 5;
    public const int NoRoom = -1;
}

[Serializable, NetSerializable]
public enum MapAssistStepKind : byte
{
    Generator,
    Substation,
    Apc,
    Devices,
    Orphans,
    Hull,
    Supply,
    Exhaust,
    OpenEnds,
    Alarms,
    Firelocks,
}

[Serializable, NetSerializable]
public enum MapAssistProblem : byte
{
    GeneratorMissing,
    GeneratorLoose,
    SubstationMissing,
    SubstationNoInput,
    SubstationNoOutput,
    ApcMissing,
    ApcNoInput,
    ApcNoOutput,
    DevicesUnpowered,
    OrphanHv,
    OrphanMv,
    OrphanLv,
    HullLeak,
    SupplySourceMissing,
    VentMissing,
    VentDetached,
    VentWrongPipe,
    ExhaustSinkMissing,
    ScrubberMissing,
    ScrubberDetached,
    ScrubberWrongPipe,
    OpenEnds,
    AlarmMissing,
    AlarmUnlinked,
    FirelockMissing,
}

[Serializable, NetSerializable]
public enum MapAssistDeviceKind : byte
{
    Generator,
    Substation,
    Apc,
    Receiver,
    Vent,
    Scrubber,
    Alarm,
}

[Flags]
[Serializable, NetSerializable]
public enum MapAssistTile : byte
{
    None = 0,
    Hv = 1 << 0,
    HvLive = 1 << 1,
    Mv = 1 << 2,
    MvLive = 1 << 3,
    Lv = 1 << 4,
    LvLive = 1 << 5,
    Fed = 1 << 6,
    Solid = 1 << 7,
}

[Flags]
[Serializable, NetSerializable]
public enum MapAssistFlow : byte
{
    None = 0,
    Supply = 1 << 0,
    Exhaust = 1 << 1,
}

[Serializable, NetSerializable]
public readonly record struct MapAssistPipe(Vector2i Tile, PipeDirection Links, AtmosPipeLayer Layer, MapAssistFlow Flow);

[Serializable, NetSerializable]
public readonly record struct MapAssistDevice(NetEntity Uid, Vector2i Tile, MapAssistDeviceKind Kind, bool Input, bool Output, int Watts);

[Serializable, NetSerializable]
public sealed class MapAssistRoom
{
    public string? Name;
    public string? NameKey;
    public int Number;
    public Vector2i Label;
    public bool Minor;
    public bool Leak;
    public bool Vent;
    public bool Scrubber;
}

[Serializable, NetSerializable]
public sealed class MapAssistStep
{
    public MapAssistStepKind Kind;
    public int Done;
    public int Total;
    public List<MapAssistIssue> Issues = new();
}

[Serializable, NetSerializable]
public sealed class MapAssistIssue
{
    public MapAssistProblem Problem;
    public bool Bad;
    public int Number;
    public int Room = MapAssist.NoRoom;
    public int Count;
    public int Missing;
    public NetEntity? Target;
    public Vector2i[] Cells = Array.Empty<Vector2i>();
    public Vector2i[] Path = Array.Empty<Vector2i>();
}
