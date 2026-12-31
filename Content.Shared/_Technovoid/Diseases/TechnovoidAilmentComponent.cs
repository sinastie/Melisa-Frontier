using Robust.Shared.GameStates;

namespace Content.Shared._Technovoid.Diseases;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class TechnovoidAilmentComponent : Component
{
    public override bool SendOnlyToOwner => true;

    [DataField, AutoNetworkedField]
    public float Speed = 1f;

    [DataField, AutoNetworkedField]
    public Dictionary<DiseaseVision, float> Visions = new();
}
