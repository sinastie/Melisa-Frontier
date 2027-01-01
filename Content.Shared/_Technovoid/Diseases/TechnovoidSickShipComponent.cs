using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Technovoid.Diseases;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class TechnovoidSickShipComponent : Component
{
    public const int ForceSteps = 20;

    [DataField, AutoNetworkedField]
    public ProtoId<TechnovoidStrainPrototype> Strain = "TechnovoidStrainRust";

    [DataField, AutoNetworkedField]
    public byte Force;

    [DataField, AutoNetworkedField]
    public bool Taken;

    [DataField, AutoNetworkedField]
    public int Drain;

    [DataField, AutoNetworkedField]
    public List<Vector2i> Spots = new();
}
