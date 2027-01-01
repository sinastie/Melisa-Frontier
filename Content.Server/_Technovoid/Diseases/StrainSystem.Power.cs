using System.Linq;
using Content.Server.Atmos.Piping.Unary.Components;
using Content.Server.Hands.Systems;
using Content.Server.Light.EntitySystems;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Power.SMES;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Light.Components;
using Content.Shared.Power.Components;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server._Technovoid.Diseases;

public sealed partial class StrainSystem
{
    [Dependency] private BatterySystem _batteries = default!;
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private PoweredLightSystem _lights = default!;

    private const float KeptCharge = 0.25f;
    private const float DimChance = 0.35f;
    private const float FlockChance = 0.15f;

    private void Drain(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, MapGridComponent grid)
    {
        var supply = 0f;
        var sources = EntityQueryEnumerator<PowerSupplierComponent, TransformComponent>();
        while (sources.MoveNext(out _, out var source, out var xform))
        {
            if (xform.GridUid == ent.Owner)
                supply += source.CurrentSupply;
        }

        var seconds = (float) Step.TotalSeconds;
        var budget = supply * seconds * Math.Clamp(_cfg.GetCVar(DiseaseCVars.StrainsDrain), 0f, 0.9f) * GetForce(colony);
        var taken = 0f;
        var batteries = EntityQueryEnumerator<PowerNetworkBatteryComponent, BatteryComponent, TransformComponent>();
        while (batteries.MoveNext(out var uid, out _, out var battery, out var xform))
        {
            if (xform.GridUid != ent.Owner
                || !HasComp<ApcComponent>(uid) && !HasComp<SmesComponent>(uid)
                || !Touches(colony, _map.TileIndicesFor(ent, grid, xform.Coordinates), Reach))
            {
                continue;
            }

            var gulp = MathF.Min(budget - taken, battery.CurrentCharge - battery.MaxCharge * KeptCharge);
            if (gulp <= 0f)
                continue;

            _batteries.ChangeCharge(uid, -gulp, battery);
            taken += gulp;
        }

        colony.Drain = taken / seconds;
    }

    private void OnTally(Entity<TechnovoidStrainGridComponent> ent, ref TechnovoidPowerTallyEvent args)
    {
        foreach (var colony in ent.Comp.Colonies)
        {
            args.Battery += colony.Drain;
            args.Load += colony.Drain;
            args.Rogue |= colony.Drain > 0f && GetForce(colony) > 0.5f;
        }
    }

    private void Dim(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, MapGridComponent grid)
    {
        if (!_random.Prob(DimChance))
            return;

        var all = 0;
        var near = new List<Entity<PoweredLightComponent>>();
        var query = EntityQueryEnumerator<PoweredLightComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var light, out var xform))
        {
            if (xform.GridUid != ent.Owner)
                continue;

            all++;
            if (light.On && !colony.Dimmed.Contains(uid) && Touches(colony, _map.TileIndicesFor(ent, grid, xform.Coordinates), Reach))
                near.Add((uid, light));
        }

        if (near.Count == 0 || (colony.Dimmed.Count + 1) * 3 > all * 2)
            return;

        var lamp = _random.Pick(near);
        colony.Dimmed.Add(lamp);
        _lights.SetState(lamp, false, lamp.Comp);
    }

    private void Relight(StrainColony colony, EntityUid lamp)
    {
        colony.Dimmed.Remove(lamp);
        if (!TerminatingOrDeleted(lamp))
            _lights.SetState(lamp, true);
    }

    private void Flock(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, MapGridComponent grid)
    {
        if (colony.Cells.Count >= colony.Cap || !_random.Prob(FlockChance))
            return;

        foreach (var session in Filter.Empty().AddInGrid(ent, EntityManager).Recipients)
        {
            if (session.AttachedEntity is not { } player || !_hands.EnumerateHeld(player).Any(held => TryComp<HandheldLightComponent>(held, out var torch) && torch.Activated))
                continue;

            var spot = _map.TileIndicesFor(ent, grid, Transform(player).Coordinates) + _random.Pick(Sides);
            if (!IsFree(colony, spot) || Survey((ent.Owner, grid), colony, spot) is not { Can: true, Wall: false })
                continue;

            if (!colony.Cells.Any(pair => pair.Value.Ripe && (pair.Key - spot).LengthSquared <= HopRange * HopRange && IsOpen((ent.Owner, grid), pair.Key, spot)))
                continue;

            Sprout(ent, colony, grid, spot);
            return;
        }
    }

    private bool IsStarved(EntityUid ship, StrainColony colony)
    {
        return colony.Strain.Deed == StrainDeed.Choke ? IsSealed(ship, colony) : !HasPower(ship);
    }

    private bool HasPower(EntityUid ship)
    {
        var query = EntityQueryEnumerator<ApcComponent, BatteryComponent, TransformComponent>();
        while (query.MoveNext(out _, out var apc, out var battery, out var xform))
        {
            if (xform.GridUid == ship && apc.MainBreakerEnabled && battery.CurrentCharge > 1f)
                return true;
        }

        return false;
    }

    private bool IsSealed(EntityUid ship, StrainColony colony)
    {
        if (!TryComp<MapGridComponent>(ship, out var grid))
            return false;

        var found = false;
        foreach (var spot in colony.Cells.Keys)
        {
            foreach (var side in Sides)
            {
                var anchored = _map.GetAnchoredEntities(ship, grid, spot + side);
                while (anchored.MoveNext(out var uid))
                {
                    if (!HasComp<GasVentPumpComponent>(uid) && !HasComp<GasVentScrubberComponent>(uid))
                        continue;

                    if (!_welds.IsWelded(uid.Value))
                        return false;

                    found = true;
                }
            }
        }

        return found;
    }
}
