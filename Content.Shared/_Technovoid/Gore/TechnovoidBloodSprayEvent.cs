using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Gore;

[Serializable, NetSerializable]
public sealed class TechnovoidBloodSprayEvent(
    NetEntity target,
    Angle direction,
    float power,
    bool through,
    bool artery,
    ProtoId<ReagentPrototype> reagent) : EntityEventArgs
{
    public readonly NetEntity Target = target;
    public readonly Angle Direction = direction;
    public readonly float Power = power;
    public readonly bool Through = through;
    public readonly bool Artery = artery;
    public readonly ProtoId<ReagentPrototype> Reagent = reagent;
}
