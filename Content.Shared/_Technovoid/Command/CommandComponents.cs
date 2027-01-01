using System.Numerics;
using Robust.Shared.GameStates;

namespace Content.Shared._Technovoid.Command;

[RegisterComponent, NetworkedComponent]
public sealed partial class TechnovoidCommandRemoteComponent : Component;

[RegisterComponent, NetworkedComponent, UnsavedComponent, AutoGenerateComponentState]
public sealed partial class TechnovoidCommanderComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public EntityUid? Eye;

    [ViewVariables]
    public EntityUid? Remote;

    [ViewVariables]
    public bool Fov;

    [ViewVariables]
    public Vector2 MaxZoom;

    public override bool SendOnlyToOwner => true;
}
