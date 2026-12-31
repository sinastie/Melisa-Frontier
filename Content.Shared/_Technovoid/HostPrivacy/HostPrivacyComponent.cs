using Robust.Shared.GameStates;

namespace Content.Shared._Technovoid.HostPrivacy;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class HostPrivacyComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public bool NoStrip;

    [ViewVariables, AutoNetworkedField]
    public bool NoExamine;
}
