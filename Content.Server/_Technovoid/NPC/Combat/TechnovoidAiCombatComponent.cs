using System.Numerics;

namespace Content.Server._Technovoid.NPC.Combat;

public enum TechnovoidAiCombatPhase : byte
{
    Idle,
    Chasing,
    Searching,
    Attacking,
    Retreating,
}

[RegisterComponent]
public sealed partial class TechnovoidAiCombatComponent : Component
{
    [DataField]
    public float SightRange = 12f;

    [DataField]
    public TimeSpan Memory = TimeSpan.FromSeconds(10);

    [DataField]
    public int FlankRange = 5;

    [DataField]
    public TimeSpan FlankHold = TimeSpan.FromSeconds(3);

    [DataField]
    public TimeSpan Alert = TimeSpan.FromSeconds(10);

    [DataField]
    public float PackRange = 12f;

    [DataField]
    public float RetreatDamage = 0.5f;

    [DataField]
    public TimeSpan RetreatTime = TimeSpan.FromSeconds(8);

    [DataField]
    public TimeSpan RetreatCooldown = TimeSpan.FromSeconds(30);

    [DataField]
    public float RoamRange = 5f;

    [ViewVariables]
    public TechnovoidAiCombatPhase Phase;

    [ViewVariables]
    public EntityUid? Target;

    [ViewVariables]
    public Vector2 LastSeen;

    [ViewVariables]
    public EntityUid? LastSeenGrid;

    [ViewVariables]
    public TimeSpan RememberUntil;

    [ViewVariables]
    public Vector2? Flank;

    [ViewVariables]
    public TimeSpan FlankUntil;

    [ViewVariables]
    public EntityUid? HurtBy;

    [ViewVariables]
    public Vector2 HurtFrom;

    [ViewVariables]
    public TimeSpan HurtUntil;

    [ViewVariables]
    public TimeSpan NextAlarm;

    [ViewVariables]
    public TimeSpan RetreatUntil;

    [ViewVariables]
    public TimeSpan NextRetreat;

    [ViewVariables]
    public TimeSpan NextRoam;

    [ViewVariables]
    public TimeSpan Ducked;
}
