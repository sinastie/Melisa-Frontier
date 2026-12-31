using Content.Shared.Explosion;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Explosion;

[Serializable, NetSerializable]
public sealed class BlastPulseEvent(MapCoordinates epicenter, ProtoId<ExplosionPrototype> explosion) : EntityEventArgs
{
    public readonly MapCoordinates Epicenter = epicenter;
    public readonly ProtoId<ExplosionPrototype> Explosion = explosion;
}
