using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Command;

[Serializable, NetSerializable]
public enum CommandOrder : byte
{
    Go,
    Storm,
    Attack,
    Guard,
    Hold,
    Follow,
    Patrol,
    Versus,
}

[Serializable, NetSerializable]
public enum CommandFire : byte
{
    Free,
    Reply,
    None,
}

[Serializable, NetSerializable]
public enum CommandForm : byte
{
    Crowd,
    Line,
    Wedge,
    Ring,
}

[Serializable, NetSerializable]
public enum CommandPace : byte
{
    Walk,
    Run,
}

[Serializable, NetSerializable]
public enum CommandKind : byte
{
    Unit,
    Player,
    Other,
}

[Serializable, NetSerializable]
public sealed class CommandOrderEvent(List<NetEntity> units, CommandOrder order) : EntityEventArgs
{
    public List<NetEntity> Units = units;
    public CommandOrder Order = order;
    public CommandForm Form;
    public NetEntity? Target;
    public NetCoordinates? Place;
    public NetCoordinates? End;
    public List<NetEntity> Against = new();
    public bool Queue;
}

[Serializable, NetSerializable]
public sealed class CommandModeEvent(List<NetEntity> units) : EntityEventArgs
{
    public List<NetEntity> Units = units;
    public CommandFire? Fire;
    public CommandPace? Pace;
}

[Serializable, NetSerializable]
public sealed class CommandFreeEvent(List<NetEntity> units) : EntityEventArgs
{
    public List<NetEntity> Units = units;
}

[Serializable, NetSerializable]
public sealed class CommandLookEvent(List<NetEntity> units) : EntityEventArgs
{
    public List<NetEntity> Units = units;
}

[Serializable, NetSerializable]
public sealed class CommandLeaveEvent : EntityEventArgs;

[Serializable, NetSerializable]
public sealed class CommandStateEvent(List<CommandUnit> units, List<CommandStep> steps) : EntityEventArgs
{
    public List<CommandUnit> Units = units;
    public List<CommandStep> Steps = steps;
}

[Serializable, NetSerializable]
public sealed class CommandUnit(NetEntity uid, string proto, CommandKind kind)
{
    public NetEntity Uid = uid;
    public string Proto = proto;
    public CommandKind Kind = kind;
    public byte Health;
    public bool Ordered;
    public CommandFire Fire;
    public CommandPace Pace;
    public NetEntity? Foe;
    public List<CommandTask> Tasks = new();
}

[Serializable, NetSerializable]
public record struct CommandTask(int Step, NetCoordinates? Spot);

[Serializable, NetSerializable]
public sealed class CommandStep(int id, CommandOrder order)
{
    public int Id = id;
    public CommandOrder Order = order;
    public NetEntity? Target;
    public List<NetCoordinates> Points = new();
}
