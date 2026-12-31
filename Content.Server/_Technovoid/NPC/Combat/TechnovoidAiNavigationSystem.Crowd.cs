using System.Numerics;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;

namespace Content.Server._Technovoid.NPC.Combat;

public sealed partial class TechnovoidAiNavigationSystem
{
    private const int CrowdChecksPerStep = 4;
    private const int YieldSearchCells = 48;
    private const float CrowdRange = 4f;

    private readonly HashSet<EntityUid> _crowdEntities = new();
    private readonly Dictionary<EntityUid, Vector2> _crowdPositions = new();
    private int _crowdChecks;

    private bool SteerYield(EntityUid uid, Route route, MapGridComponent grid, Vector2 here)
    {
        if (route.YieldPath.Length == 0)
            return false;

        var now = _timing.CurTime;
        while (route.YieldNext < route.YieldPath.Length &&
               Vector2.DistanceSquared(here, Center(route.Grid, grid, route.YieldPath[route.YieldNext])) <= 0.0256f)
        {
            route.YieldNext++;
        }

        var reached = route.YieldNext >= route.YieldPath.Length;
        var passed = route.YieldTo is not { } other || TerminatingOrDeleted(other) || Transform(other).MapUid != route.Map ||
            Vector2.DistanceSquared(here, LocalPosition(route.Grid, other)) > 4f;
        if (now >= route.YieldUntil || reached && now >= route.YieldHoldUntil && passed)
        {
            route.YieldPath = Array.Empty<Vector2i>();
            route.YieldTo = null;
            route.Path = Array.Empty<Vector2i>();
            route.ProgressPosition = here;
            route.ProgressTime = now;
            route.Repaths = 0;
            route.CrowdProbeAt = now + TimeSpan.FromSeconds(1);
            QueuePath(uid, route);
            return true;
        }

        if (reached)
            return true;

        var cell = route.YieldPath[route.YieldNext];
        if (Walkable(route, grid, cell) && OpenDoors(uid, route, grid, here, cell))
            SteerTo(route, here, Center(route.Grid, grid, cell));
        return true;
    }

    private bool TryCrowdYield(EntityUid uid, Route route, MapGridComponent grid, Vector2 here, Vector2 heading)
    {
        var now = _timing.CurTime;
        if (route.Queued || now < route.CrowdProbeAt || (now - route.ProgressTime).TotalSeconds < 0.65 ||
            _crowdChecks >= CrowdChecksPerStep)
            return false;

        route.CrowdProbeAt = now + TimeSpan.FromSeconds(0.5);
        _crowdChecks++;
        if (heading.LengthSquared() < 0.01f)
            heading = route.Goal - here;
        if (heading.LengthSquared() < 0.01f)
            return false;

        heading = Vector2.Normalize(heading);
        if (FindBlocker(uid, route, here, heading) is not { } blocker)
            return false;

        if (_routes.TryGetValue(blocker, out var other) && other.State == TechnovoidAiNavigationState.Moving &&
            (other.YieldPath.Length > 0 && now < other.YieldUntil || blocker.Id > uid.Id))
            return false;

        if (FindYieldPath(route, grid, here, heading) is not { } path)
            return false;

        route.YieldPath = path;
        route.YieldNext = 1;
        route.YieldTo = blocker;
        route.YieldUntil = now + TimeSpan.FromSeconds(4);
        route.YieldHoldUntil = now + TimeSpan.FromSeconds(1);
        return SteerYield(uid, route, grid, here);
    }

    private EntityUid? FindBlocker(EntityUid uid, Route route, Vector2 here, Vector2 heading)
    {
        _crowdEntities.Clear();
        _crowdPositions.Clear();
        _lookup.GetLocalEntitiesIntersecting(route.Grid,
            new Box2(here - new Vector2(CrowdRange), here + new Vector2(CrowdRange)), _crowdEntities, flags: LookupFlags.Dynamic);

        EntityUid? blocker = null;
        var closest = 2.25f;
        foreach (var other in _crowdEntities)
        {
            if (other == uid || !_mobs.IsAlive(other) || !HasComp<TechnovoidAiComponent>(other) ||
                Transform(other).MapUid != route.Map || !TryComp<PhysicsComponent>(other, out var body) || !body.CanCollide)
                continue;

            var position = LocalPosition(route.Grid, other);
            _crowdPositions[other] = position;
            var delta = position - here;
            var distance = delta.LengthSquared();
            if (Vector2.Dot(delta, heading) < -0.2f || Offside(delta, heading) > 0.8f ||
                Vector2.DistanceSquared(position, route.Goal) <= (route.Reach + 0.6f) * (route.Reach + 0.6f))
                continue;

            if (distance >= closest)
                continue;

            blocker = other;
            closest = distance;
        }

        return blocker;
    }

    private Vector2i[]? FindYieldPath(Route route, MapGridComponent grid, Vector2 here, Vector2 heading)
    {
        var start = Cell(route.Grid, grid, here);
        var queue = new Queue<Vector2i>();
        var parents = new Dictionary<Vector2i, Vector2i>();
        var visited = new HashSet<Vector2i> { start };
        queue.Enqueue(start);
        while (queue.TryDequeue(out var cell) && visited.Count <= YieldSearchCells)
        {
            var delta = Center(route.Grid, grid, cell) - here;
            if (cell != start && Offside(delta, heading) >= 0.85f && Vector2.Dot(delta, heading) <= 0.25f)
                return Backtrack(parents, cell);

            foreach (var side in Sides)
            {
                var next = cell + side;
                if (visited.Count >= YieldSearchCells || visited.Contains(next) ||
                    Math.Abs(next.X - start.X) + Math.Abs(next.Y - start.Y) > 4 || !Walkable(route, grid, next) ||
                    IsOccupied(Center(route.Grid, grid, next)))
                    continue;

                visited.Add(next);
                parents[next] = cell;
                queue.Enqueue(next);
            }
        }

        return null;
    }

    private bool IsOccupied(Vector2 position)
    {
        foreach (var person in _crowdPositions.Values)
        {
            if (Vector2.DistanceSquared(person, position) < 0.64f)
                return true;
        }

        return false;
    }

    private static float Offside(Vector2 delta, Vector2 heading)
    {
        return MathF.Abs(delta.X * heading.Y - delta.Y * heading.X);
    }
}
