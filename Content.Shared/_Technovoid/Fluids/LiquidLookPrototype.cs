using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;

namespace Content.Shared._Technovoid.Fluids;

[Prototype]
public sealed partial class LiquidLookPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public List<ProtoId<ReagentPrototype>> Reagents = new();

    [DataField]
    public Color? Color;

    [DataField]
    public float Density = 3f;

    [DataField]
    public float Film;

    [DataField]
    public float Fizz;

    [DataField]
    public float Drying;

    [DataField]
    public bool Blood;
}
