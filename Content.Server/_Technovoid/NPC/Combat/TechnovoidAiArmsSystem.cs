using System.Linq;
using Content.Server.Hands.Systems;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._ES.Weapons.Ranged.Attachments;
using Content.Shared._Technovoid.Weapons;
using Content.Shared.Body.Systems;
using Content.Shared.Cargo.Components;
using Content.Shared.Clothing;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.NameModifier.EntitySystems;
using Content.Shared.Power.Components;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.NPC.Combat;

public sealed partial class TechnovoidAiArmsSystem : EntitySystem
{
    [Dependency] private TechnovoidAiGunSystem _guns = default!;
    [Dependency] private TechnovoidAiMedicSystem _medic = default!;
    [Dependency] private TechnovoidAiRescueSystem _rescue = default!;
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private SharedWieldableSystem _wield = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private ItemSlotsSystem _slots = default!;
    [Dependency] private BatterySystem _battery = default!;
    [Dependency] private NameModifierSystem _names = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const string MagazineSlot = "gun_magazine";
    private const string ChamberSlot = "gun_chamber";
    private const float EmptyMagazineLife = 60f;
    private static readonly ProtoId<DamageTypePrototype> Structural = "Structural";
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(0.25);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidAiArmsComponent, MapInitEvent>(OnMapInit, after: [typeof(SharedBodySystem), typeof(LoadoutSystem)]);
        SubscribeLocalEvent<TechnovoidAiArmsComponent, MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<TechnovoidServiceWeaponComponent, GunRefreshModifiersEvent>(OnRefresh,
            after: [typeof(SharedWieldableSystem), typeof(ESSharedGunAttachmentsSystem)]);
        SubscribeLocalEvent<TechnovoidServiceWeaponComponent, GunDamageModifierEvent>(OnDamage);
        SubscribeLocalEvent<TechnovoidServiceWeaponComponent, GunShotEvent>(OnShot);
        SubscribeLocalEvent<TechnovoidServiceWeaponComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<TechnovoidServiceWeaponComponent, GotUnequippedHandEvent>(OnLost);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<TechnovoidAiArmsComponent, HandsComponent>();
        while (query.MoveNext(out var uid, out var arms, out var hands))
        {
            if (now < arms.NextCheck || arms.Gun is not { } gun)
                continue;

            arms.NextCheck = now + CheckInterval;
            if (TerminatingOrDeleted(gun))
            {
                arms.Gun = null;
                arms.ReloadedAt = null;
                continue;
            }

            if (_mobs.IsAlive(uid))
                Handle((uid, arms, hands), gun);
        }
    }

    public bool Carries(EntityUid uid, EntityUid gun)
    {
        return TryComp<TechnovoidAiArmsComponent>(uid, out var arms) && arms.Gun == gun;
    }

    public TimeSpan? Reloading(EntityUid uid)
    {
        return TryComp<TechnovoidAiArmsComponent>(uid, out var arms) ? arms.ReloadedAt : null;
    }

    public bool Gripping(EntityUid uid)
    {
        return TryComp<TechnovoidAiArmsComponent>(uid, out var arms) &&
            TryComp<WieldableComponent>(arms.Gun, out var wieldable) && wieldable.Wielded;
    }

    public void Lower(EntityUid uid)
    {
        if (!TryComp<TechnovoidAiArmsComponent>(uid, out var arms) || arms.Gun is not { } gun ||
            !TryComp<WieldableComponent>(gun, out var wieldable) || !_wield.TryUnwield(gun, wieldable, uid, true))
            return;

        foreach (var hand in _hands.EnumerateHands(uid).ToArray())
        {
            if (hand.HeldEntity is { } held && TryComp<VirtualItemComponent>(held, out var grip) && grip.BlockingEntity == gun)
                Del(held);
        }
    }

    private void OnMapInit(Entity<TechnovoidAiArmsComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Guns.Count == 0 || !TryComp<HandsComponent>(ent, out var hands))
            return;

        var gun = Spawn(_random.Pick(ent.Comp.Guns), Transform(ent).Coordinates);
        if (!_hands.TryPickupAnyHand(ent, gun, checkActionBlocker: false, animate: false, handsComp: hands))
        {
            Del(gun);
            return;
        }

        EnsureComp<UnremoveableComponent>(gun).DeleteOnDrop = false;
        var weapon = EnsureComp<TechnovoidServiceWeaponComponent>(gun);
        weapon.Bearer = ent;
        ent.Comp.Gun = gun;
        Load(ent, gun);
        var dealt = _gun.GetNextDamage(gun).DamageDict.Where(type => type.Key != Structural.Id).Sum(type => type.Value.Float());
        if (ent.Comp.Damage is { } damage && dealt > 0f)
            weapon.Modifier = damage / dealt;

        _gun.RefreshModifiers(gun);
        Handle((ent.Owner, ent.Comp, hands), gun);
    }

    private void OnMobState(Entity<TechnovoidAiArmsComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead || ent.Comp.Gun is not { } gun || TerminatingOrDeleted(ent) || TerminatingOrDeleted(gun))
            return;

        RemComp<UnremoveableComponent>(gun);
        _hands.TryDrop(ent, gun, checkActionBlocker: false);
    }

    private void OnRefresh(Entity<TechnovoidServiceWeaponComponent> ent, ref GunRefreshModifiersEvent args)
    {
        if (!TryComp<TechnovoidAiArmsComponent>(ent.Comp.Bearer, out var arms))
            return;

        args.MinAngle = Math.Max(args.MinAngle, arms.Spread);
        args.MaxAngle = Math.Max(args.MaxAngle, args.MinAngle);
    }

    private void OnDamage(Entity<TechnovoidServiceWeaponComponent> ent, ref GunDamageModifierEvent args)
    {
        if (ent.Comp.Modifier is { } modifier)
            args.Modifier = modifier;
    }

    private void OnShot(Entity<TechnovoidServiceWeaponComponent> ent, ref GunShotEvent args)
    {
        if (!TryComp<TechnovoidAiArmsComponent>(ent.Comp.Bearer, out var arms) || !TryComp<GunComponent>(ent, out var gun))
            return;

        ent.Comp.Fired += args.Ammo.Count;
        if (ent.Comp.Fired < arms.Burst)
            return;

        var rest = ent.Comp.Fired / arms.Tempo - ent.Comp.Fired / gun.FireRateModified;
        ent.Comp.Fired = 0;
        if (rest <= 0f)
            return;

        gun.NextFire += TimeSpan.FromSeconds(rest);
        DirtyField(ent.Owner, gun, nameof(GunComponent.NextFire));
    }

    private void OnRemoved(Entity<TechnovoidServiceWeaponComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == MagazineSlot && !TerminatingOrDeleted(ent) && !TerminatingOrDeleted(args.Entity))
            EnsureComp<TimedDespawnComponent>(args.Entity).Lifetime = EmptyMagazineLife;
    }

    private void OnLost(Entity<TechnovoidServiceWeaponComponent> ent, ref GotUnequippedHandEvent args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        if (TryComp<TechnovoidAiArmsComponent>(ent.Comp.Bearer, out var arms))
        {
            arms.Gun = null;
            arms.ReloadedAt = null;
        }

        foreach (var container in _containers.GetAllContainers(ent))
        {
            foreach (var item in container.ContainedEntities)
            {
                QueueDel(item);
            }
        }

        if (HasComp<BatteryComponent>(ent))
            _battery.SetCharge(ent, 0f);

        RemCompDeferred<BatterySelfRechargerComponent>(ent);
        RemCompDeferred<BallisticAmmoProviderComponent>(ent);
        RemCompDeferred<RevolverAmmoProviderComponent>(ent);
        RemCompDeferred<StaticPriceComponent>(ent);
        RemCompDeferred<TechnovoidServiceWeaponComponent>(ent);
        EnsureComp<TechnovoidBrokenWeaponComponent>(ent);
        _names.RefreshNameModifiers(ent.Owner);
    }

    private void Handle(Entity<TechnovoidAiArmsComponent, HandsComponent> ent, EntityUid gun)
    {
        var (uid, arms, hands) = ent;
        var now = _timing.CurTime;
        if (_medic.Busy(uid) || _rescue.Busy(uid))
        {
            if (arms.ReloadedAt != null)
                arms.ReloadedAt = now + arms.Reload;
            return;
        }

        if (arms.ReloadedAt is { } done)
        {
            if (now < done)
                return;

            arms.ReloadedAt = null;
            Load((uid, arms), gun);
        }
        else if (_guns.Rounds(gun) <= 0 && !_guns.Recharges(gun))
        {
            arms.ReloadedAt = now + arms.Reload;
            Unload(gun);
            return;
        }

        if (HasComp<ActorComponent>(uid))
            return;

        if (hands.ActiveHandEntity != gun && _hands.IsHolding(uid, gun, out var hand, hands))
            _hands.SetActiveHand(uid, hand, hands);

        if (TryComp<WieldableComponent>(gun, out var wieldable) && !wieldable.Wielded && _wield.CanWield(gun, wieldable, uid, true))
            _wield.TryWield(gun, wieldable, uid);
    }

    private void Unload(EntityUid gun)
    {
        if (_slots.TryGetSlot(gun, MagazineSlot, out var slot))
        {
            if (slot.HasItem)
                _slots.TryEject(gun, slot, null, out _);
        }
        else if (TryComp<RevolverAmmoProviderComponent>(gun, out var revolver))
        {
            _audio.PlayPvs(revolver.SoundEject, gun);
        }
    }

    private void Load(Entity<TechnovoidAiArmsComponent> ent, EntityUid gun)
    {
        if (_slots.TryGetSlot(gun, MagazineSlot, out var slot))
        {
            if ((ent.Comp.Magazine ?? slot.StartingItem) is { } kind && (ent.Comp.Magazine != null || !slot.HasItem))
            {
                Del(slot.Item);
                var magazine = Spawn(kind, Transform(ent).Coordinates);
                if (!_slots.TryInsert(gun, slot, magazine, null))
                    Del(magazine);
            }

            if (!TryComp<ChamberMagazineAmmoProviderComponent>(gun, out var chamber))
                return;

            if (ent.Comp.Magazine != null && _slots.TryGetSlot(gun, ChamberSlot, out var loaded))
                Del(loaded.Item);

            if (!_slots.TryGetSlot(gun, ChamberSlot, out var breech) || !breech.HasItem)
                _gun.SetBoltClosed(gun, chamber, false);

            _gun.SetBoltClosed(gun, chamber, true);
        }
        else if (TryComp<BallisticAmmoProviderComponent>(gun, out var ballistic))
        {
            _audio.PlayPvs(ballistic.SoundInsert, gun);
            _gun.SetBallisticUnspawned((gun, ballistic), ballistic.Capacity - ballistic.Entities.Count);
        }
        else if (TryComp<RevolverAmmoProviderComponent>(gun, out var revolver))
        {
            _audio.PlayPvs(revolver.SoundInsert, gun);
            for (var i = 0; i < revolver.Capacity; i++)
            {
                if (revolver.AmmoSlots[i] == null)
                    revolver.Chambers[i] = true;
            }

            Dirty(gun, revolver);
        }
        else if (TryComp<BatteryComponent>(gun, out var battery))
        {
            _battery.SetCharge(gun, battery.MaxCharge, battery);
        }
    }
}
