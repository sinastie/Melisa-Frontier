using System.Numerics;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Technovoid.Breach;

[Flags]
public enum BreachFlags : byte
{
    None = 0,
    Skin = 1 << 0,
    Tiny = 1 << 1,
    Big = 1 << 2,
    Through = 1 << 3,
    Hot = 1 << 4,
}

[DataDefinition, Serializable, NetSerializable]
public partial struct BreachHole
{
    [DataField]
    public Vector2 Position;

    [DataField]
    public Vector2 Direction = Vector2.UnitX;

    [DataField]
    public float Length = 1f;

    [DataField]
    public float Near;

    [DataField]
    public float Far;

    [DataField]
    public float Seed;

    [DataField]
    public float Soot;

    [DataField]
    public BreachFlags Flags;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan Time;

    public BreachHole()
    {
    }

    public readonly float Radius => (Near + Far) * 0.5f;

    public readonly bool Has(BreachFlags flag) => (Flags & flag) != 0;

    public readonly bool Cuts => Has(BreachFlags.Through) && !Has(BreachFlags.Skin);
}
