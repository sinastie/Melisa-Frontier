using System.Numerics;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.RescueCar;

[Serializable, NetSerializable]
public enum RescueCarNavUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum RescueCarPhase : byte
{
    Idle,
    Flying,
    Charging,
    Jumping,
    Docking,
    Docked,
}

[Serializable, NetSerializable]
public enum RescueCarOrder : byte
{
    Fly,
    Stop,
    Dock,
    Undock,
    Jump,
    Cancel,
}

[Serializable, NetSerializable]
public readonly record struct RescueCarPlace(NetEntity Grid, string Label, Vector2 Position, float Reach, Color Color, bool Ship);

[Serializable, NetSerializable]
public sealed class RescueCarNavMessage(
    List<RescueCarPlace> places,
    NetEntity chart,
    Vector2 position,
    RescueCarPhase phase,
    NetEntity? goal,
    Vector2? spot,
    NetEntity? dock,
    string dockLabel,
    TimeSpan until,
    TimeSpan ready,
    float range,
    float pace) : BoundUserInterfaceMessage
{
    public readonly List<RescueCarPlace> Places = places;
    public readonly NetEntity Chart = chart;
    public readonly Vector2 Position = position;
    public readonly RescueCarPhase Phase = phase;
    public readonly NetEntity? Goal = goal;
    public readonly Vector2? Spot = spot;
    public readonly NetEntity? Dock = dock;
    public readonly string DockLabel = dockLabel;
    public readonly TimeSpan Until = until;
    public readonly TimeSpan Ready = ready;
    public readonly float Range = range;
    public readonly float Pace = pace;
}

[Serializable, NetSerializable]
public sealed class RescueCarGoalMessage(NetEntity? grid, Vector2 spot) : BoundUserInterfaceMessage
{
    public readonly NetEntity? Grid = grid;
    public readonly Vector2 Spot = spot;
}

[Serializable, NetSerializable]
public sealed class RescueCarOrderMessage(RescueCarOrder order) : BoundUserInterfaceMessage
{
    public readonly RescueCarOrder Order = order;
}
