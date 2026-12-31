using Content.Shared.Humanoid;
using Robust.Shared.Prototypes;

namespace Content.Shared._Technovoid.Tattoo;

[Prototype]
public sealed partial class TattooStampPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public int Order;

    [DataField(required: true)]
    public List<string> Rows = new();

    [DataField(required: true)]
    public List<string> Small = new();

    [DataField(required: true)]
    public List<string> Tiny = new();
}

[Prototype]
public sealed partial class TattooPatternPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public int Order;

    [DataField(required: true)]
    public List<string> Rows = new();
}

[Prototype]
public sealed partial class TattooStudioPrototype : IPrototype
{
    public static readonly ProtoId<TattooStudioPrototype> Default = "Default";

    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public List<TattooPart> Parts = new();

    [DataField(required: true)]
    public List<Color> Inks = new();
}

[DataDefinition]
public sealed partial class TattooPart
{
    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public List<HumanoidVisualLayers> Layers = new();

    [DataField]
    public TattooSide? Side;

    [DataField]
    public Vector2i? Rows;

    [DataField]
    public bool Wide;

    public bool Whole => Layers.Count == TattooBody.Layers.Length;

    public bool Holds(int row) => Rows is not { } rows || row >= rows.X && row <= rows.Y;
}

public static class TattooTone
{
    private const char Bare = '.';
    private const char Half = '+';
    private const float HalfTone = 0.55f;

    public static float Of(char cell) => cell switch
    {
        Bare => 0f,
        Half => HalfTone,
        _ => 1f,
    };
}
