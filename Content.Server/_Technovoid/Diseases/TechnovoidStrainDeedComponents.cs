using Content.Server.Physics.Controllers;

namespace Content.Server._Technovoid.Diseases;

[RegisterComponent]
public sealed partial class TechnovoidPossessedHelmComponent : Component
{
    [ViewVariables]
    public ShuttleInput Input;
}

[RegisterComponent]
public sealed partial class TechnovoidTakenShuttleComponent : Component;

[RegisterComponent]
public sealed partial class TechnovoidChangelingComponent : Component;

[ByRefEvent]
public record struct TechnovoidPowerTallyEvent(float Battery = 0f, float Load = 0f, bool Rogue = false);
