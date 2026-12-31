using Content.Server._LuaM.Mapping;
using Content.Server.Power.EntitySystems;
using Content.Server.RequiresGrid;
using Content.Shared._Mono.ShipGuns;
using Content.Shared.Ghost;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Popups;
using Content.Shared.Power.Components;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using Content.Server._Technovoid.Mapping;

namespace Content.Server._Technovoid.FireControl;

public sealed partial class AdminShipGunSystem : EntitySystem
{
    [Dependency] private BatterySystem _battery = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedItemSystem _items = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly ProtoId<ItemSizePrototype> GunSize = "Ginormous";
    private static readonly SpriteSpecifier TakeIcon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/pickup.svg.192dpi.png"));

    private readonly List<EntityUid> _released = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ShipGunClassComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<ShipGunClassComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<AdminHeldShipGunComponent, GettingPickedUpAttemptEvent>(OnPickupAttempt);
        SubscribeLocalEvent<AdminHeldShipGunComponent, GotUnequippedHandEvent>(OnUnequipped);
        SubscribeLocalEvent<AdminHeldShipGunComponent, AttemptShootEvent>(OnAttemptShoot);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_released.Count == 0)
            return;

        foreach (var gun in _released)
            Release(gun);

        _released.Clear();
    }

    private void OnInteractHand(Entity<ShipGunClassComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || Transform(ent).Anchored || !CanTake(args.User, ent))
            return;

        args.Handled = true;
        Take(args.User, ent);
    }

    private void OnGetVerbs(Entity<ShipGunClassComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanInteract || args.Hands == null || !CanTake(args.User, ent))
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString(Transform(ent).Anchored ? "admin-ship-gun-unmount" : "admin-ship-gun-take"),
            Icon = TakeIcon,
            Act = () => Take(user, ent),
        });
    }

    private void OnPickupAttempt(Entity<AdminHeldShipGunComponent> ent, ref GettingPickedUpAttemptEvent args)
    {
        if (!IsAdminGhost(args.User))
            args.Cancel();
    }

    private void OnUnequipped(Entity<AdminHeldShipGunComponent> ent, ref GotUnequippedHandEvent args)
    {
        _released.Add(ent);
    }

    private void OnAttemptShoot(Entity<AdminHeldShipGunComponent> ent, ref AttemptShootEvent args)
    {
        Charge(ent);
    }

    private bool IsAdminGhost(EntityUid uid)
    {
        return TryComp<GhostComponent>(uid, out var ghost) && ghost.CanGhostInteract && !HasComp<MapperGhostComponent>(uid);
    }

    private bool CanTake(EntityUid user, EntityUid gun)
    {
        return IsAdminGhost(user) && HasComp<GunComponent>(gun) && !_containers.IsEntityInContainer(gun);
    }

    private void Take(EntityUid user, EntityUid gun)
    {
        if (TerminatingOrDeleted(gun) || !CanTake(user, gun))
            return;

        if (!_hands.TryGetEmptyHand(user, out _))
        {
            _popup.PopupEntity(Loc.GetString("admin-ship-gun-no-hand"), gun, user);
            return;
        }

        var held = EnsureComp<AdminHeldShipGunComponent>(gun);
        held.AutoShoot |= RemComp<AutoShootGunComponent>(gun);
        held.RequiresGrid |= RemComp<RequiresGridComponent>(gun);

        _transform.Unanchor(gun);
        _physics.SetBodyType(gun, BodyType.Dynamic);
        _items.SetSize(gun, GunSize, EnsureComp<ItemComponent>(gun));
        Charge(gun);

        if (!_hands.TryPickupAnyHand(user, gun))
            _released.Add(gun);
    }

    private void Release(EntityUid gun)
    {
        if (TerminatingOrDeleted(gun) || !TryComp<AdminHeldShipGunComponent>(gun, out var held))
            return;

        if (_containers.TryGetContainingContainer((gun, null, null), out var container)
            && IsAdminGhost(container.Owner)
            && _hands.IsHolding(container.Owner, gun))
            return;

        RemComp<ItemComponent>(gun);
        if (held.AutoShoot)
            EnsureComp<AutoShootGunComponent>(gun);

        if (held.RequiresGrid && Transform(gun).GridUid != null)
            EnsureComp<RequiresGridComponent>(gun);

        RemComp<AdminHeldShipGunComponent>(gun);
    }

    private void Charge(EntityUid gun)
    {
        if (TryComp<BatteryComponent>(gun, out var battery))
            _battery.SetCharge(gun, battery.MaxCharge, battery);
    }
}
