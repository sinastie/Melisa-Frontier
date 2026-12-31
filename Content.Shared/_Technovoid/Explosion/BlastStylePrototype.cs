using Content.Shared.Explosion;
using Robust.Shared.Prototypes;

namespace Content.Shared._Technovoid.Explosion;

[Prototype]
public sealed partial class BlastStylePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public List<ProtoId<ExplosionPrototype>> Explosions = new();

    [DataField(required: true)]
    public Color[] Palette = default!;

    [DataField]
    public Color SmokeDark = Color.FromHex("#100E0C");

    [DataField]
    public Color SmokeLight = Color.FromHex("#6C635A");

    [DataField]
    public Color DustColor = Color.FromHex("#A79C8C");

    [DataField]
    public Color HotColor = Color.FromHex("#FF6A1E");

    [DataField]
    public Color[] ChunkColors =
    [
        Color.FromHex("#6B7276"),
        Color.FromHex("#454C50"),
        Color.FromHex("#7D7468"),
        Color.FromHex("#33373A"),
        Color.FromHex("#5B4A3C"),
    ];

    [DataField]
    public float Size = 1f;

    [DataField]
    public float Speed = 1f;

    [DataField]
    public float Burn = 0.5f;

    [DataField]
    public float Tear = 1f;

    [DataField]
    public float Puff = 1f;

    [DataField]
    public float Spike = 0.7f;

    [DataField]
    public float Flash = 1.1f;

    [DataField]
    public float Pulse;

    [DataField]
    public float Arc;

    [DataField]
    public bool Frost;

    [DataField]
    public float Smoke = 0.9f;

    [DataField]
    public float SmokeLife = 2.6f;

    [DataField]
    public float Dust = 0.7f;

    [DataField]
    public float Sparks = 1f;

    [DataField]
    public float Chunks = 1f;

    [DataField]
    public int Trails = 5;

    [DataField]
    public float Wave = 1f;

    [DataField]
    public float Scorch = 0.9f;
}
