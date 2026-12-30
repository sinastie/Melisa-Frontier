using Content.Shared.Chemistry.Reagent;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._LuaM.Gore;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, UnsavedComponent]
public sealed partial class LuaMBleedingComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public float Amount;

    [ViewVariables, AutoNetworkedField]
    public ProtoId<ReagentPrototype> Reagent = "Blood";
}
