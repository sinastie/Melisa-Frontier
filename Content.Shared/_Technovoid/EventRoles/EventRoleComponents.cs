using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.EventRoles;

[Serializable, NetSerializable]
public enum EventUplink : byte
{
    Guide,
    Medic,
    Keeper,
    Trauma,
    TraumaLeader,
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class EventRoleComponent : Component
{
    [DataField, AutoNetworkedField]
    public List<EventUplink> Uplinks = new();

    [DataField]
    public bool Aid;
}

[RegisterComponent, NetworkedComponent]
public sealed partial class EventUplinkComponent : Component
{
    [DataField(required: true)]
    public EventUplink Kind;
}

[RegisterComponent, NetworkedComponent]
public sealed partial class UplinkMasterComponent : Component
{
    public override bool SendOnlyToOwner => true;
}

[RegisterComponent]
public sealed partial class SealedGiftComponent : Component;
