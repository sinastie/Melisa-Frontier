using Content.Shared._Shitmed.Targeting;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Medical.Limbs;

[RegisterComponent]
public sealed partial class LimbTourniquetComponent : Component
{
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(3);

    [DataField]
    public TimeSpan SelfDelay = TimeSpan.FromSeconds(5);

    [DataField]
    public TimeSpan RemoveDelay = TimeSpan.FromSeconds(2);

    [DataField]
    public TimeSpan PainDelay = TimeSpan.FromMinutes(5);

    [DataField]
    public TimeSpan PainInterval = TimeSpan.FromSeconds(30);

    [DataField(required: true)]
    public DamageSpecifier PainDamage = new();

    [DataField]
    public float LegSpeed = 0.75f;

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Items/Medical/brutepack_end.ogg");
}

[Serializable, NetSerializable]
public sealed partial class LimbTourniquetDoAfterEvent : DoAfterEvent
{
    [DataField]
    public TargetBodyPart Limb;

    private LimbTourniquetDoAfterEvent()
    {
    }

    public LimbTourniquetDoAfterEvent(TargetBodyPart limb)
    {
        Limb = limb;
    }

    public override DoAfterEvent Clone() => this;
}

[Serializable, NetSerializable]
public sealed partial class LimbTourniquetRemoveDoAfterEvent : DoAfterEvent
{
    [DataField]
    public TargetBodyPart Limb;

    private LimbTourniquetRemoveDoAfterEvent()
    {
    }

    public LimbTourniquetRemoveDoAfterEvent(TargetBodyPart limb)
    {
        Limb = limb;
    }

    public override DoAfterEvent Clone() => this;
}
