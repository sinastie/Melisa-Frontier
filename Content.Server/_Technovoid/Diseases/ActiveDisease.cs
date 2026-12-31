using Content.Shared._Technovoid.Diseases;

namespace Content.Server._Technovoid.Diseases;

public sealed class ActiveDisease(TechnovoidDiseasePrototype proto, int strain, DiseaseKind kind, List<DiseaseSymptom> symptoms)
{
    public TechnovoidDiseasePrototype Proto = proto;
    public List<DiseaseSymptom> Symptoms = new(symptoms);
    public readonly Dictionary<DiseaseSymptom, TimeSpan> Next = new();
    public int Strain = strain;
    public DiseaseKind Kind = kind;
    public DiseaseStage Stage = DiseaseStage.Hidden;
    public float Minutes;
    public float Age;
    public float Healed;
    public int Courses;
    public TimeSpan CourseRest;
    public TimeSpan NextFeel;
    public TimeSpan NextBreath;
    public bool Sealed;
    public EntityUid? Partner;

    public float Force => Stage switch
    {
        DiseaseStage.Hidden => 0f,
        DiseaseStage.Onset => 0.35f,
        DiseaseStage.Growth => 0.65f,
        DiseaseStage.Peak => 1f,
        _ => Proto.Stay && !Proto.Cycle ? 1f : 0.4f,
    };
}

public sealed class DiseaseEmbrace(ActiveDisease disease, EmbraceSymptom scene, TimeSpan started)
{
    public readonly ActiveDisease Disease = disease;
    public readonly EmbraceSymptom Scene = scene;
    public readonly TimeSpan Started = started;
    public TimeSpan NextBeat = started;
    public int LastLine;
}

public readonly record struct DiseaseSample(string Disease, int Strain, DiseaseKind Kind, List<DiseaseSymptom> Symptoms);
