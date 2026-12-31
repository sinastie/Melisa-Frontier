using Content.Shared.Chemistry.Reagent;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._Technovoid.BodyFluids;

[Prototype]
public sealed partial class TechnovoidBodyFluidsPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public List<ProtoId<SpeciesPrototype>> Species = new();

    [DataField]
    public ProtoId<ReagentPrototype>? Urine;

    [DataField]
    public ProtoId<ReagentPrototype>? Semen;

    [DataField]
    public ProtoId<ReagentPrototype>? Lubricant;
}
