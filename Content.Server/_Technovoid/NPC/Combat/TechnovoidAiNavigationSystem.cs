using System.Numerics;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Physics;
using Content.Shared.Prying.Components;
using Content.Shared.Prying.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.NPC.Combat;

public sealed partial class TechnovoidAiNavigationSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedDoorSystem _doors = default!;
    [Dependency] private PryingSystem _prying = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedMoverController _mover = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const float Step = 0.05f;
    private const float WaypointReach = 0.18f;
    private const float DoorReach = 1.5f;
    private const float StuckSeconds = 3f;
    private const float BodyRadius = 0.3f;
    private const float ClearStep = 0.4f;
    private const int MaxRepaths = 3;
    private const int SearchBudget = 1536;
    private const int SearchSlice = 192;
    private const int SearchLimit = 4096;
    private const int TileCacheLimit = 8192;
    private const int PathCacheLimit = 384;
    private static readonly TimeSpan PathLifetime = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan TileLifetime = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan PryRetry = TimeSpan.FromSeconds(1);
    private static readonly Vector2i[] Sides = { new(1, 0), new(0, 1), new(-1, 0), new(0, -1) };

    private readonly Dictionary<EntityUid, Route> _routes = new();
    private readonly Queue<(EntityUid Uid, Route Route)> _pending = new();
    private readonly Dictionary<(EntityUid Grid, Vector2i Cell), CachedTile> _tiles = new();
    private readonly Dictionary<(EntityUid Grid, Vector2i Start, Vector2 Goal, float Reach, DoorSkills Skills), CachedPath> _paths = new();
    private readonly List<(EntityUid Uid, Route Route)> _steering = new();
    private readonly List<EntityUid> _removed = new();
    private readonly HashSet<EntityUid> _obstacles = new();
    private int _steeringCursor;
    private float _elapsed;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesBefore.Add(typeof(SharedPhysicsSystem));
    }

    public TechnovoidAiNavigationState GetState(EntityUid uid)
    {
        return _routes.TryGetValue(uid, out var route) ? route.State : TechnovoidAiNavigationState.None;
    }

    public void SetGoal(EntityUid uid, EntityUid grid, Vector2 destination, float reach)
    {
        if (!TryComp<TechnovoidAiComponent>(uid, out var ai) || Transform(grid).MapUid is not { } map || !ValidContext(uid, grid, map))
        {
            Stop(uid);
            return;
        }

        var here = LocalPosition(grid, uid);
        var skills = Skills(uid, ai);
        if (_routes.TryGetValue(uid, out var previous) && previous.Grid == grid && previous.Map == map &&
            !previous.Free && previous.Skills == skills && previous.Goal == destination && MathHelper.CloseTo(previous.Reach, reach) &&
            previous.State != TechnovoidAiNavigationState.Blocked &&
            (previous.State != TechnovoidAiNavigationState.Arrived || Vector2.DistanceSquared(here, destination) <= reach * reach))
            return;

        var route = new Route
        {
            Grid = grid,
            Map = map,
            Goal = destination,
            Reach = reach,
            Skills = skills,
            ProgressPosition = here,
            ProgressTime = _timing.CurTime,
            SpriteMoving = previous?.SpriteMoving ?? false,
        };
        _routes[uid] = route;
        if (Vector2.DistanceSquared(here, destination) <= reach * reach)
            route.State = TechnovoidAiNavigationState.Arrived;
        else
            QueuePath(uid, route);
        Input(uid, route);
    }

    public void Lead(EntityUid uid, EntityUid grid, Vector2 heading)
    {
        if (!TryComp<TechnovoidAiComponent>(uid, out var ai) || Transform(grid).MapUid is not { } map || !ValidContext(uid, grid, map))
        {
            Stop(uid);
            return;
        }

        if (!_routes.TryGetValue(uid, out var route) || !route.Free || route.Grid != grid || route.Map != map)
        {
            route = new Route
            {
                Grid = grid,
                Map = map,
                Skills = Skills(uid, ai),
                Free = true,
                SpriteMoving = route?.SpriteMoving ?? false,
            };
            _routes[uid] = route;
        }

        route.Direction = heading;
    }

    public bool IsClear(Entity<MapGridComponent> grid, Vector2 from, Vector2 to)
    {
        var delta = to - from;
        var length = delta.Length();
        if (length < 0.01f)
            return true;

        var along = delta / length;
        var side = new Vector2(-along.Y, along.X) * BodyRadius;
        for (var gone = ClearStep; ; gone += ClearStep)
        {
            var point = from + along * MathF.Min(gone, length);
            if (!IsPassable(grid, point + side) || !IsPassable(grid, point - side))
                return false;

            if (gone >= length)
                return true;
        }
    }

    private bool IsPassable(Entity<MapGridComponent> grid, Vector2 position)
    {
        var tile = GetTile(grid, grid.Comp, Cell(grid, grid.Comp, position));
        if (!tile.Walkable)
            return false;

        foreach (var door in tile.Doors)
        {
            if (!TerminatingOrDeleted(door) && TryComp<DoorComponent>(door, out var state) && !IsOpen(state))
                return false;
        }

        return true;
    }

    public Vector2 CellCenter(Entity<MapGridComponent> grid, Vector2 position)
    {
        return Center(grid, grid.Comp, Cell(grid, grid.Comp, position));
    }

    public void Stop(EntityUid uid)
    {
        if (!_routes.Remove(uid, out var route))
            return;

        route.Direction = Vector2.Zero;
        Input(uid, route);
    }

    public Vector2 LocalPosition(EntityUid grid, EntityUid uid)
    {
        return _transform.ToCoordinates(grid, _transform.GetMapCoordinates(uid)).Position;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _elapsed += frameTime;
        if (_elapsed >= Step)
        {
            _elapsed %= Step;
            _crowdChecks = 0;
            _removed.Clear();
            _steering.Clear();
            foreach (var (uid, route) in _routes)
            {
                _steering.Add((uid, route));
            }

            var count = _steering.Count;
            var first = count == 0 ? 0 : _steeringCursor % count;
            _steeringCursor = count == 0 ? 0 : (first + CrowdChecksPerStep) % count;
            for (var visited = 0; visited < count; visited++)
            {
                var (uid, route) = _steering[(first + visited) % count];
                if (!_routes.TryGetValue(uid, out var active) || active != route)
                    continue;

                if (!ValidContext(uid, route.Grid, route.Map))
                {
                    _removed.Add(uid);
                    continue;
                }

                if (Paused(uid))
                {
                    route.Direction = Vector2.Zero;
                    route.ProgressTime = _timing.CurTime;
                    continue;
                }

                Steer(uid, route);
            }

            foreach (var uid in _removed)
            {
                Stop(uid);
            }

            FindPaths();
            if (_tiles.Count > TileCacheLimit)
                _tiles.Clear();
            if (_paths.Count > PathCacheLimit)
                _paths.Clear();
        }

        foreach (var (uid, route) in _routes)
        {
            Input(uid, route);
        }
    }

    private bool ValidContext(EntityUid uid, EntityUid grid, EntityUid map)
    {
        return !TerminatingOrDeleted(uid) && !TerminatingOrDeleted(grid) && !TerminatingOrDeleted(map) &&
            HasComp<TechnovoidAiComponent>(uid) && !HasComp<ActorComponent>(uid) && _mobs.IsAlive(uid) &&
            HasComp<MapGridComponent>(grid) && Transform(uid).MapUid == map && Transform(grid).MapUid == map;
    }

    private DoorSkills Skills(EntityUid uid, TechnovoidAiComponent ai)
    {
        var pry = TryComp<HTNComponent>(uid, out var htn) &&
            htn.Blackboard.TryGetValue<bool>(NPCBlackboard.NavPry, out var allowed, EntityManager) && allowed;
        return pry && TryComp<PryingComponent>(uid, out var prying) && prying.Enabled
            ? new DoorSkills(ai.CanOpenDoors, true, prying.Force)
            : new DoorSkills(ai.CanOpenDoors, false, false);
    }

    private void Input(EntityUid uid, Route route)
    {
        if (TerminatingOrDeleted(uid) || HasComp<ActorComponent>(uid) || !TryComp<TechnovoidAiComponent>(uid, out var ai) ||
            !TryComp<InputMoverComponent>(uid, out var input))
            return;

        var canSteer = input.CanMove && route.State == TechnovoidAiNavigationState.Moving && !Paused(uid) &&
            ValidContext(uid, route.Grid, route.Map);
        var direction = canSteer ? route.Direction : Vector2.Zero;
        if (direction != Vector2.Zero)
        {
            var worldDirection = _transform.GetWorldRotation(route.Grid).RotateVec(direction);
            direction = (-_mover.GetParentGridAngle(input)).RotateVec(worldDirection);
            if (TryComp<PhysicsComponent>(uid, out var body))
                _physics.WakeBody(uid, body: body);
        }

        input.CurTickWalkMovement = ai.Sprint ? Vector2.Zero : direction;
        input.CurTickSprintMovement = ai.Sprint ? direction : Vector2.Zero;
        input.LastInputTick = _timing.CurTick;
        input.LastInputSubTick = ushort.MaxValue;

        var moving = direction != Vector2.Zero;
        if (route.SpriteMoving == moving)
            return;

        route.SpriteMoving = moving;
        var ev = new SpriteMoveEvent(moving);
        RaiseLocalEvent(uid, ref ev);
    }

    private void Steer(EntityUid uid, Route route)
    {
        if (route.Free)
            return;

        var heading = route.Direction;
        route.Direction = Vector2.Zero;
        if (route.State != TechnovoidAiNavigationState.Moving || !TryComp<MapGridComponent>(route.Grid, out var grid))
            return;

        var now = _timing.CurTime;
        var here = LocalPosition(route.Grid, uid);
        if (Vector2.DistanceSquared(here, route.Goal) <= route.Reach * route.Reach)
        {
            route.State = TechnovoidAiNavigationState.Arrived;
            route.Search = null;
            route.Queued = false;
            return;
        }

        if (SteerYield(uid, route, grid, here))
            return;

        if (Vector2.DistanceSquared(here, route.ProgressPosition) > 0.0225f &&
            Vector2.Dot(here - route.ProgressPosition, heading) > 0.05f)
        {
            route.ProgressPosition = here;
            route.ProgressTime = now;
            route.Repaths = 0;
        }

        if (TryCrowdYield(uid, route, grid, here, heading))
            return;

        if (!route.Queued && (now - route.ProgressTime).TotalSeconds > StuckSeconds)
        {
            if (++route.Repaths >= MaxRepaths)
            {
                Block(route);
                return;
            }

            _tiles.Clear();
            _paths.Clear();
            route.Path = Array.Empty<Vector2i>();
            route.ProgressTime = now;
            QueuePath(uid, route);
        }

        if (route.Queued)
            return;

        if (route.Next == 0 && route.Path.Length > 1 && route.Path[0] == Cell(route.Grid, grid, here) &&
            !Walkable(route, grid, route.Path[0]))
            route.Next = 1;

        while (route.Next < route.Path.Length &&
               Vector2.DistanceSquared(here, Center(route.Grid, grid, route.Path[route.Next])) <= WaypointReach * WaypointReach)
        {
            route.Next++;
        }

        var target = route.Goal;
        if (route.Next < route.Path.Length)
        {
            var cell = route.Path[route.Next];
            if (!Walkable(route, grid, cell))
            {
                if (++route.Repaths >= MaxRepaths)
                {
                    Block(route);
                    return;
                }

                _tiles.Remove((route.Grid, cell));
                _paths.Clear();
                route.Path = Array.Empty<Vector2i>();
                QueuePath(uid, route);
                return;
            }

            if (!OpenDoors(uid, route, grid, here, cell))
                return;

            target = Center(route.Grid, grid, cell);
        }
        else if (!Walkable(route, grid, Cell(route.Grid, grid, route.Goal)))
        {
            Block(route);
            return;
        }

        SteerTo(route, here, target);
    }

    private static void SteerTo(Route route, Vector2 here, Vector2 target)
    {
        var delta = target - here;
        if (delta.LengthSquared() > 0.0001f)
            route.Direction = Vector2.Normalize(delta) * Math.Clamp(delta.Length() / 0.5f, 0.15f, 1f);
    }

    private void QueuePath(EntityUid uid, Route route)
    {
        if (route.Queued || route.State != TechnovoidAiNavigationState.Moving)
            return;

        route.Queued = true;
        route.Search = null;
        route.Direction = Vector2.Zero;
        _pending.Enqueue((uid, route));
    }

    private void FindPaths()
    {
        var budget = SearchBudget;
        var waiting = _pending.Count;
        while (budget > 0 && waiting-- > 0 && _pending.TryDequeue(out var request))
        {
            var (uid, route) = request;
            if (!_routes.TryGetValue(uid, out var active) || active != route || !route.Queued ||
                !ValidContext(uid, route.Grid, route.Map) || !TryComp<MapGridComponent>(route.Grid, out var grid))
                continue;

            var goalCell = Cell(route.Grid, grid, route.Goal);
            if (route.Search == null)
            {
                if (!HasGoalSpace(route, grid, goalCell))
                {
                    Block(route);
                    continue;
                }

                var start = Cell(route.Grid, grid, LocalPosition(route.Grid, uid));
                if (_paths.TryGetValue((route.Grid, start, route.Goal, route.Reach, route.Skills), out var cached) &&
                    cached.Expires > _timing.CurTime)
                {
                    AcceptPath(route, cached.Cells);
                    continue;
                }

                route.Search = new Search { Start = start };
                route.Search.Costs[start] = 0;
                var estimate = Estimate(route, grid, start);
                route.Search.Open.Enqueue(start, (estimate, estimate));
            }

            var search = route.Search;
            var slice = Math.Min(budget, SearchSlice);
            while (slice-- > 0 && search.Open.TryDequeue(out var cell, out _))
            {
                budget--;
                if (!search.Closed.Add(cell))
                    continue;

                if (cell == goalCell || InReach(route, grid, cell))
                {
                    var path = Backtrack(search.Parents, cell);
                    _paths[(route.Grid, search.Start, route.Goal, route.Reach, route.Skills)] =
                        new CachedPath(path, _timing.CurTime + PathLifetime);
                    AcceptPath(route, path);
                    break;
                }

                foreach (var side in Sides)
                {
                    var next = cell + side;
                    if (search.Closed.Contains(next) || !Walkable(route, grid, next))
                        continue;

                    var cost = search.Costs[cell] + 1;
                    if (search.Costs.TryGetValue(next, out var known) && known <= cost)
                        continue;

                    search.Costs[next] = cost;
                    search.Parents[next] = cell;
                    var estimate = Estimate(route, grid, next);
                    search.Open.Enqueue(next, (cost + estimate, estimate));
                }
            }

            if (!route.Queued)
                continue;

            if (search.Open.Count == 0 || search.Closed.Count >= SearchLimit)
                Block(route);
            else
                _pending.Enqueue(request);
        }
    }

    private static Vector2i[] Backtrack(Dictionary<Vector2i, Vector2i> parents, Vector2i cell)
    {
        var cells = new List<Vector2i> { cell };
        while (parents.TryGetValue(cell, out var parent))
        {
            cell = parent;
            cells.Add(cell);
        }

        cells.Reverse();
        return cells.ToArray();
    }

    private float Estimate(Route route, MapGridComponent grid, Vector2i cell)
    {
        return Math.Max(0f, (Vector2.Distance(Center(route.Grid, grid, cell), route.Goal) - route.Reach) / grid.TileSize);
    }

    private bool InReach(Route route, MapGridComponent grid, Vector2i cell)
    {
        return Vector2.DistanceSquared(Center(route.Grid, grid, cell), route.Goal) <= route.Reach * route.Reach;
    }

    private void AcceptPath(Route route, Vector2i[] path)
    {
        route.Path = path;
        route.Next = 0;
        route.Search = null;
        route.Queued = false;
        route.ProgressTime = _timing.CurTime;
    }

    private static void Block(Route route)
    {
        route.State = TechnovoidAiNavigationState.Blocked;
        route.Direction = Vector2.Zero;
        route.Search = null;
        route.Queued = false;
    }

    private bool HasGoalSpace(Route route, MapGridComponent grid, Vector2i goal)
    {
        var radius = (int) MathF.Ceiling(route.Reach / grid.TileSize);
        for (var x = -radius; x <= radius; x++)
        {
            for (var y = -radius; y <= radius; y++)
            {
                var cell = goal + new Vector2i(x, y);
                if ((cell == goal || InReach(route, grid, cell)) && Walkable(route, grid, cell))
                    return true;
            }
        }

        return false;
    }

    private Vector2i Cell(EntityUid gridUid, MapGridComponent grid, Vector2 position)
    {
        return _maps.CoordinatesToTile(gridUid, grid, new EntityCoordinates(gridUid, position));
    }

    private Vector2 Center(EntityUid gridUid, MapGridComponent grid, Vector2i cell)
    {
        return _maps.TileCenterToVector(gridUid, grid, cell);
    }

    public Vector2? GetFreeSpot(Entity<TechnovoidAiComponent> ent, EntityUid gridUid, MapGridComponent grid, Vector2 position)
    {
        var cell = Cell(gridUid, grid, position);
        return Walkable(gridUid, grid, cell, Skills(ent, ent.Comp)) ? Center(gridUid, grid, cell) : null;
    }

    private bool Walkable(Route route, MapGridComponent grid, Vector2i cell)
    {
        return Walkable(route.Grid, grid, cell, route.Skills);
    }

    private bool Walkable(EntityUid gridUid, MapGridComponent grid, Vector2i cell, DoorSkills skills)
    {
        var tile = GetTile(gridUid, grid, cell);
        if (!tile.Walkable)
            return false;

        foreach (var door in tile.Doors)
        {
            if (!CanPass(door, skills))
                return false;
        }

        return true;
    }

    private bool CanPass(EntityUid door, DoorSkills skills)
    {
        if (TerminatingOrDeleted(door) || !TryComp<DoorComponent>(door, out var state) || IsOpen(state))
            return true;

        if (state.State == DoorState.Welded)
            return false;

        if (TryComp<DoorBoltComponent>(door, out var bolts) && bolts.BoltsDown && !skills.Force)
            return false;

        return skills.Open && (state.BumpOpen || state.ClickOpen) || skills.Pry && state.CanPry;
    }

    private static bool IsOpen(DoorComponent state)
    {
        return state.State == DoorState.Open || state.State == DoorState.Opening && state.Partial;
    }

    private CachedTile GetTile(EntityUid gridUid, MapGridComponent grid, Vector2i cell)
    {
        var key = (gridUid, cell);
        if (_tiles.TryGetValue(key, out var cached) && cached.Expires > _timing.CurTime)
            return cached;

        var walkable = _maps.TryGetTileRef(gridUid, grid, cell, out var floor) && !floor.Tile.IsEmpty;
        var doors = new List<EntityUid>();
        if (walkable)
        {
            foreach (var uid in _maps.GetAnchoredEntities(gridUid, grid, cell))
            {
                if (HasComp<DoorComponent>(uid))
                    doors.Add(uid);
            }

            _obstacles.Clear();
            _lookup.GetLocalEntitiesIntersecting(gridUid, cell, _obstacles, flags: LookupFlags.Static, gridComp: grid);
            foreach (var uid in _obstacles)
            {
                if (HasComp<DoorComponent>(uid))
                {
                    if (!doors.Contains(uid))
                        doors.Add(uid);
                }
                else if (TryComp<PhysicsComponent>(uid, out var body) && body.CanCollide &&
                         (body.CollisionLayer & (int) CollisionGroup.MobMask) != 0)
                {
                    walkable = false;
                }
            }
        }

        var result = new CachedTile(walkable, doors.ToArray(), _timing.CurTime + TileLifetime);
        _tiles[key] = result;
        return result;
    }

    private bool OpenDoors(EntityUid uid, Route route, MapGridComponent grid, Vector2 here, Vector2i cell)
    {
        if (Vector2.DistanceSquared(here, Center(route.Grid, grid, cell)) > DoorReach * DoorReach)
            return true;

        var passable = true;
        foreach (var door in GetTile(route.Grid, grid, cell).Doors)
        {
            if (TerminatingOrDeleted(door) || !TryComp<DoorComponent>(door, out var state))
                continue;

            if (state.State == DoorState.Closed && !TryDoor(uid, route, door, state))
            {
                Block(route);
                return false;
            }

            if (!IsOpen(state) || TryComp<PhysicsComponent>(door, out var body) && body.CanCollide)
                passable = false;
        }

        return passable;
    }

    private bool TryDoor(EntityUid uid, Route route, EntityUid door, DoorComponent state)
    {
        var now = _timing.CurTime;
        if (_doAfter.IsRunning(route.PryAttempt))
        {
            route.ProgressTime = now;
            return true;
        }

        if (route.Skills.Open && (state.BumpOpen || state.ClickOpen) && _doors.TryOpen(door, state, uid, quiet: true))
            return true;

        if (!route.Skills.Pry || !state.CanPry)
            return false;

        if (now < route.NextPry)
            return true;

        route.NextPry = now + PryRetry;
        _prying.TryPry(door, uid, out route.PryAttempt, uid);
        return true;
    }
}
