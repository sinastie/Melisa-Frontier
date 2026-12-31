using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.Armor;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Cargo.Systems;
using Content.Server.Power.EntitySystems;
using Content.Server.Storage.EntitySystems;
using Content.Shared._Technovoid.EventRoles;
using Content.Shared._Technovoid.Wardrobe;
using Content.Shared.Clothing.Components;
using Content.Shared.Database;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.Wardrobe;

public sealed partial class WardrobeSystem : EntitySystem
{
    [Dependency] private EventUplinkSystem _uplinks = default!;
    [Dependency] private IAdminLogManager _logs = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WardrobeCatalogSystem _catalog = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidWardrobeComponent, WardrobeOutfitMessage>(OnOutfit);
        SubscribeLocalEvent<TechnovoidWardrobeComponent, WardrobeTakeMessage>(OnTake);
        SubscribeLocalEvent<TechnovoidWardrobeGiftComponent, PriceCalculationEvent>(
            OnPrice,
            after: new[] { typeof(ArmorSystem), typeof(GasTankSystem), typeof(BatterySystem), typeof(SpawnItemsOnUseSystem) });
    }

    private void OnPrice(Entity<TechnovoidWardrobeGiftComponent> ent, ref PriceCalculationEvent args)
    {
        args.Price = 0;
        args.Handled = true;
    }

    private void OnOutfit(Entity<TechnovoidWardrobeComponent> ent, ref WardrobeOutfitMessage args)
    {
        var user = args.Actor;
        var picked = new Dictionary<WardrobeShelf, EntProtoId>();
        foreach (var item in args.Items.Take(WardrobeLimits.MaxOutfit))
        {
            if (_catalog.TryFind(item, out var shelf) && shelf.Worn)
                picked[shelf] = item;
        }

        if (picked.Count == 0 || !TryUse(ent, user))
            return;

        var spot = Transform(user).Coordinates;
        var bag = Spawn(ent.Comp.Bag, spot);
        var worn = 0;
        foreach (var shelf in _catalog.Shelves)
        {
            if (!picked.TryGetValue(shelf, out var id))
                continue;

            var item = Spawn(id, spot);
            AddComp<TechnovoidWardrobeGiftComponent>(item);
            if (args.Wear && TryWear(user, item, shelf, bag))
                worn++;
            else
                Stow(bag, item);
        }

        _logs.Add(LogType.EntitySpawn, LogImpact.Low, $"{ToPrettyString(user):player} took from the wardrobe: {string.Join(", ", picked.Values)}");
        _audio.PlayPvs(ent.Comp.Sound, user);

        var left = Comp<StorageComponent>(bag).Container.ContainedEntities.Count;
        if (left == 0)
        {
            QueueDel(bag);
            Report(ent, user, WardrobeResult.Worn, worn);
            return;
        }

        _hands.PickupOrDrop(user, bag, checkActionBlocker: false);
        var held = _hands.IsHolding(user, bag);
        var result = worn > 0 ? WardrobeResult.WornAndBag : held ? WardrobeResult.Bag : WardrobeResult.BagOnFloor;
        Report(ent, user, result, left);
    }

    private void OnTake(Entity<TechnovoidWardrobeComponent> ent, ref WardrobeTakeMessage args)
    {
        var user = args.Actor;
        if (!_catalog.TryFind(args.Item, out var shelf) || shelf.Worn || !TryUse(ent, user))
            return;

        var spot = Transform(user).Coordinates;
        var count = Math.Clamp(args.Count, 1, WardrobeLimits.MaxCount);
        if (_catalog.IsPlaced(args.Item))
        {
            var parcel = Spawn(ent.Comp.Parcel, spot);
            var decor = EnsureComp<TechnovoidDecorParcelComponent>(parcel);
            decor.Item = args.Item;
            decor.Left = count;
            Dirty(parcel, decor);
            _hands.PickupOrDrop(user, parcel, checkActionBlocker: false);
        }
        else
        {
            for (var i = 0; i < count; i++)
            {
                var item = Spawn(args.Item, spot);
                AddComp<TechnovoidWardrobeGiftComponent>(item);
                _hands.PickupOrDrop(user, item, checkActionBlocker: false);
            }
        }

        _logs.Add(LogType.EntitySpawn, LogImpact.Low, $"{ToPrettyString(user):player} took from the wardrobe: {args.Item} x{count}");
        _audio.PlayPvs(ent.Comp.Sound, user);
        Report(ent, user, WardrobeResult.Taken, count);
    }

    private bool TryUse(Entity<TechnovoidWardrobeComponent> ent, EntityUid user)
    {
        if (!_uplinks.IsStaff(user) || _timing.CurTime < ent.Comp.Next)
            return false;

        ent.Comp.Next = _timing.CurTime + ent.Comp.Gap;
        return true;
    }

    private bool TryWear(EntityUid user, EntityUid item, WardrobeShelf shelf, EntityUid bag)
    {
        if (_catalog.PickSlot(user, item, shelf) is not { } slot || !_inventory.CanEquip(user, item, slot, out _))
            return false;

        if (_inventory.TryGetSlotEntity(user, slot, out _))
        {
            if (!_inventory.TryUnequip(user, user, slot, out var old, silent: true, keepDependents: true))
                return false;

            if (!HasComp<AttachedClothingComponent>(old))
                Stow(bag, old.Value);
        }

        return _inventory.TryEquip(user, item, slot, silent: true);
    }

    private void Stow(EntityUid bag, EntityUid item)
    {
        _storage.Insert(bag, item, out _, playSound: false, stackAutomatically: false);
    }

    private void Report(EntityUid wardrobe, EntityUid user, WardrobeResult result, int count)
    {
        _ui.ServerSendUiMessage(wardrobe, WardrobeUiKey.Key, new WardrobeResultMessage(result, count), user);
    }
}
