using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;

namespace Content.Shared._Technovoid.Diseases;

[Prototype]
public sealed partial class TechnovoidDiseasePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public string Key = string.Empty;

    [DataField(required: true)]
    public DiseaseGroup Group;

    [DataField(required: true)]
    public DiseaseKind Kind;

    [DataField]
    public HashSet<DiseaseWay> Ways = new();

    [DataField(required: true)]
    public int Strain;

    [DataField]
    public float Hide = 4f;

    [DataField]
    public float All = 25f;

    [DataField]
    public float Chance = 1f;

    [DataField]
    public float Weight;

    [DataField]
    public bool Hard;

    [DataField]
    public bool Stay;

    [DataField]
    public bool Cycle;

    [DataField]
    public bool Quiet;

    [DataField]
    public bool Garbled;

    [DataField]
    public bool Beneficial;

    [DataField]
    public bool Adult;

    [DataField]
    public bool Dark;

    [DataField]
    public bool SleepHeals;

    [DataField]
    public bool ByVoice;

    [DataField]
    public bool Bond;

    [DataField]
    public int Rolls;

    [DataField]
    public int Courses = 1;

    [DataField]
    public ProtoId<ReagentPrototype>? Mutagen;

    [DataField]
    public ProtoId<TechnovoidDiseasePrototype>? MutatesInto;

    [DataField(required: true)]
    public EntProtoId Ampoule;

    [DataField]
    public Color Tint = Color.White;

    [DataField]
    public List<DiseaseSymptom> Symptoms = new();

    public Dictionary<string, string>? Texts;
    public AmpouleLook? Look;

    public string LocalizedName => Line("name");

    public static TechnovoidDiseasePrototype Make(string id, AmpouleLook look, Dictionary<string, string> texts)
    {
        return new TechnovoidDiseasePrototype { ID = id, Key = id, Look = look, Texts = texts, Tint = look.Two };
    }

    public string Line(string part)
    {
        return Texts == null ? Loc.GetString($"technovoid-disease-{Key}-{part}") : Texts.GetValueOrDefault(part, string.Empty);
    }
}
