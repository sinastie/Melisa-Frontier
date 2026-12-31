using System.Linq;
using Content.Server._LuaM.RpPanel;
using Content.Server.Chat.Systems;
using Content.Server.DoAfter;
using Content.Server.Popups;
using Content.Shared._LuaM.RpPanel;
using Content.Shared._Technovoid.Toys;
using Content.Shared.ActionBlocker;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Jittering;
using Content.Shared.Players.RateLimiting;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.Toys;

public sealed partial class ToySystem : SharedToySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private DoAfterSystem _doAfter = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private RpPanelCatalogSystem _catalog = default!;
    [Dependency] private RpPanelSystem _panel = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedCuffableSystem _cuffs = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedJitteringSystem _jitter = default!;
    [Dependency] private SharedMeleeWeaponSystem _melee = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPlayerRateLimitManager _rateLimit = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const string CapsuleSlot = "technovoid_toy";
    private const string PantsSlot = "pants";
    private const string ModesCategory = "toy-modes";

    private static readonly TimeSpan CheckGap = TimeSpan.FromSeconds(0.25);

    private TimeSpan _nextCheck;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidToyComponent, AfterInteractEvent>(OnInteract);
        SubscribeLocalEvent<TechnovoidToyComponent, UseInHandEvent>(OnUse);
        SubscribeLocalEvent<TechnovoidToyComponent, GetVerbsEvent<UtilityVerb>>(OnTargetVerbs);
        SubscribeLocalEvent<TechnovoidToyComponent, GetVerbsEvent<Verb>>(OnModeVerbs);
        SubscribeLocalEvent<TechnovoidToyComponent, ToyAttachDoAfterEvent>(OnAttached);
        SubscribeLocalEvent<TechnovoidToyComponent, BeingEquippedAttemptEvent>(OnEquipAttempt);
        SubscribeLocalEvent<TechnovoidToyWearerComponent, GetVerbsEvent<Verb>>(OnWearerVerbs);
        InitializeVibro();
        InitializeSuction();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextCheck)
            return;

        _nextCheck = _timing.CurTime + CheckGap;
        UpdateAsks();
        UpdateCuffs();
        UpdateVibro();
    }

    public bool TryUse(EntityUid user, EntityUid target, string action, ToyStyle style)
    {
        if (!TryGetHeld(user, action, out var toy))
            return false;

        toy.Comp.Chosen = toy.Comp.Actions.IndexOf(action);
        Start(toy, user, target, style);
        return true;
    }

    protected override void UseCuffs(EntityUid cuffs, EntityUid user, EntityUid target)
    {
        if (TryComp(cuffs, out TechnovoidToyComponent? toy))
            Start((cuffs, toy), user, target);
    }

    private void UpdateAsks()
    {
        var query = EntityQueryEnumerator<TechnovoidToyAskComponent>();
        while (query.MoveNext(out var user, out var ask))
        {
            var ready = _panel.AllowsToy(user, ask.Target);
            if (!ready && _timing.CurTime < ask.Until && _panel.IsAskingToy(user, ask.Target))
                continue;

            RemCompDeferred<TechnovoidToyAskComponent>(user);
            if (ready
                && TryComp(ask.Toy, out TechnovoidToyComponent? toy)
                && _hands.IsHolding(user, ask.Toy)
                && _catalog.TryGetInteraction(GetAction(toy), out var action)
                && _interaction.InRangeAndAccessible(user, ask.Target, action.Range))
            {
                Apply((ask.Toy, toy), user, ask.Target, _panel.GetToyStyle(user) with { Private = ask.Private }, true);
            }
        }
    }

    private void UpdateCuffs()
    {
        var query = EntityQueryEnumerator<TechnovoidToyCuffsComponent>();
        while (query.MoveNext(out var uid, out var cuffs))
        {
            var wearer = Transform(uid).ParentUid;
            if (cuffs.By is not { } by
                || by == wearer
                || !TryComp(wearer, out CuffableComponent? cuffable)
                || !_cuffs.GetAllCuffs(cuffable).Contains(uid)
                || !TerminatingOrDeleted(by) && _panel.IsWilling(by, wearer))
            {
                continue;
            }

            cuffs.By = null;
            _cuffs.Uncuff(wearer, null, uid, cuffable);
        }
    }

    private void OnInteract(Entity<TechnovoidToyComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || args.Target is not { } target || !args.CanReach && !IsInReach(ent, args.User, target))
            return;

        if (TryComp(ent, out TechnovoidToyRemoteComponent? remote) && HasComp<TechnovoidVibratorComponent>(target))
        {
            args.Handled = true;
            Link((ent.Owner, remote), target, args.User);
            return;
        }

        if (!HasComp<RpPanelOwnerComponent>(target))
            return;

        args.Handled = true;
        Start(ent, args.User, target);
    }

    private void OnTargetVerbs(Entity<TechnovoidToyComponent> ent, ref GetVerbsEvent<UtilityVerb> args)
    {
        if (!args.CanAccess
            || !args.CanInteract
            || !HasComp<RpPanelOwnerComponent>(args.Target)
            || !_catalog.TryGetInteraction(GetAction(ent), out var action))
        {
            return;
        }

        var user = args.User;
        var target = args.Target;
        args.Verbs.Add(new UtilityVerb
        {
            Text = action.Name,
            Icon = action.Icon,
            Act = () => Start(ent, user, target),
        });
    }

    private static string GetAction(TechnovoidToyComponent toy)
    {
        return toy.Actions[toy.Chosen % toy.Actions.Count];
    }

    private bool IsInReach(TechnovoidToyComponent toy, EntityUid user, EntityUid target)
    {
        return _catalog.TryGetInteraction(GetAction(toy), out var action)
               && action.Range > SharedInteractionSystem.InteractionRange
               && _interaction.InRangeAndAccessible(user, target, action.Range);
    }

    private void Start(Entity<TechnovoidToyComponent> ent, EntityUid user, EntityUid target, ToyStyle? panelStyle = null)
    {
        if (!_hands.IsHolding(user, ent.Owner) && !IsStuck(ent) || !_catalog.TryGetInteraction(GetAction(ent), out var action))
            return;

        if (!_toggle.IsActivated(ent.Owner))
        {
            Say("toy-not-lit", user, user);
            return;
        }

        if (!action.IsFor(user == target))
        {
            Say("toy-only-self", user, user);
            return;
        }

        var style = panelStyle ?? _panel.GetToyStyle(user);
        if (_panel.AllowsToy(user, target))
        {
            Apply(ent, user, target, style, false);
            return;
        }

        if (!_panel.AskToy(user, target, action.ID, style))
            return;

        var ask = EnsureComp<TechnovoidToyAskComponent>(user);
        ask.Toy = ent;
        ask.Target = target;
        ask.Private = style.Private;
        ask.Until = _timing.CurTime + RpPanelOwnerComponent.ConsentAnswerTime;
    }

    private void Apply(Entity<TechnovoidToyComponent> ent, EntityUid user, EntityUid target, ToyStyle style, bool spoken)
    {
        if (TryLift(ent, user, target))
            return;

        if (GetRefusal(ent, user, target) is { } reason)
        {
            Say(reason, target, user);
            return;
        }

        if (!spoken && !_panel.RunToy(user, target, GetAction(ent), style))
            return;

        if (TryComp(ent, out TechnovoidVibratorComponent? vibro))
            vibro.Private = style.Private;

        if (!style.Private && user != target && TryComp(ent, out MeleeWeaponComponent? weapon))
            Lash((ent.Owner, weapon), user, target);

        switch (ent.Comp.Use)
        {
            case ToyUse.Hold:
                Hold(ent, user, target);
                break;
            case ToyUse.Attach:
                Attach(ent, user, target);
                break;
            case ToyUse.Equip:
                _inventory.TryEquip(user, target, ent, ent.Comp.Slot, checkDoafter: true);
                break;
            case ToyUse.Cuff when TryComp(ent, out TechnovoidToyCuffsComponent? cuffs):
                cuffs.By = user;
                if (_cuffs.TryCuffing(user, target, ent) && user != target)
                    Say("toy-cuffs-hint", target, target);

                break;
            case ToyUse.Remote when TryComp(ent, out TechnovoidToyRemoteComponent? remote):
                LinkWorn((ent.Owner, remote), target, user);
                break;
        }

        if (ent.Comp.Shiver > TimeSpan.Zero)
            _jitter.DoJitter(target, ent.Comp.Shiver, true, ShiverAmplitude, ShiverFrequency);

        if (ent.Comp.Emote is { } emote && !style.Private)
            _chat.TryEmoteWithoutChat(target, emote);

        if (ent.Comp.UserHeat > 0f && user != target)
            _panel.Thrill(user, ent.Comp.UserHeat, null, style.Private ? target : null);
    }

    private void Lash(Entity<MeleeWeaponComponent> weapon, EntityUid user, EntityUid target)
    {
        var turn = _transform.GetWorldRotation(user) - Transform(user).LocalRotation;
        var reach = (-turn).RotateVec(_transform.GetWorldPosition(target) - _transform.GetWorldPosition(user));
        _melee.DoLunge(user, weapon, Angle.Zero, reach, weapon.Comp.Animation, false);
    }

    private string? GetRefusal(Entity<TechnovoidToyComponent> ent, EntityUid user, EntityUid target)
    {
        switch (ent.Comp.Use)
        {
            case ToyUse.Attach:
                return GetCapsule(target) == null ? null : "toy-capsule-busy";
            case ToyUse.Cuff:
                return TryComp(target, out CuffableComponent? cuffable) && _cuffs.IsCuffed((target, cuffable)) ? "toy-cuffs-busy" : null;
            case ToyUse.Remote:
                return GetWorn(target).Count == 0 ? "toy-remote-nothing" : null;
            case ToyUse.Equip:
                if (_inventory.TryGetSlotEntity(target, ent.Comp.Slot, out _))
                    return "toy-slot-busy";

                return _inventory.CanEquip(user, target, ent, ent.Comp.Slot, out var reason) ? null : reason;
            default:
                return null;
        }
    }

    private void Attach(Entity<TechnovoidToyComponent> ent, EntityUid user, EntityUid target)
    {
        _doAfter.TryStartDoAfter(
            new DoAfterArgs(EntityManager, user, ent.Comp.AttachTime, new ToyAttachDoAfterEvent(), ent, target, ent)
            {
                NeedHand = true,
                BreakOnMove = true,
                BreakOnDamage = true,
            });
    }

    private void OnAttached(Entity<TechnovoidToyComponent> ent, ref ToyAttachDoAfterEvent args)
    {
        if (args.Handled
            || args.Cancelled
            || args.Target is not { } target
            || GetCapsule(target) != null
            || !_panel.AllowsToy(args.User, target)
            || !_hands.IsHolding(args.User, ent.Owner))
        {
            return;
        }

        args.Handled = true;
        if (!_containers.Insert(ent.Owner, _containers.EnsureContainer<ContainerSlot>(target, CapsuleSlot)))
            return;

        EnsureComp<TechnovoidToyWearerComponent>(target);
        Say("toy-capsule-worn", target, target);
        if (args.User != target)
            Say("toy-capsule-set", target, args.User);
    }

    private EntityUid? GetCapsule(EntityUid wearer)
    {
        return _containers.TryGetContainer(wearer, CapsuleSlot, out var container) && container.ContainedEntities.Count > 0
            ? container.ContainedEntities[0]
            : null;
    }

    private void OnWearerVerbs(Entity<TechnovoidToyWearerComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        var user = args.User;
        if (user != ent.Owner && (!args.CanAccess || !args.CanInteract || !_panel.IsWilling(user, ent))
            || GetCapsule(ent) is not { } capsule)
        {
            return;
        }

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("toy-capsule-take"),
            Priority = 5,
            Act = () => Detach(ent, capsule, user),
        });
    }

    private void Detach(EntityUid wearer, EntityUid capsule, EntityUid user)
    {
        if (GetCapsule(wearer) != capsule || !_containers.TryGetContainer(wearer, CapsuleSlot, out var container))
            return;

        _containers.Remove(capsule, container);
        _hands.PickupOrDrop(user, capsule);
        Say("toy-capsule-taken", wearer, wearer);
    }

    private void OnEquipAttempt(Entity<TechnovoidToyComponent> ent, ref BeingEquippedAttemptEvent args)
    {
        if (args.Cancelled
            || ent.Comp.Use != ToyUse.Equip
            || args.Slot != ent.Comp.Slot
            || args.Equipee == args.EquipTarget
            || _panel.AllowsToy(args.Equipee, args.EquipTarget))
        {
            return;
        }

        args.Reason = "toy-no-consent";
        args.Cancel();
    }

    private void Say(string locId, EntityUid at, EntityUid to)
    {
        _popup.PopupEntity(Loc.GetString(locId), at, to);
    }
}
