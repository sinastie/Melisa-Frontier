using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text.RegularExpressions;
using Content.Shared._Technovoid.EventRoles;
using Content.Shared._Technovoid.Leash;
using Content.Shared.Access.Components;
using Content.Shared.Clothing.Components;
using Content.Shared.Containers;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.PDA;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.UserInterface;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared._Technovoid.Wardrobe;

public sealed class WardrobeShelf(string id, string group, string title, params string[] slots)
{
    public readonly string Id = id;
    public readonly string Group = group;
    public readonly string Title = title;
    public readonly string[] Slots = slots;
    public readonly List<EntProtoId> Items = new();

    public bool Worn => Slots.Length > 0;
}

public sealed partial class WardrobeCatalogSystem : EntitySystem
{
    [Dependency] private EventUplinkSystem _uplinks = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public const string LeashShelf = "leash";
    private const string CollarShelf = "collar";
    private const string ClothesGroup = "wardrobe-group-clothes";
    private const string UnderwearGroup = "wardrobe-group-underwear";
    private const string CollarGroup = "wardrobe-group-collars";
    private const string DecorGroup = "wardrobe-group-decor";

    private static readonly Regex Hidden = new(
        @"npc loot|debug|admin|admeme|unremoveable|selfunremov|\bAI\b|drone loot|spent",
        RegexOptions.IgnoreCase);

    private static readonly (SlotFlags Flags, string Shelf)[] Body =
    [
        (SlotFlags.INNERCLOTHING, "under"),
        (SlotFlags.OUTERCLOTHING, "outer"),
        (SlotFlags.HEAD, "head"),
        (SlotFlags.MASK | SlotFlags.BALACLAVA, "mask"),
        (SlotFlags.EYES, "eyes"),
        (SlotFlags.NECK, "neck"),
        (SlotFlags.GLOVES, "hands"),
        (SlotFlags.FEET, "feet"),
        (SlotFlags.BRA, "bra"),
        (SlotFlags.PANTS, "pants"),
        (SlotFlags.SOCKS, "socks"),
        (SlotFlags.BACK, "back"),
        (SlotFlags.BELT, "belt"),
    ];

    private readonly Dictionary<string, WardrobeShelf> _places = new();
    private List<WardrobeShelf>? _shelves;

    public IReadOnlyList<WardrobeShelf> Shelves => _shelves ??= Build();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidWardrobeComponent, ActivatableUIOpenAttemptEvent>(OnOpenAttempt);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnReloaded);
    }

    public bool TryFind(EntProtoId item, [NotNullWhen(true)] out WardrobeShelf? shelf)
    {
        _shelves ??= Build();
        return _places.TryGetValue(item, out shelf);
    }

    public bool IsPlaced(EntProtoId item)
    {
        return !_prototypes.Index(item).HasComp<ItemComponent>(_factory);
    }

    public string? PickSlot(EntityUid wearer, EntityUid item, WardrobeShelf shelf)
    {
        if (!TryComp(item, out ClothingComponent? clothing))
            return null;

        string? worn = null;
        foreach (var slot in shelf.Slots)
        {
            if (!_inventory.TryGetSlot(wearer, slot, out var definition) || (definition.SlotFlags & clothing.Slots) == 0)
                continue;

            if (!_inventory.TryGetSlotEntity(wearer, slot, out _))
                return slot;

            worn ??= slot;
        }

        return worn;
    }

    private void OnOpenAttempt(Entity<TechnovoidWardrobeComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (args.Cancelled || _uplinks.IsStaff(args.User))
            return;

        args.Cancel();
        _popup.PopupClient(Loc.GetString("event-uplink-denied"), ent, args.User);
    }

    private void OnReloaded(PrototypesReloadedEventArgs args)
    {
        _shelves = null;
    }

    private List<WardrobeShelf> Build()
    {
        var shelves = new List<WardrobeShelf>
        {
            Shelf("under", ClothesGroup, "jumpsuit"),
            Shelf("outer", ClothesGroup, "outerClothing"),
            Shelf("head", ClothesGroup, "head"),
            Shelf("mask", ClothesGroup, "mask", "balaclava"),
            Shelf("eyes", ClothesGroup, "eyes"),
            Shelf("neck", ClothesGroup, "neck"),
            Shelf("hands", ClothesGroup, "gloves"),
            Shelf("feet", ClothesGroup, "shoes"),
            Shelf("back", ClothesGroup, "back"),
            Shelf("belt", ClothesGroup, "belt"),
            Shelf("bra", UnderwearGroup, "bra"),
            Shelf("pants", UnderwearGroup, "pants"),
            Shelf("socks", UnderwearGroup, "socks"),
            Shelf(CollarShelf, CollarGroup, "neck2", "neck3", "neck"),
            Shelf(LeashShelf, CollarGroup),
            Shelf("muzzle", CollarGroup, "mask"),
            Shelf("whip", CollarGroup),
            Shelf("adult", CollarGroup),
        };
        var known = shelves.ToDictionary(shelf => shelf.Id);
        foreach (var prototype in _prototypes.EnumeratePrototypes<EntityPrototype>().OrderBy(prototype => prototype.ID, StringComparer.Ordinal))
        {
            if (GetShelf(prototype) is { } id && known.TryGetValue(id, out var shelf))
                shelf.Items.Add(prototype.ID);
        }

        foreach (var decor in _prototypes.EnumeratePrototypes<TechnovoidWardrobeShelfPrototype>().OrderBy(decor => decor.Order))
        {
            var shelf = new WardrobeShelf(decor.ID, DecorGroup, decor.Name);
            shelf.Items.AddRange(decor.Items.Where(item => _prototypes.HasIndex(item)));
            shelves.Add(shelf);
        }

        _places.Clear();
        foreach (var shelf in shelves)
        {
            foreach (var item in shelf.Items)
                _places.TryAdd(item, shelf);
        }

        return shelves;
    }

    private static WardrobeShelf Shelf(string id, string group, params string[] slots)
    {
        return new WardrobeShelf(id, group, $"wardrobe-shelf-{id}", slots);
    }

    private string? GetShelf(EntityPrototype prototype)
    {
        if (prototype.Abstract
            || prototype.HideSpawnMenu
            || !prototype.HasComp<ItemComponent>(_factory)
            || prototype.SetSuffix is { } suffix && Hidden.IsMatch(suffix))
        {
            return null;
        }

        if (prototype.TryGetComponent(out TechnovoidWardrobePlaceComponent? place, _factory))
            return place.Shelf;

        if (prototype.HasComp<TechnovoidLeashComponent>(_factory))
            return LeashShelf;

        if (!prototype.TryGetComponent(out ClothingComponent? clothing, _factory)
            || prototype.HasComp<GunComponent>(_factory)
            || prototype.HasComp<IdCardComponent>(_factory)
            || prototype.HasComp<PdaComponent>(_factory)
            || prototype.HasComp<StorageFillComponent>(_factory)
            || prototype.HasComp<ContainerFillComponent>(_factory)
            || prototype.HasComp<EntityTableContainerFillComponent>(_factory))
        {
            return null;
        }

        if (prototype.HasComp<TechnovoidCollarComponent>(_factory))
            return CollarShelf;

        foreach (var (flags, shelf) in Body)
        {
            if ((clothing.Slots & flags) == 0)
                continue;

            var bag = (flags & (SlotFlags.BACK | SlotFlags.BELT)) != 0;
            return !bag || prototype.HasComp<StorageComponent>(_factory) && !prototype.HasComp<MeleeWeaponComponent>(_factory)
                ? shelf
                : null;
        }

        return null;
    }
}
