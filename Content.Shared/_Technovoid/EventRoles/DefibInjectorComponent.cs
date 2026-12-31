using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.EventRoles;

[RegisterComponent]
public sealed partial class DefibInjectorComponent : Component
{
    [DataField(required: true)]
    public DamageSpecifier Heal = new();

    [DataField]
    public Solution Dose = new();

    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(1.5);

    [DataField]
    public SoundSpecifier ChargeSound = new SoundPathSpecifier("/Audio/Items/Defib/defib_charge.ogg");

    [DataField]
    public SoundSpecifier ZapSound = new SoundPathSpecifier("/Audio/Items/Defib/defib_zap.ogg");

    [DataField]
    public SoundSpecifier FailSound = new SoundPathSpecifier("/Audio/Items/Defib/defib_failed.ogg");
}

[Serializable, NetSerializable]
public sealed partial class DefibInjectorDoAfterEvent : SimpleDoAfterEvent;
