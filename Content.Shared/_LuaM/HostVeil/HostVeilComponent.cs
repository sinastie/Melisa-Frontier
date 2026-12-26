using Robust.Shared.GameStates;
using Robust.Shared.Network;

namespace Content.Shared._LuaM.HostVeil;

[RegisterComponent, NetworkedComponent]
public sealed partial class HostVeilComponent : Component
{
    [ViewVariables]
    public NetUserId? User;
}
