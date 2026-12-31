using Content.Shared.Chat.Prototypes;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._Technovoid.Diseases;

[ImplicitDataDefinitionForInheritors]
public abstract partial class DiseaseSymptom
{
    [DataField]
    public DiseaseStage From = DiseaseStage.Onset;

    [DataField]
    public DiseaseStage To = DiseaseStage.Decline;

    [DataField]
    public float Every = 40f;

    [DataField]
    public float Spread;

    [DataField]
    public ProtoId<ReagentPrototype>? Relief;

    public bool IsActive(DiseaseStage stage)
    {
        return stage >= From && stage <= To;
    }
}

public sealed partial class EmoteSymptom : DiseaseSymptom
{
    [DataField(required: true)]
    public ProtoId<EmotePrototype> Emote;
}

public sealed partial class LineSymptom : DiseaseSymptom
{
    [DataField(required: true)]
    public string Line = string.Empty;

    [DataField]
    public int Count = 3;

    public List<string>? Texts;
}

public sealed partial class SoundSymptom : DiseaseSymptom
{
    [DataField(required: true)]
    public SoundSpecifier Sound = default!;

    [DataField]
    public bool Moving;
}

public sealed partial class HeatSymptom : DiseaseSymptom
{
    [DataField(required: true)]
    public float Target;

    [DataField]
    public float Pull = 0.06f;
}

public sealed partial class HarmSymptom : DiseaseSymptom
{
    [DataField(required: true)]
    public DamageSpecifier Damage = new();

    [DataField]
    public float Cap = 30f;

    [DataField]
    public float HardCap = 95f;
}

public sealed partial class MendSymptom : DiseaseSymptom
{
    [DataField(required: true)]
    public DamageSpecifier Damage = new();
}

public sealed partial class SpeedSymptom : DiseaseSymptom
{
    [DataField(required: true)]
    public float Speed = 1f;
}

public enum DiseaseStatus : byte
{
    Drowsy,
    Stutter,
    Slur,
    Jitter,
    Rainbow,
}

public sealed partial class StatusSymptom : DiseaseSymptom
{
    [DataField(required: true)]
    public DiseaseStatus Status;

    [DataField]
    public float Time = 8f;
}

public sealed partial class VomitSymptom : DiseaseSymptom;

public sealed partial class DropSymptom : DiseaseSymptom;

public sealed partial class FallSymptom : DiseaseSymptom
{
    [DataField]
    public float Time = 2f;
}

public sealed partial class SleepSymptom : DiseaseSymptom
{
    [DataField]
    public float Time = 12f;
}

public sealed partial class NeedSymptom : DiseaseSymptom
{
    [DataField]
    public float Hunger;

    [DataField]
    public float Thirst;
}

public sealed partial class BleedSymptom : DiseaseSymptom
{
    [DataField]
    public float Bleed;

    [DataField]
    public float Blood;

    [DataField]
    public float Floor = 0.6f;
}

public sealed partial class VisionSymptom : DiseaseSymptom
{
    [DataField(required: true)]
    public DiseaseVision Vision;

    [DataField]
    public float Power = 1f;
}

public sealed partial class LampSymptom : DiseaseSymptom
{
    [DataField]
    public float Range = 4f;
}

public enum DiseaseSpeech : byte
{
    Echo,
    Whisper,
    Falter,
}

public sealed partial class SpeechSymptom : DiseaseSymptom
{
    [DataField(required: true)]
    public DiseaseSpeech Speech;
}

public enum DiseasePull : byte
{
    Shiver,
    Inward,
    Swirl,
    Outward,
}

public sealed partial class PullSymptom : DiseaseSymptom
{
    [DataField(required: true)]
    public DiseasePull Pull;

    [DataField]
    public float Range = 4f;

    [DataField]
    public float Speed = 3f;
}

public sealed partial class WarmthSymptom : DiseaseSymptom
{
    [DataField(required: true)]
    public float Floor;
}

public sealed partial class EmbraceSymptom : DiseaseSymptom
{
    [DataField(required: true)]
    public string Scene = string.Empty;

    [DataField]
    public int Lines = 5;

    [DataField]
    public float Hold = 14f;

    [DataField]
    public float Longest = 40f;

    [DataField]
    public float Beat = 4f;

    [DataField]
    public float Gain = 14f;

    [DataField]
    public float Thirst;

    public Dictionary<string, string>? Texts;
}

public sealed partial class KeenSymptom : DiseaseSymptom;

public sealed partial class BrittleSymptom : DiseaseSymptom
{
    [DataField(required: true)]
    public DamageModifierSet Modifiers = new();
}

public sealed partial class GrantSymptom : DiseaseSymptom
{
    [DataField(required: true)]
    public ComponentRegistry Components = new();
}

public sealed partial class JumpSymptom : DiseaseSymptom
{
    [DataField]
    public float Range = 3f;
}

public sealed partial class ShotSymptom : DiseaseSymptom
{
    [DataField(required: true)]
    public EntProtoId Projectile;

    [DataField]
    public float Speed = 18f;
}

public sealed partial class BlotSymptom : DiseaseSymptom
{
    [DataField]
    public float Seed;
}

public sealed partial class BondSymptom : DiseaseSymptom;

public sealed partial class MutateSymptom : DiseaseSymptom;

public sealed partial class CrumbleSymptom : DiseaseSymptom
{
    [DataField]
    public float Range = 1.5f;
}
