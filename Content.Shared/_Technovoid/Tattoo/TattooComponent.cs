using Robust.Shared.GameStates;

namespace Content.Shared._Technovoid.Tattoo;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
[Access(typeof(SharedTattooSystem))]
public sealed partial class TattooComponent : Component
{
    [DataField, AutoNetworkedField]
    public string Ink = string.Empty;
}
