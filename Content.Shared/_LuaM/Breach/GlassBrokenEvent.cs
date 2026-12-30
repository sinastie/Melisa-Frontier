using Robust.Shared.Serialization;

namespace Content.Shared._LuaM.Breach;

[Serializable, NetSerializable]
public sealed class GlassBrokenEvent(NetEntity pane) : EntityEventArgs
{
    public readonly NetEntity Pane = pane;
}
