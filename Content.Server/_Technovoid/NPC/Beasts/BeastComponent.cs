using System.Numerics;

namespace Content.Server._Technovoid.NPC.Beasts;

public enum BeastPhase : byte
{
    Calm,
    Track,
    Stalk,
    Prowl,
    Charge,
    Recoil,
    Flee,
}

[RegisterComponent, UnsavedComponent]
public sealed partial class BeastComponent : Component
{
    public BeastMindPrototype Mind = default!;

    [ViewVariables]
    public BeastPhase Phase;

    [ViewVariables]
    public EntityUid? Prey;

    [ViewVariables]
    public Vector2 LastSeen;

    [ViewVariables]
    public EntityUid? LastSeenGrid;

    [ViewVariables]
    public TimeSpan SeenAt;

    [ViewVariables]
    public TimeSpan RememberUntil;

    [ViewVariables]
    public TimeSpan PhaseUntil;

    [ViewVariables]
    public TimeSpan HurtAt;

    [ViewVariables]
    public TimeSpan NextCall;

    [ViewVariables]
    public TimeSpan NextFlee;

    [ViewVariables]
    public TimeSpan NextPounce;

    [ViewVariables]
    public int BitesLeft;

    [ViewVariables]
    public int Sniffs;

    [ViewVariables]
    public float Side = 1f;
}
