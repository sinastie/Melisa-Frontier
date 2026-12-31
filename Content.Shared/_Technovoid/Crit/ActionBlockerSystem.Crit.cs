using Content.Shared._Technovoid.Crit;
using Content.Shared.Bed.Sleep;
using Content.Shared.Item;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;

namespace Content.Shared.ActionBlocker;

public sealed partial class ActionBlockerSystem
{
    private bool CanStruggle(EntityUid user, EntityUid? target)
    {
        return TryComp(user, out TechnovoidCritComponent? crit)
            && !crit.Fainted
            && TryComp(user, out MobStateComponent? state)
            && state.CurrentState == MobState.Critical
            && !HasComp<SleepingComponent>(user)
            && (target == null || target == user || HasComp<ItemComponent>(target));
    }
}
