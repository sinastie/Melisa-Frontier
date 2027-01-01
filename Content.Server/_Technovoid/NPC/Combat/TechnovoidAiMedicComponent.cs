using Content.Shared.DoAfter;
using Robust.Shared.Prototypes;

namespace Content.Server._Technovoid.NPC.Combat;

[RegisterComponent]
[Access(typeof(TechnovoidAiMedicSystem))]
public sealed partial class TechnovoidAiMedicComponent : Component
{
    [DataField(required: true)]
    public Dictionary<EntProtoId, int> Supplies = new();

    [DataField]
    public float TreatDamage = 0.2f;

    [DataField]
    public float InjectDamage = 0.5f;

    [DataField]
    public float Bleeding = 0.5f;

    [DataField]
    public float HeavyBleeding = 3f;

    [DataField]
    public float Caution = 12f;

    [DataField]
    public TimeSpan Calm = TimeSpan.FromSeconds(1.5);

    [DataField]
    public float FightDamage = 0.3f;

    [DataField]
    public float Danger = 4f;

    [DataField]
    public TimeSpan Lull = TimeSpan.FromSeconds(2);

    [DataField]
    public TimeSpan DressingTime = TimeSpan.FromSeconds(8);

    [DataField]
    public TimeSpan DressingCooldown = TimeSpan.FromSeconds(12);

    [DataField]
    public TimeSpan TreatCooldown = TimeSpan.FromSeconds(2);

    [DataField]
    public TimeSpan InjectCooldown = TimeSpan.FromSeconds(25);

    [DataField]
    public float LootChance = 0.35f;

    [ViewVariables]
    public EntityUid? Item;

    [ViewVariables]
    public EntityUid? Patient;

    [ViewVariables]
    public EntProtoId Kind;

    [ViewVariables]
    public DoAfterId? DoAfter;

    [ViewVariables]
    public bool Halted;

    [ViewVariables]
    public TimeSpan NextCheck;

    [ViewVariables]
    public TimeSpan NextTreat;

    [ViewVariables]
    public TimeSpan NextInject;

    [ViewVariables]
    public TimeSpan LastThreat;

    [ViewVariables]
    public TimeSpan LastHit;

    [ViewVariables]
    public TimeSpan NextDressing;

    [ViewVariables]
    public TimeSpan DressingUntil;

    [ViewVariables]
    public EntProtoId? Remedy;

    [ViewVariables]
    public int Doses;

    [ViewVariables]
    public TimeSpan NextDose;
}
