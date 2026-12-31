using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._Technovoid.AdminArrival;

[Prototype]
public sealed partial class AdminArrivalPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public AdminArrivalLook Look;

    [DataField(required: true)]
    public SpriteSpecifier Icon = default!;

    [DataField]
    public int Order;

    [DataField(required: true)]
    public float Reveal;

    [DataField(required: true)]
    public float Life;

    [DataField]
    public Color Light = Color.White;

    [DataField]
    public float LightEnergy = 3f;

    [DataField]
    public float Hit;

    [DataField]
    public float Shake;

    [DataField]
    public List<AdminArrivalCue> Cues = new();

    [DataField]
    public List<AdminArrivalCue> LeaveCues = new();
}

[DataDefinition]
public sealed partial class AdminArrivalCue
{
    [DataField]
    public float At;

    [DataField(required: true)]
    public SoundSpecifier Sound = default!;
}

[Serializable, NetSerializable]
public enum AdminArrivalLook : byte
{
    Storm,
    Rift,
    Hologram,
    Pod,
    Phoenix,
    Petals,
    Stars,
    Shadow,
    Frost,
    Singularity,
    Butterflies,
}
