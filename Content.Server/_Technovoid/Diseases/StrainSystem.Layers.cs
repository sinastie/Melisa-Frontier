using System.Linq;
using Content.Server.SubFloor;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.SubFloor;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;
using Robust.Shared.Spawners;

namespace Content.Server._Technovoid.Diseases;

public sealed partial class StrainSystem
{
    [Dependency] private MetaDataSystem _names = default!;
    [Dependency] private SubFloorHideSystem _floors = default!;

    private const float SeepMinutes = 5f;
    private const float SeepFrom = 0.4f;
    private const float FirstSurface = 0.05f;
    private const float SpareChance = 0.25f;
    private const float SparedGrowth = 0.3f;
    private const float ThinMoles = 12f;
    private const float CoverHolds = 3f;
    private const float StainSeconds = 1200f;
    private static readonly TimeSpan CharTime = TimeSpan.FromSeconds(90);

    private void Seep(Entity<MapGridComponent> ship, StrainColony colony, float minutes)
    {
        if (colony.Strain.Buried)
            return;

        foreach (var (spot, cell) in colony.Cells)
        {
            if (cell.Wall)
                continue;

            if (!_floors.HasFloorCover(ship, ship.Comp, spot))
            {
                if (cell.Surface > 0f)
                    Sink(cell, 0f);

                continue;
            }

            if (cell.Surface > 0f)
            {
                cell.Surface = MathF.Min(1f, cell.Surface + minutes / SeepMinutes);
                continue;
            }

            if (!cell.Ripe)
                continue;

            if (cell.Wait <= 0f)
            {
                if (cell.Parent == null)
                    cell.Wait = _random.NextFloat(2.5f, 5f);
                else if (cell.Weak && IsNearShown(ship, colony, spot))
                    cell.Wait = _random.NextFloat(1f, 5f);

                continue;
            }

            cell.Wait -= minutes;
            if (cell.Wait > 0f)
                continue;

            cell.Surface = FirstSurface;
            RemComp<SubFloorHideComponent>(cell.Uid);
        }
    }

    private bool IsNearShown(Entity<MapGridComponent> ship, StrainColony colony, Vector2i spot)
    {
        for (var y = -Reach; y <= Reach; y++)
        {
            for (var x = -Reach; x <= Reach; x++)
            {
                if (Shows(ship, colony, spot + new Vector2i(x, y)))
                    return true;
            }
        }

        return false;
    }

    private bool Shows(Entity<MapGridComponent> ship, StrainColony colony, Vector2i spot)
    {
        return colony.Cells.TryGetValue(spot, out var cell)
               && !cell.Wall
               && (cell.Surface >= SeepFrom || !_floors.HasFloorCover(ship, ship.Comp, spot));
    }

    private void Sink(StrainCell cell, float wait)
    {
        cell.Surface = 0f;
        cell.Wait = wait;
        EnsureComp<SubFloorHideComponent>(cell.Uid);
    }

    private bool IsOverTile(Entity<MapGridComponent> ship, Vector2i spot, StrainCell cell)
    {
        return !cell.Wall && _floors.HasFloorCover(ship, ship.Comp, spot);
    }

    private void Scorch(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, MapGridComponent grid, Vector2i spot, StrainCell cell)
    {
        cell.Fire = 0f;
        if (!IsOverTile((ent.Owner, grid), spot, cell) || !_random.Prob(SpareChance))
        {
            RemoveCell(ent, colony, spot, true);
            return;
        }

        cell.Growth = MathF.Min(cell.Growth, SparedGrowth);
        cell.Charred = _timing.CurTime + CharTime;
        Sink(cell, 0f);
    }

    private void Parch(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony)
    {
        if (colony.Strain.Vacuum <= 0f)
            return;

        var step = (float) Step.TotalMinutes / colony.Strain.Vacuum;
        var gasping = false;
        foreach (var (spot, cell) in colony.Cells.ToArray())
        {
            if (!IsAirless(ent, spot, cell.Wall))
            {
                cell.Parch = MathF.Max(0f, cell.Parch - step);
                continue;
            }

            gasping = true;
            var covered = IsCovered(cell.Uid);
            cell.Parch += covered ? step / CoverHolds : step;
            if (cell.Parch >= 1f)
                RemoveCell(ent, colony, spot, true, colony.Strain.Stains && !covered);
        }

        if (gasping && !colony.Gasping)
            TellCrew(ent, $"technovoid-strain-{colony.Strain.Key}-vacuum");

        if (gasping || colony.Gasping)
            Sync(ent, colony);

        colony.Gasping = gasping;
    }

    private bool IsAirless(EntityUid ship, Vector2i spot, bool wall)
    {
        var map = Transform(ship).MapUid;
        return wall ? Sides.All(side => IsThin(spot + side)) : IsThin(spot);

        bool IsThin(Vector2i at)
        {
            return _atmos.GetTileMixture(ship, map, at) is not { } air || air.TotalMoles < ThinMoles;
        }
    }

    private void Stain(EntityUid uid)
    {
        if (!TryComp<TechnovoidBlightComponent>(uid, out var blight) || !_prototypes.TryIndex(blight.Strain, out var strain))
            return;

        blight.Stale = true;
        blight.Burning = false;
        blight.Dry = TechnovoidBlightComponent.DrySteps;
        Dirty(uid, blight);
        _names.SetEntityName(uid, strain.Line("stain"));
        _names.SetEntityDescription(uid, strain.Line("stain-desc"));
        EnsureComp<TimedDespawnComponent>(uid).Lifetime = StainSeconds;
    }
}
