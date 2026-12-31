using Content.Shared._Shitmed.Targeting;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Gore;

[Serializable, NetSerializable]
public enum WoundKind : byte
{
    Bruise,
    Burn,
    Slash,
    Hole,
    Crater,
    Break,
    Stump,
    Half,
}

[Serializable, NetSerializable]
public readonly record struct WoundMark(WoundKind Kind, TargetBodyPart Part, byte Turn, byte Along, byte Power, sbyte Tilt, ushort Seed)
{
    public bool Heavy => Kind >= WoundKind.Crater;
}
