using Content.Shared._Technovoid.Diseases;
using Content.Shared.FixedPoint;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._Technovoid.Diseases;

[RegisterComponent]
public sealed partial class TechnovoidSwabComponent : Component
{
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(2);

    [ViewVariables]
    public readonly List<DiseaseSample> Samples = new();

    [ViewVariables]
    public bool Used;
}

[RegisterComponent]
public sealed partial class TechnovoidAmpouleComponent : Component
{
    [DataField]
    public ProtoId<TechnovoidDiseasePrototype>? Disease;

    [DataField]
    public ProtoId<TechnovoidStrainPrototype>? Strain;

    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(4);

    [ViewVariables]
    public DiseaseSample? Sample;
}

[RegisterComponent]
public sealed partial class TechnovoidVaccineComponent : Component
{
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(2);

    [ViewVariables]
    public DiseaseSample? Sample;
}

[RegisterComponent]
public sealed partial class TechnovoidDiagnoserComponent : Component
{
    [DataField]
    public TimeSpan Time = TimeSpan.FromSeconds(20);

    [DataField]
    public EntProtoId Paper = "DiagnosisReportPaper";

    [DataField]
    public FixedPoint2 Portion = 1;

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Machines/diagnoser_printing.ogg");

    [ViewVariables]
    public readonly List<DiseaseSample> Samples = new();

    [ViewVariables]
    public string Source = string.Empty;

    [ViewVariables]
    public TimeSpan? ReadyAt;

    [ViewVariables]
    public bool Open;
}

[RegisterComponent]
public sealed partial class TechnovoidVaccinatorComponent : Component
{
    [DataField]
    public TimeSpan Time = TimeSpan.FromSeconds(40);

    [DataField]
    public EntProtoId Vaccine = "Vaccine";

    [DataField]
    public int Doses = 3;

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Machines/blender.ogg");

    [ViewVariables]
    public DiseaseSample? Sample;

    [ViewVariables]
    public TimeSpan? ReadyAt;
}

[RegisterComponent]
public sealed partial class TechnovoidInfectorComponent : Component
{
    [ViewVariables]
    public InfectorSettings Settings = new();

    [ViewVariables]
    public readonly List<string> Log = new();
}
