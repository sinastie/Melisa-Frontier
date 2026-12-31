using Robust.Shared.GameStates;

namespace Content.Shared._Technovoid.Medical.Limbs;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class LimbTourniquetSlowComponent : Component
{
    [DataField, AutoNetworkedField]
    public float Speed = 1f;
}
