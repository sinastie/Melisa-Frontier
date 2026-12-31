using System.Numerics;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Breach;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class TechnovoidBreachComponent : Component
{
    [DataField, AutoNetworkedField]
    public List<BreachHole> Holes = new();

    [DataField, AutoNetworkedField]
    public bool Open;

    [ViewVariables, AutoNetworkedField]
    public Vector2 Flow;

    [ViewVariables]
    public ulong Solid = ulong.MaxValue;

    [ViewVariables]
    public int Cuts;
}

[RegisterComponent]
public sealed partial class TechnovoidBreachableComponent : Component;

[RegisterComponent]
public sealed partial class TechnovoidBreakableGlassComponent : Component;

[Serializable, NetSerializable]
public sealed partial class BreachPatchDoAfterEvent : SimpleDoAfterEvent;
