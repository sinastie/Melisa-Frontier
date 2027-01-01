using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Diseases;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class TechnovoidBlightComponent : Component
{
    public const int GrowthSteps = 10;
    public const int AgeSteps = 8;
    public const int DrySteps = 8;

    [DataField, AutoNetworkedField]
    public ProtoId<TechnovoidStrainPrototype> Strain = "TechnovoidStrainRust";

    [DataField, AutoNetworkedField]
    public byte Growth = 1;

    [DataField, AutoNetworkedField]
    public byte Age;

    [DataField, AutoNetworkedField]
    public byte Strands = 1;

    [DataField, AutoNetworkedField]
    public Vector2i Parent;

    [DataField, AutoNetworkedField]
    public bool Wall;

    [DataField, AutoNetworkedField]
    public bool Origin;

    [DataField, AutoNetworkedField]
    public bool Burning;

    [DataField, AutoNetworkedField]
    public byte Dry;

    [DataField, AutoNetworkedField]
    public byte Surface;

    [DataField, AutoNetworkedField]
    public bool Stale;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class TechnovoidSnaredDoorComponent : Component
{
    [DataField, AutoNetworkedField]
    public int Strands = 2;

    [DataField, AutoNetworkedField]
    public TimeSpan NextTug;
}

[Serializable, NetSerializable]
public sealed partial class BlightScrapeDoAfterEvent : SimpleDoAfterEvent;
