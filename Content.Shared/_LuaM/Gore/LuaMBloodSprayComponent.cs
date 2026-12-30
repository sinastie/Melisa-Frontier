using Robust.Shared.GameStates;

namespace Content.Shared._LuaM.Gore;

// -- Пятно крови на стене: декаль под стеной не видна, поэтому это сущность
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class LuaMBloodSplatComponent : Component
{
    [DataField, AutoNetworkedField]
    public Color Color = Color.White;

    [DataField, AutoNetworkedField]
    public string State = "splatter1";
}
