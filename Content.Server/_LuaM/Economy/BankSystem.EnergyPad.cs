using System.Numerics;
using Content.Server._LuaM.Economy;
using Content.Server.Stack;
using Content.Shared._Technovoid.Economy;
using Content.Shared._NF.Bank;
using Content.Shared._NF.Bank.Components;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Stacks;
using Content.Shared.UserInterface;
using Content.Shared.Wall;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Content.Server._Technovoid.Economy;

namespace Content.Server._NF.Bank;

public sealed partial class BankSystem
{
    [Dependency] private EnergyCellSystem _cells = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private TurfSystem _turf = default!;

    private const float PadReach = 2.5f;
    private const float PadRefresh = 1f;

    private static readonly EntProtoId PadSparks = "EffectSparks";

    private readonly HashSet<EntityUid> _onPad = new();
    private float _padTimer;

    private void InitializePads()
    {
        SubscribeLocalEvent<BankATMComponent, MapInitEvent>(OnATMMapInit);
    }

    private void UpdatePads(float frameTime)
    {
        _padTimer += frameTime;
        if (_padTimer < PadRefresh)
            return;

        _padTimer = 0f;
        var query = EntityQueryEnumerator<BankATMComponent, ActivatableUIComponent>();
        while (query.MoveNext(out var uid, out var atm, out var ui))
        {
            if (ui.Key is not { } key || !_uiSystem.IsUiOpen(uid, key))
                continue;

            var charge = GetPadCharge((uid, atm));
            var room = GetRoom((uid, atm));
            if (charge == atm.ShownPadCharge && room == atm.ShownRoom)
                continue;

            atm.ShownPadCharge = charge;
            atm.ShownRoom = room;
            RefreshATM(uid, atm);
        }
    }

    private void OnATMMapInit(Entity<BankATMComponent> atm, ref MapInitEvent args)
    {
        var xform = Transform(atm);
        if (atm.Comp.Pad is not { } pad
            || GetPad(atm) != null
            || xform.GridUid is not { } gridUid
            || !TryComp<MapGridComponent>(gridUid, out var grid))
            return;

        var turns = HasComp<WallMountComponent>(atm) ? 1 : 4;
        var tile = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
        for (var turn = 0; turn < turns; turn++)
        {
            var side = (xform.LocalRotation + Angle.FromDegrees(90 * turn)).GetCardinalDir().ToIntVec();
            if (!_map.TryGetTileRef(gridUid, grid, tile + side, out var spot)
                || spot.Tile.IsEmpty
                || _turf.IsTileBlocked(spot, CollisionGroup.MobMask))
                continue;

            Spawn(pad, _map.GridTileToLocal(gridUid, grid, tile + side));
            return;
        }
    }

    private EntityUid? GetPad(EntityUid atm)
    {
        var xform = Transform(atm);
        if (xform.GridUid is not { } grid)
            return null;

        EntityUid? found = null;
        var best = PadReach;
        var query = EntityQueryEnumerator<EnergyPadComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var pad))
        {
            if (pad.ParentUid != grid || !pad.Anchored)
                continue;

            var distance = Vector2.Distance(pad.LocalPosition, xform.LocalPosition);
            if (distance > best)
                continue;

            best = distance;
            found = uid;
        }

        return found;
    }

    private void FindPadCells(Entity<BankATMComponent> atm)
    {
        _onPad.Clear();
        if (atm.Comp.Pad == null || GetPad(atm) is not { } pad)
            return;

        _lookup.GetEntitiesIntersecting(pad, _onPad, LookupFlags.Dynamic | LookupFlags.Sundries);
        var spot = Transform(pad);
        _onPad.RemoveWhere(uid => !TryComp<StackComponent>(uid, out var stack)
            || stack.StackTypeId != atm.Comp.CashType
            || Transform(uid).ParentUid != spot.ParentUid
            || Vector2Helpers.Floored(Transform(uid).LocalPosition) != Vector2Helpers.Floored(spot.LocalPosition));
    }

    private int GetPadCharge(Entity<BankATMComponent> atm)
    {
        FindPadCells(atm);
        var charge = 0L;
        foreach (var uid in _onPad)
        {
            charge += Comp<StackComponent>(uid).Count;
        }

        return (int) Math.Min(charge, int.MaxValue);
    }

    private int GetRoom(Entity<BankATMComponent> atm)
    {
        FindPadCells(atm);
        var room = 0L;
        if (atm.Comp.CashSlot.ContainerSlot?.ContainedEntity is { } slotted)
            room += _cells.GetRoom(slotted);

        foreach (var uid in _onPad)
        {
            room += _cells.GetRoom(uid);
        }

        return (int) Math.Min(room, int.MaxValue);
    }

    private string? GetRoomDenial(int room, int amount)
    {
        if (room <= 0)
            return Loc.GetString("bank-atm-menu-no-cells");

        return amount > room
            ? Loc.GetString("bank-atm-menu-no-room", ("room", BankSystemExtensions.ToSpesoString(room)))
            : null;
    }

    private int FillCells(Entity<BankATMComponent> atm, int amount)
    {
        FindPadCells(atm);
        if (atm.Comp.CashSlot.ContainerSlot?.ContainedEntity is { } slotted)
            amount -= _cells.Fill(slotted, amount);

        foreach (var uid in _onPad)
        {
            if (amount <= 0)
                break;

            amount -= _cells.Fill(uid, amount);
        }

        return amount;
    }

    private void DrainCells(Entity<BankATMComponent> atm)
    {
        if (atm.Comp.CashSlot.ContainerSlot?.ContainedEntity is { } slotted)
            _cells.Drain(slotted, _cells.GetCharge(slotted));

        FindPadCells(atm);
        var sparks = false;
        foreach (var uid in _onPad)
        {
            sparks |= _cells.Drain(uid, _cells.GetCharge(uid)) > 0;
        }

        if (sparks && GetPad(atm) is { } pad)
            Spawn(PadSparks, Transform(pad).Coordinates);
    }

    private static int GetLoss(BankATMComponent atm, int charge)
    {
        return (int) Math.Floor(charge * atm.Loss);
    }

    private static int GetNetDeposit(BankATMComponent atm, int charge)
    {
        if (charge <= 0)
            return charge;

        var net = charge - GetLoss(atm, charge);
        foreach (var tax in atm.TaxAccounts.Values)
        {
            if (float.IsFinite(tax) && tax > 0f)
                net -= (int) Math.Floor(charge * tax);
        }

        return Math.Max(net, 0);
    }
}
