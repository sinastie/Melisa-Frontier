using System.Diagnostics.CodeAnalysis;
using Content.Shared._LuaM.Stacks;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._Technovoid.Economy;

public sealed partial class EnergyCellSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStackSystem _stack = default!;

    private static readonly ProtoId<StackPrototype> Charge = "Credit";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<EnergyCellComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<EnergyCellComponent, GettingPickedUpAttemptEvent>(OnPickupAttempt);
        SubscribeLocalEvent<EnergyCellComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<EnergyCellComponent, StackUserSplitEvent>(OnUserSplit);
    }

    public bool IsCell(EntityUid uid)
    {
        return TryGetCell(uid, out _);
    }

    public int GetCharge(EntityUid uid)
    {
        return TryGetCell(uid, out var stack) ? stack.Count : 0;
    }

    public int GetCapacity(EntityUid uid)
    {
        return TryGetCell(uid, out var stack) ? _stack.GetMaxCount(stack) : 0;
    }

    public int GetRoom(EntityUid uid)
    {
        return TryGetCell(uid, out var stack) ? Math.Max(0, _stack.GetAvailableSpace(stack)) : 0;
    }

    public int Fill(EntityUid uid, int amount)
    {
        if (!TryGetCell(uid, out var stack))
            return 0;

        var added = Math.Max(0, Math.Min(amount, _stack.GetAvailableSpace(stack)));
        _stack.SetCount(uid, stack.Count + added, stack);
        return added;
    }

    public int Drain(EntityUid uid, int amount)
    {
        if (!TryGetCell(uid, out var stack))
            return 0;

        var taken = Math.Max(0, Math.Min(amount, stack.Count));
        _stack.SetCount(uid, stack.Count - taken, stack);
        return taken;
    }

    public bool IsDragOnly(EntityUid uid)
    {
        return TryComp<EnergyCellComponent>(uid, out var cell) && cell.DragOnly;
    }

    private bool TryGetCell(EntityUid uid, [NotNullWhen(true)] out StackComponent? stack)
    {
        stack = null;
        return HasComp<EnergyCellComponent>(uid)
            && TryComp(uid, out stack)
            && stack.StackTypeId == Charge;
    }

    private void OnMapInit(Entity<EnergyCellComponent> ent, ref MapInitEvent args)
    {
        if (_net.IsClient || !TryGetCell(ent, out var stack))
            return;

        var capacity = _stack.GetMaxCount(stack);
        if (stack.Count > capacity)
            _stack.SetCount(ent, capacity, stack);
    }

    private void OnPickupAttempt(Entity<EnergyCellComponent> ent, ref GettingPickedUpAttemptEvent args)
    {
        if (args.Cancelled || !ent.Comp.DragOnly)
            return;

        args.Cancel();
        if (args.ShowPopup)
            _popup.PopupClient(Loc.GetString("luam-energy-cell-too-heavy"), ent, args.User);
    }

    private void OnExamined(Entity<EnergyCellComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || !TryGetCell(ent, out var stack))
            return;

        var capacity = _stack.GetMaxCount(stack);
        args.PushMarkup(stack.Count > 0
            ? Loc.GetString("luam-energy-cell-examine", ("charge", stack.Count), ("capacity", capacity))
            : Loc.GetString("luam-energy-cell-examine-empty", ("capacity", capacity)));
    }

    private void OnUserSplit(Entity<EnergyCellComponent> ent, ref StackUserSplitEvent args)
    {
        if (args.Handled || !IsCell(ent))
            return;

        args.Handled = true;
        if (args.Amount <= 0 || GetCharge(ent) <= 0)
            return;

        var holdsCell = false;
        foreach (var held in _hands.EnumerateHeld(args.User))
        {
            if (held == ent.Owner || !IsCell(held))
                continue;

            holdsCell = true;
            if (GetRoom(held) <= 0)
                continue;

            var poured = Drain(ent, Math.Min(args.Amount, GetRoom(held)));
            Fill(held, poured);
            _popup.PopupCursor(Loc.GetString("luam-energy-cell-poured", ("units", poured)), args.User);
            return;
        }

        _popup.PopupCursor(Loc.GetString(holdsCell ? "luam-energy-cell-pour-full" : "luam-energy-cell-pour-none"), args.User);
    }
}
