using Robust.Shared.Prototypes;

namespace Content.Server._Technovoid.NPC.Combat;

[RegisterComponent]
public sealed partial class TechnovoidOutfitComponent : Component
{
    [DataField]
    public Dictionary<string, List<EntProtoId>> Slots = new();

    [DataField]
    public Dictionary<string, float> Chances = new();

    [DataField]
    public HashSet<string> Costume = new();
}
