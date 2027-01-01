namespace Content.Server._Technovoid.NPC.Combat;

public enum TechnovoidAiRescuePhase : byte
{
    None,
    Approaching,
    Dragging,
    Tending,
}

[RegisterComponent, Access(typeof(TechnovoidAiRescueSystem))]
public sealed partial class TechnovoidAiRescueComponent : Component
{
    [DataField]
    public float Range = 10f;

    [DataField]
    public float SightRange = 12f;

    [DataField]
    public float Danger = 4f;

    [DataField]
    public float SelfDamage = 0.5f;

    [DataField]
    public TimeSpan DragTime = TimeSpan.FromSeconds(10);

    [DataField]
    public TimeSpan Patience = TimeSpan.FromSeconds(45);

    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(8);

    [ViewVariables]
    public TechnovoidAiRescuePhase Phase;

    [ViewVariables]
    public EntityUid? Patient;

    [ViewVariables]
    public TimeSpan Until;

    [ViewVariables]
    public TimeSpan DragUntil;

    [ViewVariables]
    public TimeSpan NextCheck;

    [ViewVariables]
    public TimeSpan NextRescue;
}
