namespace Content.Server._LuaM.NPC.Combat;

[RegisterComponent]
public sealed partial class LuaMAiComponent : Component
{
    [DataField]
    public TimeSpan DecisionInterval = TimeSpan.FromSeconds(0.75);

    [DataField]
    public bool CanOpenDoors = true;

    [ViewVariables]
    public bool Controlled;

    [ViewVariables]
    public bool Sprint;

    [ViewVariables]
    public TimeSpan YieldUntil;

    [ViewVariables]
    public TimeSpan NextDecision;

    [ViewVariables]
    public ulong Decisions;

    [ViewVariables]
    public int PerceptionCursor;
}

[ByRefEvent]
public readonly record struct LuaMAiThinkEvent;

[ByRefEvent]
public readonly record struct LuaMAiReleasedEvent;
