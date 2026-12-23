using Content.Shared._LuaM.RpPanel;
using Content.Shared._White.Standing;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Climbing.Components;
using Content.Shared.Climbing.Events;
using Content.Shared.Climbing.Systems;

namespace Content.Server._LuaM.RpPanel;

public sealed partial class RpPanelSystem
{
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private ClimbSystem _climb = default!;
    [Dependency] private SharedLayingDownSystem _laying = default!;

    private static readonly TimeSpan SpotTime = TimeSpan.FromSeconds(6);

    private void InitializeSpots()
    {
        SubscribeLocalEvent<RpPanelOwnerComponent, StartClimbEvent>(OnStartClimb);
    }

    private void OnStartClimb(Entity<RpPanelOwnerComponent> entity, ref StartClimbEvent args)
    {
        if (entity.Comp.SpotAction is not { } action)
            return;

        entity.Comp.SpotAction = null;
        if (action.Spot == args.Climbable && action.Until > _timing.CurTime)
            ProcessInteraction(entity, entity, action.Interaction, action.Private, action.Dominance, action.Mood, action.Spot);
    }

    private bool TakeSpot(Entity<RpPanelOwnerComponent> user, RpState pose, RpSpotAction action)
    {
        user.Comp.SpotAction = null;
        if (!_interaction.InRangeUnobstructed(user.Owner, action.Spot))
        {
            Popup(user, "rp-panel-out-of-reach");
            return false;
        }

        var strap = CompOrNull<BuckleComponent>(user)?.BuckledTo;
        if (strap != null && strap != action.Spot && !_buckle.TryUnbuckle(user.Owner, user.Owner, popup: false))
            return Fail();

        var place = _states.GetSpotState(action.Spot);
        if (place is RpState.OnBed or RpState.Sitting)
            return strap == action.Spot || _buckle.TryBuckle(user, user, action.Spot, popup: false) || Fail();

        if (place != RpState.OnTable)
            return true;

        if (CompOrNull<ClimbingComponent>(user)?.IsClimbing == true)
        {
            if (pose.HasFlag(RpState.Lying))
                _laying.TryLieDown(user);

            return true;
        }

        user.Comp.SpotAction = action;
        if (_climb.TryClimb(user, user, action.Spot, out _))
            return false;

        user.Comp.SpotAction = null;
        return Fail();

        bool Fail()
        {
            Popup(user, "rp-wheel-spot-fail");
            return false;
        }
    }
}
