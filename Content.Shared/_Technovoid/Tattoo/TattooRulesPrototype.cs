using Robust.Shared.Prototypes;

namespace Content.Shared._Technovoid.Tattoo;

[Prototype]
public sealed partial class TattooRulesPrototype : IPrototype
{
    public static readonly ProtoId<TattooRulesPrototype> Default = "Default";

    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public TattooLimits Limits = new();
}

[DataDefinition]
public sealed partial class TattooLimits
{
    [DataField]
    public int Grid = 128;

    [DataField]
    public int Inks = 15;

    [DataField]
    public int Cells = 28000;

    [DataField]
    public int Bytes = 24000;
}
