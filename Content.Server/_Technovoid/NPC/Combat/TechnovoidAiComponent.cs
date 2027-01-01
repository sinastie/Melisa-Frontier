namespace Content.Server._Technovoid.NPC.Combat;

[RegisterComponent]
public sealed partial class TechnovoidAiComponent : Component
{
    [DataField]
    public TimeSpan DecisionInterval = TimeSpan.FromSeconds(0.75);

    [DataField]
    public bool CanOpenDoors = true;

    [DataField]
    public bool Wild;

    [ViewVariables]
    public bool Controlled;

    [ViewVariables]
    public bool Commanded;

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
public readonly record struct TechnovoidAiThinkEvent;

[ByRefEvent]
public readonly record struct TechnovoidAiReleasedEvent;
