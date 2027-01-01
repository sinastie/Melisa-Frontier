using System.Linq;
using Content.Server.Construction.Components;
using Content.Server.Doors.Systems;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Atmos;
using Content.Shared.Doors.Components;
using Content.Shared.Kitchen.Components;
using Content.Shared.Lathe;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.VendingMachines;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Technovoid.Diseases;

public sealed partial class StrainSystem
{
    [Dependency] private DoorSystem _doors = default!;
    [Dependency] private MobStateSystem _mobStates = default!;

    private static readonly EntProtoId Sparks = "EffectSparks";
    private static readonly EntProtoId Roach = "MobCockroach";

    private const float ThinAir = 17.5f;
    private const float AirGulp = 0.25f;
    private const float SafePressure = 50f;

    private void Haunt(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, MapGridComponent grid, TimeSpan now)
    {
        if (now < colony.NextDeed || now < colony.QuietUntil || PickRipe(colony) is not { } spot)
            return;

        colony.NextDeed = now + TimeSpan.FromSeconds(_random.NextFloat(6f, 20f));
        var coords = _map.GridTileToLocal(ent, grid, spot);
        if (_random.Prob(0.4f))
            Blink(coords);

        _things.Clear();
        _lookup.GetEntitiesInRange(coords, 1.6f, _things, LookupFlags.Uncontained);
        var things = _things.ToList();
        _random.Shuffle(things);
        foreach (var uid in things)
        {
            if (!Slam((ent.Owner, grid), uid) && !Jam(ent, colony, uid, now))
                continue;

            Spawn(Sparks, Transform(uid).Coordinates);
            return;
        }
    }

    private bool Slam(Entity<MapGridComponent> ship, EntityUid uid)
    {
        if (!TryComp<DoorComponent>(uid, out var door)
            || Transform(uid).GridUid != ship.Owner
            || HasComp<FirelockComponent>(uid)
            || HasComp<DockingComponent>(uid)
            || !IsIndoors(ship, _map.TileIndicesFor(ship, ship.Comp, Transform(uid).Coordinates)))
        {
            return false;
        }

        if (door.State == DoorState.Closed)
            return _doors.TryOpen(uid, door);

        return door.State == DoorState.Open && _lookup.GetEntitiesInRange<MobStateComponent>(Transform(uid).Coordinates, 0.8f).Count == 0 && _doors.TryClose(uid, door);
    }

    private bool IsIndoors(Entity<MapGridComponent> ship, Vector2i spot)
    {
        for (var y = -1; y < 2; y++)
        {
            for (var x = -1; x < 2; x++)
            {
                var tile = _map.GetTileRef(ship.Owner, ship.Comp, spot + new Vector2i(x, y)).Tile;
                if (tile.IsEmpty || _tileDefs[tile.TypeId].ID == LatticeTile.Id)
                    return false;
            }
        }

        return Sides.All(side => IsWall(ship, spot + side) || _atmos.GetTileMixture(ship.Owner, Transform(ship).MapUid, spot + side) is { } air && air.Pressure > SafePressure);
    }

    private bool Jam(EntityUid ship, StrainColony colony, EntityUid uid, TimeSpan now)
    {
        if (!HasComp<VendingMachineComponent>(uid) && !HasComp<LatheComponent>(uid) && !HasComp<MicrowaveComponent>(uid) && !HasComp<ComputerComponent>(uid)
            || HasComp<ShuttleConsoleComponent>(uid)
            || Transform(uid).GridUid != ship
            || !TryComp<ApcPowerReceiverComponent>(uid, out var receiver)
            || receiver.PowerDisabled
            || !receiver.NeedsPower
            || !receiver.Powered)
        {
            return false;
        }

        colony.Jammed[uid] = now + Step;
        _receivers.SetPowerDisabled(uid, true, receiver);
        return true;
    }

    private void Unjam(StrainColony colony, EntityUid uid)
    {
        colony.Jammed.Remove(uid);
        if (!TerminatingOrDeleted(uid))
            _receivers.SetPowerDisabled(uid, false);
    }

    private void Choke(EntityUid ship, StrainColony colony)
    {
        foreach (var (spot, cell) in colony.Cells)
        {
            if (!cell.Ripe || cell.Wall || _atmos.GetTileMixture(ship, Transform(ship).MapUid, spot, true) is not { Immutable: false, TotalMoles: > 0f } air)
                continue;

            var oxygen = air.GetMoles(Gas.Oxygen);
            if (air.Pressure * oxygen / air.TotalMoles <= ThinAir)
                continue;

            var gulp = MathF.Min(oxygen, AirGulp);
            air.AdjustMoles(Gas.Oxygen, -gulp);
            air.AdjustMoles(Gas.Nitrogen, gulp);
        }
    }

    private void Hatch(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, MapGridComponent grid, TimeSpan now)
    {
        if (colony.NextDeed == TimeSpan.Zero)
            colony.NextDeed = now + TimeSpan.FromSeconds(_random.NextFloat(20f, 60f));

        if (now < colony.NextDeed || PickRipe(colony) is not { } spot)
            return;

        colony.NextDeed = now + TimeSpan.FromSeconds(_random.NextFloat(60f, 120f));
        colony.Brood.RemoveWhere(roach => TerminatingOrDeleted(roach) || _mobStates.IsDead(roach));
        if (colony.Brood.Count < _cfg.GetCVar(DiseaseCVars.StrainsBrood))
            colony.Brood.Add(Spawn(Roach, _map.GridTileToLocal(ent, grid, spot)));
    }
}
