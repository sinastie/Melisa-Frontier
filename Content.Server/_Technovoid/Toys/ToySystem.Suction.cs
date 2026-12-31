using System.Numerics;
using Content.Shared._Technovoid.Toys;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Physics;
using Content.Shared.Verbs;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;

namespace Content.Server._Technovoid.Toys;

public sealed partial class ToySystem
{
    private const float WallStep = 0.7f;

    private void InitializeSuction()
    {
        SubscribeLocalEvent<TechnovoidToySuctionComponent, AfterInteractEvent>(OnStick);
        SubscribeLocalEvent<TechnovoidToySuctionComponent, InteractHandEvent>(OnStuckHand, before: [typeof(SharedItemSystem)]);
        SubscribeLocalEvent<TechnovoidToySuctionComponent, GetVerbsEvent<AlternativeVerb>>(OnStuckVerbs);
    }

    private bool IsStuck(EntityUid toy)
    {
        return TryComp(toy, out TechnovoidToySuctionComponent? suction) && suction.Stuck;
    }

    private void OnStick(Entity<TechnovoidToySuctionComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled
            || !args.CanReach
            || GetSpot(args.User, args.Target, args.ClickLocation) is not { } spot
            || _transform.GetGrid(spot) == null
            || !_hands.TryDrop(args.User, ent.Owner, spot, doDropInteraction: false))
        {
            return;
        }

        args.Handled = true;
        ent.Comp.Stuck = true;
        _physics.SetBodyType(ent, BodyType.Static);
        _audio.PlayPvs(ent.Comp.Sound, ent);
        Say("toy-suction-set", args.User, args.User);
    }

    private EntityCoordinates? GetSpot(EntityUid user, EntityUid? target, EntityCoordinates click)
    {
        if (target is not { } wall)
            return click;

        if (!Transform(wall).Anchored
            || !TryComp(wall, out PhysicsComponent? body)
            || (body.CollisionLayer & (int) CollisionGroup.Impassable) == 0)
        {
            return null;
        }

        var spot = _transform.GetMoverCoordinates(wall);
        var away = _transform.WithEntityId(Transform(user).Coordinates, spot.EntityId).Position - spot.Position;
        return away == Vector2.Zero ? null : spot.Offset(Angle.FromWorldVec(away).GetCardinalDir().ToVec() * WallStep);
    }

    private void OnStuckHand(Entity<TechnovoidToySuctionComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || !ent.Comp.Stuck || !TryComp(ent, out TechnovoidToyComponent? toy))
            return;

        args.Handled = true;
        Start((ent.Owner, toy), args.User, args.User);
    }

    private void OnStuckVerbs(Entity<TechnovoidToySuctionComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!ent.Comp.Stuck || !args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("toy-suction-free"),
            Priority = 5,
            Act = () => Unstick(ent, user),
        });
    }

    private void Unstick(Entity<TechnovoidToySuctionComponent> ent, EntityUid user)
    {
        if (!ent.Comp.Stuck)
            return;

        ent.Comp.Stuck = false;
        _physics.SetBodyType(ent, BodyType.Dynamic);
        _audio.PlayPvs(ent.Comp.Sound, ent);
        _hands.PickupOrDrop(user, ent);
    }
}
