using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Hands.Systems;
using Content.Server.Popups;
using Content.Shared._Technovoid.Medical.Limbs;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;

namespace Content.Server._Technovoid.Medical.Limbs;

public sealed partial class LimbTourniquetSystem : EntitySystem
{
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private LimbBleedingSystem _limbs = default!;
    [Dependency] private LimbTourniquetSlowSystem _slow = default!;
    [Dependency] private MobStateSystem _states = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;

    private const string ContainerId = "limb-tourniquets";

    private readonly List<(EntityUid Uid, TargetBodyPart Limb, WornTourniquet Worn)> _hurting = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<LimbTourniquetComponent, UseInHandEvent>(OnUse);
        SubscribeLocalEvent<LimbTourniquetComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<LimbTourniquetComponent, LimbTourniquetDoAfterEvent>(OnApplied);
        SubscribeLocalEvent<LimbBleedingComponent, LimbTourniquetRemoveDoAfterEvent>(OnTakenOff);
        SubscribeLocalEvent<LimbBleedingComponent, GetVerbsEvent<InteractionVerb>>(OnGetVerbs);
        SubscribeLocalEvent<LimbBleedingComponent, EntRemovedFromContainerMessage>(OnItemRemoved);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var elapsed = TimeSpan.FromSeconds(frameTime);
        var query = EntityQueryEnumerator<LimbBleedingComponent>();
        while (query.MoveNext(out var uid, out var limbs))
        {
            foreach (var (limb, worn) in limbs.Tourniquets)
            {
                worn.Time += elapsed;
                if (worn.Time >= worn.NextPain)
                    _hurting.Add((uid, limb, worn));
            }
        }

        foreach (var (uid, limb, worn) in _hurting)
        {
            Hurt(uid, limb, worn);
        }

