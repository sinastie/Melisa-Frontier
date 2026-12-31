using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Diseases;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class TechnovoidDiseaseCloudComponent : Component
{
    [DataField, AutoNetworkedField]
    public Color Tint = Color.White;

    [DataField, AutoNetworkedField]
    public float Range = 3f;
}

[Serializable, NetSerializable]
public sealed partial class DiseaseSwabDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class DiseaseJabDoAfterEvent : SimpleDoAfterEvent;
