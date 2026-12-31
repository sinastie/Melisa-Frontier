using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Toys;

[Serializable, NetSerializable]
public sealed class ToyModeEvent(NetEntity toy, int mode) : EntityEventArgs
{
    public readonly NetEntity Toy = toy;
    public readonly int Mode = mode;
}
