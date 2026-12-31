using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.HostVeil;

[Serializable, NetSerializable]
public sealed class HostGhostSightEvent(bool shown) : EntityEventArgs
{
    public readonly bool Shown = shown;
}
