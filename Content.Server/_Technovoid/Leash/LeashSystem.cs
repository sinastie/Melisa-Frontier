using System.Numerics;
using Content.Server.DoAfter;
using Content.Server.Popups;
using Content.Shared._Technovoid.Leash;
using Content.Shared.Clothing;
using Content.Shared.DoAfter;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Physics;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics.Joints;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.Leash;

public sealed partial class LeashSystem : EntitySystem
{
    [Dependency] private DoAfterSystem _doAfter = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedJointSystem _joints = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ThrowingSystem _throwing = default!;

    private const float TugStop = 1f;
    private const float WallStep = 0.7f;
    private static readonly TimeSpan WatchGap = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan Grace = TimeSpan.FromSeconds(1);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidLeashComponent, AfterInteractEvent>(OnInteract);
        SubscribeLocalEvent<TechnovoidLeashComponent, LeashClipDoAfterEvent>(OnClip);
        SubscribeLocalEvent<TechnovoidLeashComponent, UseInHandEvent>(OnUse);
        SubscribeLocalEvent<TechnovoidLeashComponent, LeashTieDoAfterEvent>(OnTie);
        SubscribeLocalEvent<TechnovoidLeashComponent, GetVerbsEvent<AlternativeVerb>>(OnLeashVerbs);
        SubscribeLocalEvent<TechnovoidLeashComponent, GotEquippedHandEvent>(OnPicked);
        SubscribeLocalEvent<TechnovoidLeashComponent, GotUnequippedHandEvent>(OnDropped);
        SubscribeLocalEvent<TechnovoidLeashComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<TechnovoidLeashedComponent, GetVerbsEvent<AlternativeVerb>>(OnVerbs);
        SubscribeLocalEvent<TechnovoidLeashedComponent, LeashFreeDoAfterEvent>(OnFree);
        SubscribeLocalEvent<TechnovoidCollarComponent, ClothingGotUnequippedEvent>(OnCollarOff);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<TechnovoidLeashComponent>();
        while (query.MoveNext(out var uid, out var leash))
        {
            if (leash.Wearer is not { } wearer || _timing.CurTime < leash.Watch)
                continue;

            leash.Watch = _timing.CurTime + WatchGap;
            if (!IsHolding((uid, leash), wearer))
                Release((uid, leash));
        }
    }

    private bool IsHolding(Entity<TechnovoidLeashComponent> leash, EntityUid wearer)
    {
        var holder = leash.Comp.Holder;
        return !TerminatingOrDeleted(wearer)
            && !TerminatingOrDeleted(holder)
            && !_containers.IsEntityInContainer(wearer)
            && !_containers.IsEntityInContainer(holder)
            && IsAttached(leash, holder)
            && _transform.InRange(wearer, holder, GetLength(leash) + leash.Comp.Slack)
            && TryComp(wearer, out JointComponent? joints)
            && joints.GetJoints.ContainsKey(GetJointId(leash));
    }

    private bool IsAttached(Entity<TechnovoidLeashComponent> leash, EntityUid holder)
    {
        return _hands.IsHolding(holder, leash.Owner)
            || !_containers.IsEntityInContainer(leash) && _transform.InRange(leash.Owner, holder, leash.Comp.TiedReach);
    }

    private static string GetJointId(EntityUid leash)
    {
        return $"technovoid_leash_{leash.Id}";
    }

    private static float GetLength(TechnovoidLeashComponent leash)
    {
        return leash.Lengths[leash.Chosen % leash.Lengths.Count];
    }

    private bool HasCollar(EntityUid wearer)
    {
        var slots = _inventory.GetSlotEnumerator(wearer, SlotFlags.NECK);
        while (slots.NextItem(out var item))
        {
            if (HasComp<TechnovoidCollarComponent>(item))
                return true;
        }

        return false;
    }

    private void Release(Entity<TechnovoidLeashComponent> ent)
    {
        if (ent.Comp.Wearer is not { } wearer)
            return;

        ent.Comp.Wearer = null;
        _joints.RemoveJoint(wearer, GetJointId(ent));
        if (!TerminatingOrDeleted(wearer))
            RemComp<TechnovoidLeashedComponent>(wearer);
        if (TerminatingOrDeleted(ent))
            return;

        RemComp<TechnovoidLeashLineComponent>(ent);
        _audio.PlayPvs(ent.Comp.Sound, ent);
    }

    private void OnInteract(Entity<TechnovoidLeashComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || target == args.User)
            return;

        if (ent.Comp.Wearer == target)
        {
            args.Handled = true;
            Release(ent);
            return;
        }

        if (ent.Comp.Wearer != null && Transform(target).Anchored && HasComp<PhysicsComponent>(target))
        {
            args.Handled = _doAfter.TryStartDoAfter(
                new DoAfterArgs(EntityManager, args.User, ent.Comp.TieTime, new LeashTieDoAfterEvent(), ent, target, ent)
                {
                    NeedHand = true,
                    BreakOnMove = true,
                    BreakOnDamage = true,
                });
            return;
        }

        if (!HasComp<InventoryComponent>(target))
            return;

        args.Handled = true;
        if (!HasCollar(target))
        {
            _popup.PopupEntity(Loc.GetString("leash-no-collar"), target, args.User);
            return;
        }

        if (ent.Comp.Wearer != null || HasComp<TechnovoidLeashedComponent>(target))
        {
            _popup.PopupEntity(Loc.GetString("leash-busy"), target, args.User);
            return;
        }

        var started = _doAfter.TryStartDoAfter(
            new DoAfterArgs(EntityManager, args.User, ent.Comp.ClipTime, new LeashClipDoAfterEvent(), ent, target, ent)
            {
                NeedHand = true,
                BreakOnMove = true,
                BreakOnDamage = true,
            });
        if (started)
            _popup.PopupEntity(Loc.GetString("leash-clip", ("user", Identity.Entity(args.User, EntityManager))), target, target);
    }

    private void OnClip(Entity<TechnovoidLeashComponent> ent, ref LeashClipDoAfterEvent args)
    {
        if (args.Handled
            || args.Cancelled
            || args.Target is not { } target
            || ent.Comp.Wearer != null
            || HasComp<TechnovoidLeashedComponent>(target)
            || !HasCollar(target)
            || !_hands.IsHolding(args.User, ent.Owner))
        {
            return;
        }

        args.Handled = true;
        ent.Comp.Wearer = target;
        EnsureComp<TechnovoidLeashedComponent>(target).Leash = ent;
        Fasten(ent, target, args.User);

        var line = EnsureComp<TechnovoidLeashLineComponent>(ent);
        line.Line = ent.Comp.Line;
        line.Target = GetNetEntity(target);
        line.Length = GetLength(ent);
        Dirty(ent, line);
        _audio.PlayPvs(ent.Comp.Sound, target);
    }

    private void Fasten(Entity<TechnovoidLeashComponent> ent, EntityUid wearer, EntityUid holder)
    {
        ent.Comp.Holder = holder;
        ent.Comp.Watch = _timing.CurTime + Grace;
        _joints.RemoveJoint(wearer, GetJointId(ent));

        var joint = _joints.CreateDistanceJoint(wearer, holder, id: GetJointId(ent));
        joint.CollideConnected = true;
        joint.MinLength = 0f;
        joint.MaxLength = GetLength(ent);
        joint.Stiffness = 0f;
    }

    private void OnTie(Entity<TechnovoidLeashComponent> ent, ref LeashTieDoAfterEvent args)
    {
        if (args.Handled
            || args.Cancelled
            || args.Target is not { } post
            || ent.Comp.Wearer is not { } wearer
            || !Transform(post).Anchored
            || !_hands.IsHolding(args.User, ent.Owner))
        {
            return;
        }

        args.Handled = true;
        if (!_transform.InRange(wearer, post, GetLength(ent) + ent.Comp.Slack))
        {
            _popup.PopupEntity(Loc.GetString("leash-too-far"), post, args.User);
            return;
        }

        Fasten(ent, wearer, post);
        if (!_hands.TryDrop(args.User, ent.Owner, GetSpot(post, args.User), checkActionBlocker: false, doDropInteraction: false))
        {
            Fasten(ent, wearer, args.User);
            return;
        }

        _audio.PlayPvs(ent.Comp.Sound, ent);
        _popup.PopupEntity(Loc.GetString("leash-tied", ("post", post)), wearer, wearer);
    }

    private EntityCoordinates GetSpot(EntityUid post, EntityUid user)
    {
        var spot = _transform.GetMoverCoordinates(post);
        if (!TryComp(post, out PhysicsComponent? body) || (body.CollisionLayer & (int) CollisionGroup.Impassable) == 0)
            return spot;

        var away = _transform.WithEntityId(Transform(user).Coordinates, spot.EntityId).Position - spot.Position;
        return away == Vector2.Zero ? spot : spot.Offset(Angle.FromWorldVec(away).GetCardinalDir().ToVec() * WallStep);
    }

    private void OnPicked(Entity<TechnovoidLeashComponent> ent, ref GotEquippedHandEvent args)
    {
        if (ent.Comp.Wearer is not { } wearer || ent.Comp.Holder == args.User)
            return;

        if (wearer == args.User)
            Release(ent);
        else
            Fasten(ent, wearer, args.User);
    }

    private void OnLeashVerbs(Entity<TechnovoidLeashComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (args.CanInteract)
            AddTug(ent, args);
    }

    private void AddTug(Entity<TechnovoidLeashComponent> ent, GetVerbsEvent<AlternativeVerb> args)
    {
        if (ent.Comp.Wearer == null || !_hands.IsHolding(args.User, ent.Owner))
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("leash-tug"),
            Priority = 5,
            Act = () => Tug(ent, user),
        });
    }

    private void Tug(Entity<TechnovoidLeashComponent> ent, EntityUid user)
    {
        if (ent.Comp.Wearer is not { } wearer || ent.Comp.Holder != user || _timing.CurTime < ent.Comp.NextTug)
            return;

        var pull = _transform.GetWorldPosition(user) - _transform.GetWorldPosition(wearer);
        var distance = pull.Length();
        if (distance <= TugStop)
            return;

        ent.Comp.NextTug = _timing.CurTime + ent.Comp.TugGap;
        _throwing.TryThrow(
            wearer,
            pull * ((distance - TugStop) / distance),
            ent.Comp.TugSpeed,
            user,
            pushbackRatio: 0f,
            recoil: false,
            animated: false,
            playSound: false,
            doSpin: false);
        _audio.PlayPvs(ent.Comp.Sound, wearer);
        _popup.PopupEntity(Loc.GetString("leash-tugged", ("user", Identity.Entity(user, EntityManager))), wearer, wearer);
    }

    private void OnUse(Entity<TechnovoidLeashComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        ent.Comp.Chosen = (ent.Comp.Chosen + 1) % ent.Comp.Lengths.Count;
        if (ent.Comp.Wearer is { } wearer
            && TryComp(wearer, out JointComponent? joints)
            && joints.GetJoints.TryGetValue(GetJointId(ent), out var joint)
            && joint is DistanceJoint distance)
        {
            distance.MaxLength = GetLength(ent);
        }

        if (TryComp(ent, out TechnovoidLeashLineComponent? line))
        {
            line.Length = GetLength(ent);
            Dirty(ent, line);
        }

        _popup.PopupEntity(Loc.GetString("leash-length", ("length", GetLength(ent))), args.User, args.User);
    }

    private void OnDropped(Entity<TechnovoidLeashComponent> ent, ref GotUnequippedHandEvent args)
    {
        if (ent.Comp.Holder == args.User)
            Release(ent);
    }

    private void OnShutdown(Entity<TechnovoidLeashComponent> ent, ref ComponentShutdown args)
    {
        Release(ent);
    }

    private void OnVerbs(Entity<TechnovoidLeashedComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !TryComp(ent.Comp.Leash, out TechnovoidLeashComponent? leash))
            return;

        AddTug((ent.Comp.Leash, leash), args);
        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("leash-free"),
            Priority = 4,
            Act = () => _doAfter.TryStartDoAfter(
                new DoAfterArgs(EntityManager, user, leash.FreeTime, new LeashFreeDoAfterEvent(), ent, ent)
                {
                    NeedHand = true,
                }),
        });
    }

    private void OnFree(Entity<TechnovoidLeashedComponent> ent, ref LeashFreeDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || !TryComp(ent.Comp.Leash, out TechnovoidLeashComponent? leash))
            return;

        args.Handled = true;
        Release((ent.Comp.Leash, leash));
    }

    private void OnCollarOff(Entity<TechnovoidCollarComponent> ent, ref ClothingGotUnequippedEvent args)
    {
        if (TryComp(args.Wearer, out TechnovoidLeashedComponent? leashed)
            && TryComp(leashed.Leash, out TechnovoidLeashComponent? leash)
            && !HasCollar(args.Wearer))
        {
            Release((leashed.Leash, leash));
        }
    }
}
