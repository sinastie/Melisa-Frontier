using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Sandbox;

[Serializable, NetSerializable]
public sealed class EraserFxEvent(NetCoordinates spot, bool erased) : EntityEventArgs
{
    public const float Window = 0.7f;

    public readonly NetCoordinates Spot = spot;
    public readonly bool Erased = erased;
}
