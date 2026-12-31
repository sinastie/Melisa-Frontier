using System.Numerics;
using Content.Shared.Examine;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._Technovoid.NPC.Combat;

public sealed partial class TechnovoidAiCoverSystem : EntitySystem
{
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TechnovoidAiNavigationSystem _navigation = default!;

    private const int CoverRays = 16;
    private const int CoverStart = 2;
    private const int CoverEnd = 10;
    private const float CoverSight = 64f;
    private const float StepLength = 3f;
    private static readonly int[] StepTurns = { 0, 45, -45, 90, -90 };

    public Vector2? FindCover(Entity<TechnovoidAiComponent> ent, Entity<MapGridComponent> grid, EntityUid enemy)
    {
        var here = _navigation.LocalPosition(grid, ent);
        var away = here - _navigation.LocalPosition(grid, enemy);
        var threat = _transform.GetMapCoordinates(enemy);
        for (var step = CoverStart; step <= CoverEnd; step++)
        {
            for (var ray = 0; ray < CoverRays; ray++)
            {
                var direction = new Angle(Math.Tau * ray / CoverRays).ToVec();
                if (Vector2.Dot(direction, away) < 0f ||
                    _navigation.GetFreeSpot(ent, grid, grid.Comp, here + direction * step) is not { } spot)
                    continue;

                var point = _transform.ToMapCoordinates(new EntityCoordinates(grid, spot));
                if (!_examine.InRangeUnOccluded(threat, point, CoverSight, null))
                    return spot;
            }
        }

        return null;
    }

    public Vector2? FindStepAway(Entity<TechnovoidAiComponent> ent, Entity<MapGridComponent> grid, Vector2 enemy)
    {
        var here = _navigation.LocalPosition(grid, ent);
        var away = here - enemy;
        var heading = away.LengthSquared() > 0.01f ? away.ToAngle() : Angle.Zero;
        foreach (var turn in StepTurns)
        {
            var point = here + (heading + Angle.FromDegrees(turn)).ToVec() * StepLength;
            if (_navigation.GetFreeSpot(ent, grid, grid.Comp, point) is { } spot)
                return spot;
        }

        return null;
    }
}
