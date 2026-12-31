using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Lighting;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, UnsavedComponent]
public sealed partial class TechnovoidBeamAimComponent : Component
{
    [AutoNetworkedField]
    public Angle Aim;

    public TimeSpan NextUpdate;
}

[Serializable, NetSerializable]
public sealed class TechnovoidBeamAimEvent(Angle aim) : EntityEventArgs
{
    public Angle Aim = aim;
}
