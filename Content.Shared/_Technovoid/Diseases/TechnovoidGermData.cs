using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Diseases;

[ImplicitDataDefinitionForInheritors, Serializable, NetSerializable]
public sealed partial class TechnovoidGermData : ReagentData
{
    [DataField]
    public int Germ;

    public override ReagentData Clone()
    {
        return this;
    }

    public override bool Equals(ReagentData? other)
    {
        return other is TechnovoidGermData data && data.Germ == Germ;
    }

    public override int GetHashCode()
    {
        return Germ;
    }
}
