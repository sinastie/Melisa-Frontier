using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Economy;

[Serializable, NetSerializable]
public enum LeftoverChargeVisuals : byte
{
    Level,
}

[Serializable, NetSerializable]
public enum LeftoverChargeLevel : byte
{
    Empty,
    Low,
    High,
}

[Serializable, NetSerializable]
public enum EnergyConverterVisuals : byte
{
    Running,
}

[Serializable, NetSerializable]
public sealed partial class ChargeClampDoAfterEvent : SimpleDoAfterEvent;