        _hurting.Clear();
    }

    private void OnUse(Entity<LimbTourniquetComponent> ent, ref UseInHandEvent args)
    {
        if (!args.Handled)
            args.Handled = TryStart(ent, args.User, args.User);
    }

    private void OnAfterInteract(Entity<LimbTourniquetComponent> ent, ref AfterInteractEvent args)
    {
        if (!args.Handled && args.CanReach && args.Target is { } target)
            args.Handled = TryStart(ent, args.User, target);
    }

    private bool TryStart(Entity<LimbTourniquetComponent> ent, EntityUid user, EntityUid target)
    {
        if (!HasComp<BloodstreamComponent>(target) || !HasComp<TargetingComponent>(target))
            return false;

        if (!TryComp<TargetingComponent>(user, out var targeting) || LimbBleedingSystem.GetLimb(targeting.Target) is not { } limb)
        {
            _popup.PopupEntity(Loc.GetString("limb-tourniquet-wrong-part"), target, user, PopupType.MediumCaution);
            return true;
        }

        if (GetRefusal(target, limb) is { } refusal)
        {
            _popup.PopupEntity(refusal, target, user, PopupType.MediumCaution);
            return true;
        }

        if (user != target)
        {
            _popup.PopupEntity(Loc.GetString("limb-tourniquet-start", ("user", Identity.Entity(user, EntityManager)), ("part", _limbs.GetName(target, limb))),
                target,
                target,
                PopupType.Medium);
        }

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, user == target ? ent.Comp.SelfDelay : ent.Comp.Delay, new LimbTourniquetDoAfterEvent(limb), ent, target, ent)
        {
            NeedHand = true,
            BreakOnMove = true,
            BreakOnWeightlessMove = false,
        });
        return true;
    }

    private string? GetRefusal(EntityUid target, TargetBodyPart limb)
    {
        TryComp<LimbBleedingComponent>(target, out var limbs);
        if (limbs != null && limbs.Tourniquets.ContainsKey(limb))
            return Loc.GetString("limb-tourniquet-already", ("part", _limbs.GetName(target, limb)));

        return _limbs.HasPart(target, limb) || limbs != null && _limbs.HasWound(limbs, limb)
            ? null
            : Loc.GetString("limb-tourniquet-nothing");
    }

    private void OnApplied(Entity<LimbTourniquetComponent> ent, ref LimbTourniquetDoAfterEvent args)
    {
        if (args.Handled
            || args.Cancelled
            || args.Target is not { } target
            || !TryComp<BloodstreamComponent>(target, out var blood)
            || GetRefusal(target, args.Limb) != null)
        {
            return;
        }

        args.Handled = true;
        var limbs = _limbs.EnsureLimbs((target, blood));
        if (!_hands.TryDropIntoContainer(args.User, ent, _containers.EnsureContainer<Container>(target, ContainerId)))
            return;

        limbs.Tourniquets[args.Limb] = new WornTourniquet(ent, ent.Comp.PainDelay);
        _limbs.Refresh((target, limbs));
        UpdateSpeed((target, limbs));
        _audio.PlayPvs(ent.Comp.Sound, target);
        _popup.PopupEntity(Loc.GetString("limb-tourniquet-applied", ("part", _limbs.GetName(target, args.Limb))), target, args.User);
    }

    private void OnGetVerbs(Entity<LimbBleedingComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null)
            return;

        var user = args.User;
        foreach (var (limb, worn) in ent.Comp.Tourniquets)
        {
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString("limb-tourniquet-remove", ("part", _limbs.GetName(ent, limb))),
                Act = () => StartRemoval(ent, user, limb, worn),
            });
        }
    }

    private void StartRemoval(EntityUid target, EntityUid user, TargetBodyPart limb, WornTourniquet worn)
    {
        if (!TryComp<LimbTourniquetComponent>(worn.Item, out var item))
            return;

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, item.RemoveDelay, new LimbTourniquetRemoveDoAfterEvent(limb), target, target)
        {
            NeedHand = true,
            BreakOnMove = true,
            BreakOnWeightlessMove = false,
        });
    }

    private void OnTakenOff(Entity<LimbBleedingComponent> ent, ref LimbTourniquetRemoveDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || !ent.Comp.Tourniquets.TryGetValue(args.Limb, out var worn))
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("limb-tourniquet-removed", ("part", _limbs.GetName(ent, args.Limb))), ent, args.User);
        _containers.TryRemoveFromContainer(worn.Item, true);
        _hands.PickupOrDrop(args.User, worn.Item);
    }

    private void OnItemRemoved(Entity<LimbBleedingComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID != ContainerId || TerminatingOrDeleted(ent))
            return;

        foreach (var (limb, worn) in ent.Comp.Tourniquets)
        {
            if (worn.Item != args.Entity)
                continue;

            ent.Comp.Tourniquets.Remove(limb);
            if (_limbs.Release(ent, limb))
                _popup.PopupEntity(Loc.GetString("limb-tourniquet-flows", ("part", _limbs.GetName(ent, limb))), ent, ent, PopupType.MediumCaution);

            UpdateSpeed(ent);
            return;
        }
    }

    private void UpdateSpeed(Entity<LimbBleedingComponent> ent)
    {
        var speed = 1f;
        foreach (var (limb, worn) in ent.Comp.Tourniquets)
        {
            if (limb is TargetBodyPart.LeftLeg or TargetBodyPart.RightLeg
                && _limbs.HasPart(ent, limb)
                && TryComp<LimbTourniquetComponent>(worn.Item, out var item))
            {
                speed *= item.LegSpeed;
            }
        }

        _slow.SetSpeed(ent, speed);
    }

    private void Hurt(EntityUid uid, TargetBodyPart limb, WornTourniquet worn)
    {
        if (!TryComp<LimbTourniquetComponent>(worn.Item, out var item))
            return;

        worn.NextPain = worn.Time + item.PainInterval;
        if (_states.IsDead(uid))
            return;

        var part = _limbs.HasPart(uid, limb) ? limb : TargetBodyPart.Torso;
        _popup.PopupEntity(Loc.GetString("limb-tourniquet-pain", ("part", _limbs.GetName(uid, limb))), uid, uid, PopupType.MediumCaution);
        _bloodstream.WithoutBleeding(uid, () => _damage.TryChangeDamage(uid, item.PainDamage, true, false, canSever: false, targetPart: part));
    }
}
