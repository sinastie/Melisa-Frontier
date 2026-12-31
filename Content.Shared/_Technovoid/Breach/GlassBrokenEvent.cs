using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Breach;

[Serializable, NetSerializable]
public sealed class GlassBrokenEvent(NetEntity pane) : EntityEventArgs
{
    public readonly NetEntity Pane = pane;
}
