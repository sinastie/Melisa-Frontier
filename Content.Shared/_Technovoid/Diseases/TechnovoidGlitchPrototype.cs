using Content.Shared.Roles;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._Technovoid.Diseases;

[Prototype]
public sealed partial class TechnovoidGlitchPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public List<ProtoId<JobPrototype>> Strangers = new();

    [DataField(required: true)]
    public List<EntProtoId> Litter = new();

    [DataField(required: true)]
    public List<GlitchBeast> Vermin = new();

    [DataField(required: true)]
    public List<GlitchBeast> Zoo = new();

    [DataField(required: true)]
    public List<SoundSpecifier> Noises = new();

    [DataField(required: true)]
    public SoundSpecifier Punch = default!;

    [DataField(required: true)]
    public SoundSpecifier Fall = default!;

    [DataField(required: true)]
    public SoundSpecifier Scream = default!;

    [DataField(required: true)]
    public SoundSpecifier Heartbeat = default!;

    [DataField(required: true)]
    public SoundSpecifier Ringing = default!;

    [DataField(required: true)]
    public List<ProtoId<TechnovoidGlitchPlacePrototype>> Places = new();
}

[DataDefinition]
public sealed partial class GlitchBeast
{
    [DataField(required: true)]
    public EntProtoId Look;

    [DataField]
    public SoundSpecifier? Cry;

    [DataField]
    public float Speed = 2f;
}
