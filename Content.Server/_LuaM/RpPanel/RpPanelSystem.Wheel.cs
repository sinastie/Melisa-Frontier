using Content.Server.Carrying;
using Content.Shared._LuaM.RpPanel;
using Content.Shared.Interaction;
using Content.Shared.Players.RateLimiting;

namespace Content.Server._LuaM.RpPanel;

public sealed partial class RpPanelSystem
{
    [Dependency] private CarryingSystem _carrying = default!;
    [Dependency] private SharedPlayerRateLimitManager _rateLimit = default!;

    private void InitializeWheel()
    {
        SubscribeNetworkEvent<RpWheelRequestEvent>(OnWheelRequest);
        SubscribeLocalEvent<RpPanelOwnerComponent, RpWheelCarryMessage>(OnWheelCarry);
    }

    private void OnWheelRequest(RpWheelRequestEvent args, EntitySessionEventArgs session)
    {
        if (session.SenderSession.AttachedEntity is not { } user ||
            !TryComp<RpPanelOwnerComponent>(user, out var panel) ||
            !TryGetEntity(args.Target, out var target) ||
            _rateLimit.CountAction(session.SenderSession, SharedInteractionSystem.RateLimitKey) != RateLimitStatus.Allowed)
            return;

        if (IsValidUi(user, target.Value))
            OpenPanel((user, panel), target.Value, RpPanelKey.Wheel);
        else
            _interaction.UserInteraction(user, Transform(target.Value).Coordinates, target, altInteract: true);
    }

    private void OnWheelCarry(Entity<RpPanelOwnerComponent> entity, ref RpWheelCarryMessage args)
    {
        if (TryGetTarget(entity, args.Actor, out var target) && !_carrying.TryStartCarry(args.Actor, target.Value))
            Popup(args.Actor, "rp-wheel-carry-fail");
    }
}
