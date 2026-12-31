using Content.Shared.Alert;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Technovoid.Crit;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class TechnovoidCritComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool Fainted;

    [DataField]
    public float CrawlSpeed = 0.6f;

    [DataField]
    public float Limit = 100f;

    [DataField]
    public float Strength = 100f;

    [DataField]
    public float Regen = 1.5f;

    [DataField]
    public TimeSpan RestDelay = TimeSpan.FromSeconds(3);

    [DataField]
    public float CrawlCost = 4f;

    [DataField]
    public float SpeechCost = 4f;

    [DataField]
    public float LetterCost = 0.2f;

    [DataField]
    public float SpeechLimit = 16f;

    [DataField]
    public float BagCost = 8f;

    [DataField]
    public float TakeCost = 5f;

    [DataField]
    public float WorkCost = 12f;

    [DataField]
    public float TreatCost = 40f;

    [DataField]
    public float WarnAt = 30f;

    [DataField]
    public float WakeStrength = 35f;

    [DataField]
    public TimeSpan FaintMin = TimeSpan.FromSeconds(12);

    [DataField]
    public TimeSpan FaintMax = TimeSpan.FromSeconds(20);

    [DataField]
    public TimeSpan GruntMin = TimeSpan.FromSeconds(4);

    [DataField]
    public TimeSpan GruntMax = TimeSpan.FromSeconds(7);

    [DataField]
    public ProtoId<AlertPrototype> Alert = "TechnovoidCritStrength";

    public bool Warned;
    public short Shown = -1;
    public TimeSpan RestAt;
    public TimeSpan WakeAt;
    public TimeSpan NextGrunt;
    public TimeSpan EmoteAt;
    public CritEmote? Emote;
}

public enum CritEmote : byte
{
    Cough,
    Blood,
    Air,
    Pain,
    Sick,
}

[ByRefEvent]
public readonly record struct BagOpenedEvent(EntityUid Bag);
