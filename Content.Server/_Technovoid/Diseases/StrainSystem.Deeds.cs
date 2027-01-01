using System.Linq;
using Content.Server._Mono.NPC.HTN;
using Content.Server.Cargo.Systems;
using Content.Server.Physics.Controllers;
using Content.Server.Power.EntitySystems;
using Content.Shared._Technovoid.Diseases;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Random;

namespace Content.Server._Technovoid.Diseases;

public sealed partial class StrainSystem
{
    [Dependency] private PowerReceiverSystem _receivers = default!;

    private const int Reach = 2;

    private readonly HashSet<EntityUid> _things = new();

    private void InitializeDeeds()
    {
        SubscribeLocalEvent<TechnovoidStrainGridComponent, ComponentShutdown>(OnShipGone);
        SubscribeLocalEvent<TechnovoidStrainGridComponent, TechnovoidPowerTallyEvent>(OnTally);
        SubscribeLocalEvent<TechnovoidPossessedHelmComponent, GetShuttleInputsEvent>(OnSteer, after: [typeof(ShipSteeringSystem)]);
        SubscribeLocalEvent<TechnovoidPossessedHelmComponent, PilotedShuttleRelayedEvent<StartCollideEvent>>(OnRammed);
        SubscribeLocalEvent<TechnovoidChangelingComponent, EntityTerminatingEvent>(OnChangelingGone);
        SubscribeLocalEvent<TechnovoidChangelingComponent, PriceCalculationEvent>(OnChangelingPrice);
    }

    private void Act(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, MapGridComponent grid, TimeSpan now)
    {
        switch (colony.Strain.Deed)
        {
            case StrainDeed.Steer:
                Steer(ent, colony, grid, now);
                break;
            case StrainDeed.Drain:
                Drain(ent, colony, grid);
                break;
            case StrainDeed.Dim:
                Dim(ent, colony, grid);
                Flock(ent, colony, grid);
                break;
            case StrainDeed.Melt:
                Melt(ent, colony, grid, now);
                break;
            case StrainDeed.Swap:
                Swap(ent, colony, grid);
                break;
            case StrainDeed.Haunt:
                Haunt(ent, colony, grid, now);
                break;
            case StrainDeed.Pull:
                Pull(ent, colony, grid);
                break;
            case StrainDeed.Choke:
                Choke(ent, colony);
                break;
            case StrainDeed.Hatch:
                Hatch(ent, colony, grid, now);
                break;
        }
    }

    private void Tend(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, MapGridComponent grid, TimeSpan now)
    {
        colony.Drain = 0f;
        foreach (var (uid, until) in colony.Jammed.ToArray())
        {
            if (now >= until)
                Unjam(colony, uid);
        }

        if (colony.Helm is { } helm && (now >= colony.HelmUntil || !Holds(ent, colony, grid, helm)))
            LetGo(ent, colony);

        foreach (var lamp in colony.Dimmed.ToArray())
        {
            if (TerminatingOrDeleted(lamp) || !Touches(colony, _map.TileIndicesFor(ent, grid, Transform(lamp).Coordinates), Reach))
                Relight(colony, lamp);
        }
    }

    private void Release(EntityUid ship, StrainColony colony)
    {
        foreach (var uid in colony.Jammed.Keys.ToArray())
            Unjam(colony, uid);

        foreach (var lamp in colony.Dimmed.ToArray())
            Relight(colony, lamp);

        foreach (var fake in colony.Swapped)
            Unswap(fake);

        LetGo(ship, colony);
        colony.Swapped.Clear();
        colony.Soaked.Clear();
        colony.Drain = 0f;
    }

    private void OnShipGone(Entity<TechnovoidStrainGridComponent> ent, ref ComponentShutdown args)
    {
        foreach (var colony in ent.Comp.Colonies)
            Release(ent, colony);

        if (!TerminatingOrDeleted(ent))
            RemComp<TechnovoidSickShipComponent>(ent);
    }

    private void Report(Entity<TechnovoidStrainGridComponent> ent)
    {
        var worst = ent.Comp.Colonies.FirstOrDefault(colony => colony.Helm != null) ?? ent.Comp.Colonies.MaxBy(colony => GetForce(colony));
        if (worst == null || !_cfg.GetCVar(DiseaseCVars.StrainsConsoles))
        {
            RemComp<TechnovoidSickShipComponent>(ent);
            return;
        }

        var sick = EnsureComp<TechnovoidSickShipComponent>(ent);
        var force = (byte) Math.Clamp((int) MathF.Round(GetForce(worst) * TechnovoidSickShipComponent.ForceSteps), 0, TechnovoidSickShipComponent.ForceSteps);
        var drain = (int) worst.Drain;
        var taken = HasComp<TechnovoidTakenShuttleComponent>(ent);
        if (sick.Strain == worst.Strain.ID && sick.Force == force && sick.Drain == drain && sick.Taken == taken && sick.Spots.Count == worst.Cells.Count && sick.Spots.All(worst.Cells.ContainsKey))
            return;

        sick.Strain = worst.Strain.ID;
        sick.Force = force;
        sick.Drain = drain;
        sick.Taken = taken;
        sick.Spots = worst.Cells.Keys.ToList();
        Dirty(ent, sick);
    }

    private static float GetForce(StrainColony colony)
    {
        return colony.Cells.Count / (float) colony.Cap * Math.Clamp(1f - colony.Dying, 0f, 1f);
    }

    private static bool Touches(StrainColony colony, Vector2i spot, int range)
    {
        for (var y = -range; y <= range; y++)
        {
            for (var x = -range; x <= range; x++)
            {
                if (IsRipe(colony, spot + new Vector2i(x, y)))
                    return true;
            }
        }

        return false;
    }

    private Vector2i? PickRipe(StrainColony colony)
    {
        var ripe = colony.Cells.Where(pair => pair.Value is { Ripe: true, Wall: false }).Select(pair => pair.Key).ToList();
        return ripe.Count > 0 ? _random.Pick(ripe) : null;
    }
}
