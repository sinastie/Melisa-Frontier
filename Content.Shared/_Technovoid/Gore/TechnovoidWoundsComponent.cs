using Content.Shared.Chemistry.Reagent;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Technovoid.Gore;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true), UnsavedComponent]
public sealed partial class TechnovoidWoundsComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public List<WoundMark> Marks = new();

    [ViewVariables, AutoNetworkedField]
    public ProtoId<ReagentPrototype> Blood = "Blood";

    [ViewVariables, AutoNetworkedField]
    public TimeSpan Torn;
}
