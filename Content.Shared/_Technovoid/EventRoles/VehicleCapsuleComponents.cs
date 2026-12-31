using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.EventRoles;

[RegisterComponent]
public sealed partial class VehicleCapsuleComponent : Component
{
    public const string Slot = "vehicle_capsule";

    [DataField(required: true)]
    public EntProtoId Vehicle;

    [DataField(required: true)]
    public EventUplink Role;

    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(1.5);

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Items/Handcuffs/cuff_end.ogg");
}

[RegisterComponent]
public sealed partial class FoldableVehicleComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Capsule;

    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(2.5);
}

[Serializable, NetSerializable]
public sealed partial class VehicleUnpackDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class VehiclePackDoAfterEvent : SimpleDoAfterEvent;
