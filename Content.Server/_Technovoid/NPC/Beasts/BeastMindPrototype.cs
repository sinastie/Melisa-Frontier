using Content.Server.NPC.HTN;
using Robust.Shared.Prototypes;

namespace Content.Server._Technovoid.NPC.Beasts;

[Prototype]
public sealed partial class BeastMindPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public List<ProtoId<HTNCompoundPrototype>> Tasks = new();

    [DataField]
    public List<EntProtoId> Kinds = new();

    [DataField]
    public int Priority;

    [DataField]
    public bool Enabled = true;

    [DataField]
    public bool Ruthless;

    [DataField]
    public bool Stalks = true;

    [DataField]
    public float Sight = 12f;

    [DataField]
    public float Near = 5f;

    [DataField]
    public float Ring = 3f;

    [DataField]
    public float Pack = 10f;

    [DataField]
    public int Attackers = 2;

    [DataField]
    public int Bites = 3;

    [DataField]
    public float Pounce;

    [DataField]
    public float FleeAt;

    [DataField]
    public TimeSpan FleeTime = TimeSpan.FromSeconds(7);

    [DataField]
    public TimeSpan Memory = TimeSpan.FromSeconds(12);
}
