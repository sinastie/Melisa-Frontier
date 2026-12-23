using Content.Shared.Interaction;

namespace Content.Server.Carrying;

public sealed partial class CarryingSystem
{
    [Dependency] private SharedInteractionSystem _interaction = default!;

    public bool TryStartCarry(EntityUid user, EntityUid target)
    {
        if (user == target ||
            !TryComp<CarriableComponent>(target, out var carriable) ||
            HasComp<CarryingComponent>(user) ||
            !_mobStateSystem.IsAlive(user) ||
            !_actionBlockerSystem.CanInteract(user, target) ||
            !_interaction.InRangeAndAccessible(user, target) ||
            !CanCarry(user, target, carriable))
            return false;

        StartCarryDoAfter(user, target, carriable);
        return true;
    }
}
