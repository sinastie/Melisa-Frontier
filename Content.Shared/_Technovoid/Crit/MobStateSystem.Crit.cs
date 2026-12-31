using Content.Shared._Technovoid.Crit;
using Content.Shared.Emoting;
using Content.Shared.Hands;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory.Events;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Pointing;
using Content.Shared.Speech;

namespace Content.Shared.Mobs.Systems;

public partial class MobStateSystem
{
    public bool CanStruggle(EntityUid uid, MobStateComponent? state = null)
    {
        return IsCritical(uid, state) && TryComp(uid, out TechnovoidCritComponent? crit) && !crit.Fainted;
    }

    private static bool IsStruggle(CancellableEntityEventArgs args)
    {
        return args is ChangeDirectionAttemptEvent
            or UpdateCanMoveEvent
            or UseAttemptEvent
            or PickupAttemptEvent
            or DropAttemptEvent
            or IsEquippingAttemptEvent
            or IsUnequippingAttemptEvent
            or SpeakAttemptEvent
            or EmoteAttemptEvent
            or PointAttemptEvent;
    }
}
