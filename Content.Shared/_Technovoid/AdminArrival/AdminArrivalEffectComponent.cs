using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Technovoid.AdminArrival;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class AdminArrivalEffectComponent : Component
{
    public const float LeaveSpeed = 1.5f;

    [DataField, AutoNetworkedField]
    public ProtoId<AdminArrivalPrototype>? Effect;

    [DataField, AutoNetworkedField]
    public EntityUid? Target;

    [DataField, AutoNetworkedField]
    public TimeSpan Start;

    [DataField, AutoNetworkedField]
    public bool Leaving;

    [DataField, AutoNetworkedField]
    public float From;
}
