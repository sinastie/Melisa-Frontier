using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._LuaM.Mapping;

[Serializable, NetSerializable]
public sealed class GridGlueFxEvent : EntityEventArgs
{
    public List<NetCoordinates> Glued = new();
    public List<NetCoordinates> Loose = new();
}
