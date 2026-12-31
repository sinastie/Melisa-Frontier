using Content.Shared._Shitmed.Targeting;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.Medical.Limbs;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class LimbBleedingComponent : Component
{
    [DataField]
    public float StumpBleed = 6f;

    [DataField]
    public float MinBleed = 0.05f;

    [DataField]
    public float ReopenShare = 0.7f;

    [DataField]
    public float ReopenHitBleed = 0.5f;

    [DataField]
    public float ReopenHitChance = 0.6f;

    [DataField]
    public float ReopenRunChance = 0.02f;

    [DataField]
    public TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);

    [ViewVariables, AutoPausedField]
    public TimeSpan NextUpdate;

    [ViewVariables]
    public readonly Dictionary<TargetBodyPart, LimbWound> Wounds = new();

    [ViewVariables]
    public readonly Dictionary<TargetBodyPart, WornTourniquet> Tourniquets = new();

    public readonly Dictionary<TargetBodyPart, float> Hits = new();
    public GameTick HitTick;
    public bool HitsSpent;
    public bool Settling;
}

public sealed class LimbWound
{
    [ViewVariables]
    public float Bleed;

    [ViewVariables]
    public float Held;

    [ViewVariables]
    public float Dressed;
}

public sealed class WornTourniquet(EntityUid item, TimeSpan nextPain)
{
    [ViewVariables]
    public readonly EntityUid Item = item;

    [ViewVariables]
    public TimeSpan Time;

    [ViewVariables]
    public TimeSpan NextPain = nextPain;
}

[ByRefEvent]
public readonly record struct BleedAmountChangedEvent(float Amount, float Total);
