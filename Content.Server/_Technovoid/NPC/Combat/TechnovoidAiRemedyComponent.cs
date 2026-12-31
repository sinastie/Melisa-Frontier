using Content.Shared.Damage.Prototypes;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._Technovoid.NPC.Combat;

[RegisterComponent]
public sealed partial class TechnovoidAiRemedyComponent : Component
{
    [DataField(required: true)]
    public List<ProtoId<DamageTypePrototype>> Heals = new();

    [DataField]
    public float Amount = 5f;

    [DataField]
    public int Doses = 8;

    [DataField]
    public float Bleeding = -1f;

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Items/hypospray.ogg");
}
