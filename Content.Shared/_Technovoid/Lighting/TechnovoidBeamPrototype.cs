using Robust.Shared.Prototypes;

namespace Content.Shared._Technovoid.Lighting;

[Prototype]
public sealed partial class TechnovoidBeamPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public ProtoId<LightMaskPrototype> Mask;

    [DataField(required: true)]
    public HashSet<ProtoId<LightMaskPrototype>> Replace = new();

    [DataField]
    public float Reach = 110f;

    [DataField]
    public float Stiffness = 55f;

    [DataField]
    public float Damping = 0.72f;

    [DataField]
    public float MaxTurn = 720f;

    [DataField]
    public float SwayPerSpeed = 1.5f;

    [DataField]
    public float SwayLimit = 9f;

    [DataField]
    public float StepRate = 0.55f;

    [DataField]
    public float StepRatePerSpeed = 0.2f;

    [DataField]
    public float Tremor = 0.7f;

    [DataField]
    public float SendStep = 2f;

    [DataField]
    public TimeSpan SendGap = TimeSpan.FromSeconds(0.08);
}
