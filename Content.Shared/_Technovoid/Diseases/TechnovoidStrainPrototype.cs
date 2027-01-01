using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Tools;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Diseases;

[Serializable, NetSerializable]
public enum StrainLook : byte
{
    Rust,
    Acid,
    Mycelium,
    Glass,
    Noise,
    Ink,
    Helm,
    Leech,
    Moth,
    Blood,
    Swap,
    Mirage,
    Wires,
    Iron,
    Gills,
    Brood,
}

public enum StrainBoost : byte
{
    None,
    Wet,
    Bare,
    Warm,
    Cold,
    Dark,
    Power,
}

public enum StrainPlace : byte
{
    Wall,
    Door,
    Vent,
    Puddle,
    Cable,
    Machine,
    Bare,
    Dark,
    Helm,
    Lamp,
    Corner,
}

public enum StrainDeed : byte
{
    None,
    Steer,
    Drain,
    Dim,
    Melt,
    Swap,
    Haunt,
    Pull,
    Choke,
    Hatch,
}

[Prototype]
public sealed partial class TechnovoidStrainPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public string Key = string.Empty;

    [DataField(required: true)]
    public StrainLook Look;

    [DataField]
    public int Cap = 60;

    [DataField]
    public float Rate = 1f;

    [DataField]
    public bool Walls;

    [DataField]
    public float Weight = 1f;

    [DataField(required: true)]
    public EntProtoId Tile;

    [DataField]
    public EntProtoId? WallTile;

    [DataField]
    public EntProtoId? Source;

    [DataField(required: true)]
    public EntProtoId Ampoule;

    [DataField]
    public Color Tint = Color.White;

    [DataField]
    public StrainBoost Boost;

    [DataField]
    public StrainDeed Deed;

    [DataField]
    public float StarveMinutes;

    [DataField]
    public float Plain = 1f;

    [DataField]
    public Dictionary<StrainPlace, float> Likes = new();

    [DataField]
    public float Crowd = 1f;

    [DataField]
    public float Ahead = 1f;

    [DataField]
    public float Hops;

    [DataField]
    public bool Vents;

    [DataField]
    public bool Soles;

    [DataField]
    public Dictionary<ProtoId<TechnovoidDiseasePrototype>, float> Sickness = new();

    [DataField]
    public Dictionary<ProtoId<ReagentPrototype>, float> Killers = new();

    [DataField]
    public List<ProtoId<ToolQualityPrototype>> Tools = new();

    [DataField]
    public ProtoId<ToolQualityPrototype>? Hush;

    [DataField]
    public bool Burns;

    [DataField]
    public bool Buried;

    [DataField]
    public float Vacuum;

    [DataField]
    public bool Stains;

    [DataField]
    public bool Snares;

    [DataField]
    public bool Blinks;

    [DataField]
    public bool WeakensWalls;

    [DataField]
    public float CrackAge;

    [DataField]
    public float CrackShare;

    [DataField]
    public float HoleAge;

    [DataField]
    public float HoleShare;

    [DataField]
    public DamageSpecifier? Touch;

    public string LocalizedName => Loc.GetString($"technovoid-strain-{Key}-name");

    public string Line(string part)
    {
        return Loc.GetString($"technovoid-strain-{Key}-{part}");
    }
}
