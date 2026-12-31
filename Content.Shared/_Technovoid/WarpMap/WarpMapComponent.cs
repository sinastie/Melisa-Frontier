using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.WarpMap;

[RegisterComponent]
public sealed partial class WarpMapComponent : Component
{
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(5);

    [ViewVariables]
    public TimeSpan Ready;

    [ViewVariables]
    public EntityCoordinates? Back;
}

[Serializable, NetSerializable]
public enum WarpMapUiKey : byte
{
    Key,
}
