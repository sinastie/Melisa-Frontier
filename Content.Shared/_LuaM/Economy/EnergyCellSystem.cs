using Content.Shared._LuaM.Stacks;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._LuaM.Economy;

public sealed partial class EnergyCellSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStorageSystem _storage = default!;

    private readonly Queue<EntityUid> _resized = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<EnergyCellComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<EnergyCellComponent, StackCountChangedEvent>(OnCountChanged);
        SubscribeLocalEvent<EnergyCellComponent, StackMergeAttemptEvent>(OnMergeAttempt);
        SubscribeLocalEvent<EnergyCellComponent, GettingPickedUpAttemptEvent>(OnPickupAttempt);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        for (var left = _resized.Count; left > 0; left--)
        {
            var uid = _resized.Dequeue();
            if (!TerminatingOrDeleted(uid))
                Settle(uid);
        }
    }

    private void OnMapInit(Entity<EnergyCellComponent> ent, ref MapInitEvent args)
    {
        if (TryComp<StackComponent>(ent, out var stack))
            Resize(ent, stack.Count);
    }

    private void OnCountChanged(Entity<EnergyCellComponent> ent, ref StackCountChangedEvent args)
    {
        if (_net.IsClient || args.NewCount <= 0)
            return;

        var before = GetTier(ent.Comp, args.OldCount);
        if (before == GetTier(ent.Comp, args.NewCount))
            return;

        Resize(ent, args.NewCount);
        _resized.Enqueue(ent);
    }

    private void OnMergeAttempt(Entity<EnergyCellComponent> ent, ref StackMergeAttemptEvent args)
    {
        if (!TryComp<StackComponent>(ent, out var stack)
            || !TryComp<StackComponent>(args.Donor, out var donor)
            || !_container.TryGetContainingContainer((ent, null, null), out var container)
            || GetTier(ent.Comp, stack.Count + donor.Count) is not { } tier
            || tier == GetTier(ent.Comp, stack.Count))
            return;

        if (TryGetStorage(ent, out var storage))
            args.Cancelled |= IsDragOnly(ent.Comp, stack.Count + donor.Count) || !SizeFits(tier.Size, storage);
        else if (HasComp<InventoryComponent>(container.Owner) && !_hands.IsHolding(container.Owner, ent.Owner))
            args.Cancelled = true;
    }

    private void OnPickupAttempt(Entity<EnergyCellComponent> ent, ref GettingPickedUpAttemptEvent args)
    {
        if (args.Cancelled || !TryComp<StackComponent>(ent, out var stack) || !IsDragOnly(ent.Comp, stack.Count))
            return;

        args.Cancel();
        if (args.ShowPopup)
            _popup.PopupClient(Loc.GetString("luam-energy-cell-too-heavy"), ent, args.User);
    }

    public bool IsDragOnly(EntityUid uid)
    {
        return TryComp<EnergyCellComponent>(uid, out var cell)
            && TryComp<StackComponent>(uid, out var stack)
            && IsDragOnly(cell, stack.Count);
    }

    private bool IsDragOnly(EnergyCellComponent cell, int charge)
    {
        return charge >= cell.DragOnly;
    }

    private EnergyCellTier? GetTier(EnergyCellComponent cell, int charge)
    {
        EnergyCellTier? found = null;
        foreach (var tier in cell.Tiers)
        {
            if (charge >= tier.Charge)
                found = tier;
        }

        return found;
    }

    private void Resize(Entity<EnergyCellComponent> ent, int charge)
    {
        if (GetTier(ent.Comp, charge) is not { } tier || !TryComp<ItemComponent>(ent, out var item))
            return;

        _item.SetSize(ent, tier.Size, item);
        _item.SetShape(ent, tier.Shape, item);
    }

    private void Settle(EntityUid uid)
    {
        if (!TryComp<EnergyCellComponent>(uid, out var cell)
            || !TryComp<StackComponent>(uid, out var stack)
            || !TryComp<ItemComponent>(uid, out var item))
            return;

        var dragOnly = IsDragOnly(cell, stack.Count);
        if (!TryGetStorage(uid, out var storage))
        {
            if (dragOnly
                && _container.TryGetContainingContainer((uid, null, null), out var holder)
                && HasComp<HandsComponent>(holder.Owner))
                _hands.TryDrop(holder.Owner, uid, checkActionBlocker: false);
            return;
        }

        if (!dragOnly && SizeFits(item.Size, storage))
        {
            if (storage.Comp.StoredItems.TryGetValue(uid, out var spot)
                && _storage.ItemFitsInGridLocation((uid, item), (storage, storage.Comp), spot))
            {
                Dirty(storage, storage.Comp);
                _storage.UpdateUI((storage, storage.Comp));
                return;
            }

            if (_storage.TryGetAvailableGridSpace((storage, storage.Comp), (uid, item), out var free)
                && _storage.TrySetItemStorageLocation((uid, item), (storage, storage.Comp), free.Value))
                return;
        }

        _container.TryRemoveFromContainer(uid);
    }

    private bool TryGetStorage(EntityUid uid, out Entity<StorageComponent> storage)
    {
        storage = default;
        if (!_container.TryGetContainingContainer((uid, null, null), out var container)
            || container.ID != StorageComponent.ContainerId
            || !TryComp<StorageComponent>(container.Owner, out var comp))
            return false;

        storage = (container.Owner, comp);
        return true;
    }

    private bool SizeFits(ProtoId<ItemSizePrototype> size, Entity<StorageComponent> storage)
    {
        return _item.GetSizePrototype(size) <= _storage.GetMaxItemSize((storage, storage.Comp));
    }
}
