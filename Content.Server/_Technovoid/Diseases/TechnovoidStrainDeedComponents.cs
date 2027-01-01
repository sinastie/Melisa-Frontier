using System.Numerics;

namespace Content.Server._Technovoid.Diseases;

[RegisterComponent]
public sealed partial class TechnovoidPossessedHelmComponent : Component
{
    [ViewVariables]
    public HelmMove Move;

    [ViewVariables]
    public EntityUid? Prey;

    [ViewVariables]
    public Vector2 Course;

    [ViewVariables]
    public TimeSpan Started;

    [ViewVariables]
    public TimeSpan BackUntil;

    [ViewVariables]
    public float Spin;

    [ViewVariables]
    public int Hits;
}

public enum HelmMove : byte
{
    Spin,
    Jerk,
    Away,
    Drift,
    Ram,
}

[RegisterComponent]
public sealed partial class TechnovoidTakenShuttleComponent : Component;

[RegisterComponent]
public sealed partial class TechnovoidChangelingComponent : Component;

[ByRefEvent]
public record struct TechnovoidPowerTallyEvent(float Battery = 0f, float Load = 0f, bool Rogue = false);
