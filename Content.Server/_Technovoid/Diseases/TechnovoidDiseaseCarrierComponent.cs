using Content.Shared._Technovoid.Diseases;
using Robust.Shared.Prototypes;

namespace Content.Server._Technovoid.Diseases;

[RegisterComponent]
public sealed partial class TechnovoidDiseaseCarrierComponent : Component
{
    [DataField]
    public bool Machine;

    [DataField]
    public bool Dormant;

    [ViewVariables]
    public readonly List<ActiveDisease> Diseases = new();

    [ViewVariables]
    public readonly HashSet<(string Disease, int Strain)> Immune = new();

    [ViewVariables]
    public readonly HashSet<string> Granted = new();

    [ViewVariables]
    public int? Germ;

    [ViewVariables]
    public TimeSpan RestUntil;

    [ViewVariables]
    public TimeSpan BoostUntil;

    [ViewVariables]
    public TimeSpan ShieldedUntil;

    [ViewVariables]
    public TimeSpan OpenWoundSince;

    [ViewVariables]
    public float Rads;

    [ViewVariables]
    public TimeSpan LastRads;

    [ViewVariables]
    public string? Heard;

    [ViewVariables]
    public DiseaseEmbrace? Embrace;
}

[RegisterComponent]
public sealed partial class TechnovoidDiseaseSmearComponent : Component
{
    [ViewVariables]
    public readonly List<DiseaseSample> Samples = new();

    [ViewVariables]
    public TimeSpan Until;
}

[RegisterComponent]
public sealed partial class TechnovoidDiseaseBiterComponent : Component
{
    [DataField(required: true)]
    public ProtoId<TechnovoidDiseasePrototype> Disease;

    [DataField]
    public float Chance = 0.12f;
}

[RegisterComponent]
public sealed partial class TechnovoidDiseaseGuardComponent : Component
{
    [DataField]
    public float Factor = 0.1f;
}

[RegisterComponent]
public sealed partial class TechnovoidIntimacyShieldComponent : Component
{
    [DataField]
    public TimeSpan Time = TimeSpan.FromMinutes(40);
}
