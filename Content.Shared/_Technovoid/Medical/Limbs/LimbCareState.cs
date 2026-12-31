using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Medical.Limbs;

[Serializable, NetSerializable]
public sealed class LimbCareState(float bleed, bool dressed, int? tourniquet)
{
    public readonly float Bleed = bleed;
    public readonly bool Dressed = dressed;
    public readonly int? Tourniquet = tourniquet;
}
