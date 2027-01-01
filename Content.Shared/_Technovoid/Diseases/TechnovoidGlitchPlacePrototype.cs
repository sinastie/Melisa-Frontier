using Content.Shared.Maps;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._Technovoid.Diseases;

[Prototype]
public sealed partial class TechnovoidGlitchPlacePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public ProtoId<ContentTileDefinition> Floor;

    [DataField]
    public Color Ambient = Color.Black;

    [DataField]
    public SoundSpecifier? Hum;

    [DataField]
    public SoundSpecifier? Cry;

    [DataField]
    public float CryEvery = 15f;

    [DataField]
    public int People = 3;

    [DataField(required: true)]
    public Dictionary<string, GlitchBrick> Bricks = new();

    [DataField(required: true)]
    public List<string> Rows = new();
}

[DataDefinition]
public sealed partial class GlitchBrick
{
    [DataField]
    public ProtoId<ContentTileDefinition>? Tile;

    [DataField]
    public List<EntProtoId> Spawn = new();

    [DataField]
    public List<EntProtoId> Any = new();

    [DataField]
    public float Chance = 1f;

    [DataField]
    public Direction Face = Direction.Invalid;

    [DataField]
    public bool Solid;

    [DataField]
    public bool Start;

    [DataField]
    public bool Haunt;

    [DataField]
    public Color? Light;

    [DataField]
    public float Radius = 6f;

    [DataField]
    public float Energy = 1.2f;

    [DataField]
    public float Flicker;
}
