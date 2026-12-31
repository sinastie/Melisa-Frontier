using System.Numerics;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Mapping;

[Serializable, NetSerializable]
public sealed class GridGlueFxEvent : EntityEventArgs
{
    public Vector2 Center;
    public List<NetCoordinates> Glued = new();
    public List<NetCoordinates> Loose = new();
}
