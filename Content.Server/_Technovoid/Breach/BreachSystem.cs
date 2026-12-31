using System.Numerics;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Construction;
using Content.Server.Destructible;
using Content.Shared._Technovoid.Breach;
using Content.Shared._LuaM.CCVar;
using Content.Shared.Damage;
using Content.Shared.Destructible;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.Breach;

public sealed partial class BreachSystem : EntitySystem
{
    [Dependency] private AirtightSystem _airtight = default!;
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private DestructibleSystem _destructible = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private FixtureSystem _fixtures = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private OccluderSystem _occluder = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const int BreaksPerTick = 14;
    private const int MarksPerTick = 40;
    private const int MaxHoles = 12;
    private const int MaxMarks = 6;
    private const int MinCells = 7;
    private const int SightCells = 18;
    private const int TieCells = 2;
    private const float MarkShare = 0.04f;
    private const float WornShare = 0.6f;
    private const float SparedShare = 0.8f;
    private const float PatchedShare = 0.3f;
    private const float TinyRadius = 0.22f;
    private const float MaxRadius = 1.35f;
    private const float BreathInterval = 0.5f;
    private const float LowPressure = 5f;
    private const float HighPressure = 8f;
    private const float FullPressure = 101f;
    private static readonly TimeSpan Memory = TimeSpan.FromSeconds(3);
    private static readonly ProtoId<ToolQualityPrototype> Welding = "Welding";
    private static readonly SoundSpecifier FallSound = new SoundCollectionSpecifier("MetalSlam");
    private static readonly Vector2i[] Sides = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];

    private readonly List<Center> _centers = new();
    private readonly HashSet<EntityUid> _touched = new();
    private readonly HashSet<EntityUid> _fallen = new();
    private readonly HashSet<EntityUid> _opened = new();
    private EntityQuery<AirtightComponent> _airtights;
    private EntityQuery<FixturesComponent> _shapes;
    private EntityQuery<TechnovoidBreachableComponent> _walls;
    private EntityQuery<TechnovoidBreachComponent> _breaches;
    private EntityQuery<MapGridComponent> _grids;
    private Impact? _impact;
    private float _breath;
    private int _breaks;
    private int _marks;
    private bool _enabled;

    private readonly record struct Impact(MapCoordinates Origin, Vector2 Velocity, bool Shell);

    private readonly record struct Center(MapCoordinates Origin, EntityUid Grid, Vector2 Position, float Radius, TimeSpan Time);

    private readonly record struct Face(EntityUid Grid, MapGridComponent Map, Vector2i Tile, Vector2i Axis, Vector2 Direction, float Lateral);

    public MapCoordinates? Blast => _impact is { Shell: false } impact && impact.Velocity == Vector2.Zero ? impact.Origin : null;

    public override void Initialize()
    {
        base.Initialize();

        _airtights = GetEntityQuery<AirtightComponent>();
        _shapes = GetEntityQuery<FixturesComponent>();
        _walls = GetEntityQuery<TechnovoidBreachableComponent>();
        _breaches = GetEntityQuery<TechnovoidBreachComponent>();
        _grids = GetEntityQuery<MapGridComponent>();
        SubscribeLocalEvent<TechnovoidBreachComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<TechnovoidBreachComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<TechnovoidBreachComponent, InteractUsingEvent>(OnInteractUsing, before: [typeof(ConstructionSystem)]);
        SubscribeLocalEvent<TechnovoidBreachComponent, BreachPatchDoAfterEvent>(OnPatched);
        SubscribeLocalEvent<TechnovoidBreakableGlassComponent, DestructionEventArgs>(OnGlassDestroyed);
        Subs.CVar(_cfg, LuaMCVars.WallBreaches, value => _enabled = value, true);
    }

    public void Begin(MapCoordinates epicenter)
    {
        _impact = new Impact(epicenter, Vector2.Zero, false);
    }

    public void Begin(MapCoordinates point, Vector2 velocity)
    {
        _impact = new Impact(point, velocity, true);
    }

    public void End()
    {
        _impact = null;
    }

    public bool Absorb(EntityUid uid, DestructibleComponent destructible, DamageChangedEvent args)
    {
        if (!_enabled
            || _impact is not { } impact
            || !args.DamageIncreased
            || args.DamageDelta == null
            || !Breachable(uid)
            || TerminatingOrDeleted(uid))
            return false;

        var limit = _destructible.DestroyedAt(uid, destructible).Float();
        var total = args.Damageable.TotalDamage.Float();
        var hit = args.DamageDelta.GetTotal().Float();
        if (limit <= 0f || limit > 1000000f || !TryFace(uid, impact, out var face))
            return false;

        if (total < limit)
        {
            if (hit >= limit * MarkShare)
                Mark(uid, impact, face, hit / limit);

            return false;
        }

        if (!impact.Shell)
        {
            var spot = face.Tile + new Vector2(0.5f, 0.5f);
            foreach (var center in _centers)
            {
                if (center.Grid != face.Grid
                    || center.Origin.MapId != impact.Origin.MapId
                    || Vector2.DistanceSquared(center.Origin.Position, impact.Origin.Position) > 0.01f
                    || Vector2.Distance(center.Position, spot) > 0.9f + center.Radius * 0.55f)
                    continue;

                Wear(uid, args.Damageable, limit * SparedShare);
                return true;
            }
        }

        if (_breaks <= 0)
            return false;

        _breaks--;
        Break(impact, face, limit, total, hit);
        if (!Gone(uid))
            Wear(uid, args.Damageable, limit * WornShare);

        return true;
    }

    private void Wear(EntityUid uid, DamageableComponent damageable, float target)
    {
        var total = damageable.TotalDamage.Float();
        if (total > target)
            _damageable.SetDamage(uid, damageable, damageable.Damage * (target / total));
    }

    private bool TryFace(EntityUid uid, Impact impact, out Face face)
    {
        face = default;
        var xform = Transform(uid);
        if (!xform.Anchored || xform.GridUid is not { } gridUid || !_grids.TryComp(gridUid, out var grid) || xform.MapID != impact.Origin.MapId)
            return false;

        var tile = _maps.TileIndicesFor(gridUid, grid, xform.Coordinates);
        var center = tile + new Vector2(0.5f, 0.5f);
        var inverse = _transform.GetInvWorldMatrix(gridUid);
        var origin = Vector2.Transform(impact.Origin.Position, inverse) / grid.TileSize;
        var aim = impact.Shell ? Vector2.TransformNormal(impact.Velocity, inverse) : center - origin;
        if (aim.LengthSquared() < 0.0001f)
            aim = _random.NextAngle().ToVec();

        aim = Vector2.Normalize(aim);
        var axis = Vector2i.Zero;
        var best = 0f;
        foreach (var side in Sides)
        {
            var match = Vector2.Dot(side, aim);
            if (TryWall(gridUid, grid, tile - side, out _))
                match -= 0.8f;

            if (axis != Vector2i.Zero && match <= best)
                continue;

            best = match;
            axis = side;
        }

        var normal = (Vector2) axis;
        var tangent = new Vector2(-normal.Y, normal.X);
        var tilt = Math.Clamp(Vector2.Dot(aim, tangent), -1f, 1f) * (impact.Shell ? 0.5f : 0.22f);
        var lateral = Math.Clamp(Vector2.Dot(origin - center, tangent), -0.36f, 0.36f);
        face = new Face(gridUid, grid, tile, axis, Vector2.Normalize(normal + tangent * tilt), lateral);
        return true;
    }

    private bool Gone(EntityUid uid)
    {
        return _fallen.Contains(uid) || TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid);
    }

    private bool Breachable(EntityUid uid)
    {
        if (!_walls.HasComp(uid))
            return false;

        if (_breaches.HasComp(uid))
            return true;

        if (!_shapes.TryComp(uid, out var fixtures))
            return false;

        foreach (var fixture in fixtures.Fixtures.Values)
        {
            if (fixture.Shape is PolygonShape { VertexCount: not 4 })
                return false;
        }

        return fixtures.FixtureCount > 0;
    }

    private static Vector2i Whole(Vector2 vector)
    {
        return new Vector2i((int) MathF.Round(vector.X), (int) MathF.Round(vector.Y));
    }

    private bool TryWall(EntityUid gridUid, MapGridComponent grid, Vector2i tile, out EntityUid wall)
    {
        var anchored = _maps.GetAnchoredEntitiesEnumerator(gridUid, grid, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (!Breachable(uid.Value) || Gone(uid.Value))
                continue;

            wall = uid.Value;
            return true;
        }

        wall = default;
        return false;
    }

    private void Mark(EntityUid uid, Impact impact, Face face, float share)
    {
        if (_marks <= 0 || !_random.Prob(Math.Clamp(share * 5f, 0.15f, 1f)))
            return;

        var marks = 0;
        var big = false;
        if (_breaches.TryComp(uid, out var breach))
        {
            foreach (var hole in breach.Holes)
            {
                if (!hole.Has(BreachFlags.Skin))
                    continue;

                marks++;
                big |= hole.Has(BreachFlags.Big);
            }
        }

        if (marks >= MaxMarks)
            return;

        _marks--;
        big = !big && share > 0.3f && !impact.Shell;
        var small = _random.NextFloat();
        var radius = big ? _random.NextFloat(0.26f, 0.36f) : 0.06f + small * small * 0.17f;
        var tangent = new Vector2(-face.Axis.Y, face.Axis.X);
        var lateral = impact.Shell
            ? face.Lateral
            : Math.Clamp(face.Lateral * (big ? 1f : 0f) + _random.NextFloat(-0.42f, 0.42f) * (big ? 0.4f : 1f), -0.42f, 0.42f);
        var depth = big ? 0.5f : impact.Shell ? _random.NextFloat(0.08f, 0.24f) : _random.NextFloat(0.14f, 0.82f);
        Cut(face, new BreachHole
        {
            Position = face.Tile + new Vector2(0.5f, 0.5f) + (Vector2) face.Axis * (depth - 0.5f) + tangent * lateral,
            Direction = face.Direction,
            Length = 1f,
            Near = radius,
            Far = radius,
            Seed = _random.NextFloat(1f, 41f),
            Soot = big ? 0.75f : 0.5f,
            Flags = BreachFlags.Skin | (big ? BreachFlags.Big : BreachFlags.None) | (impact.Shell ? BreachFlags.None : BreachFlags.Hot),
            Time = _timing.CurTime,
        });
        _touched.Clear();
    }

    private void Break(Impact impact, Face face, float limit, float total, float hit)
    {
        var over = MathF.Max(1f, total / limit);
        var radius = impact.Shell
            ? Math.Clamp(0.07f + 0.006f * MathF.Sqrt(hit), 0.12f, 0.46f)
            : 0.36f * MathF.Cbrt(over) * Math.Clamp(2.2f * hit / limit, 0.42f, 1f);
        radius = MathF.Min(MaxRadius, radius * _random.NextFloat(0.9f, 1.12f));

        var depth = 1 + (over >= 3f ? 1 : 0) + (over >= 9f ? 1 : 0);
        if (TryWall(face.Grid, face.Map, face.Tile, out var first) && _breaches.TryComp(first, out var worn))
            depth += Math.Min(2, worn.Cuts);

        var thick = 1;
        while (thick < depth && TryWall(face.Grid, face.Map, face.Tile + face.Axis * thick, out _))
            thick++;

        var through = !TryWall(face.Grid, face.Map, face.Tile + face.Axis * thick, out _);
        var tiny = radius < TinyRadius;
        var normal = (Vector2) face.Axis;
        var tangent = new Vector2(-normal.Y, normal.X);
        var start = face.Tile + new Vector2(0.5f, 0.5f) + tangent * face.Lateral;
        var center = start + normal * ((thick - 1) * 0.5f);
        var near = radius * _random.NextFloat(0.86f, 1.14f);
        var far = radius * _random.NextFloat(0.86f, 1.14f);
        if (!tiny)
        {
            near = Snap(face, center, -tangent, near, radius);
            far = Snap(face, center, tangent, far, radius);
        }

        Cut(face, new BreachHole
        {
            Position = center,
            Direction = face.Direction,
            Length = thick,
            Near = near,
            Far = far,
            Seed = _random.NextFloat(2f, 52f),
            Soot = 0.55f + MathF.Min(1f, radius) * 0.55f,
            Flags = (tiny ? BreachFlags.Tiny : BreachFlags.None)
                | (through ? BreachFlags.Through : BreachFlags.None)
                | (impact.Shell ? BreachFlags.None : BreachFlags.Hot),
            Time = _timing.CurTime,
        });

        if (!impact.Shell)
            _centers.Add(new Center(impact.Origin, face.Grid, face.Tile + new Vector2(0.5f, 0.5f), radius, _timing.CurTime));

        if (TryWall(face.Grid, face.Map, face.Tile, out first) && _breaches.TryComp(first, out worn))
            worn.Cuts++;

        Settle(face.Grid, face.Map);
    }

    private float Snap(Face face, Vector2 center, Vector2 way, float extent, float radius)
    {
        var edge = center + way * extent;
        var tile = edge.Floored();
        if (!TryWall(face.Grid, face.Map, tile, out _))
            return extent;

        var step = Whole(way);
        var value = step.X != 0 ? edge.X : edge.Y;
        var left = step.X + step.Y > 0 ? MathF.Ceiling(value) - value : value - MathF.Floor(value);
        if (left < 0.3f)
        {
            if (extent > 0.32f && radius < 0.55f)
                return extent - (0.3f - left);

            return extent + left + (TryWall(face.Grid, face.Map, tile + step, out _) ? 0.2f : 0.1f);
        }

        return 1f - left < 0.18f && extent > 0.45f ? extent + 0.18f - (1f - left) : extent;
    }

    private void Cut(Face face, BreachHole hole)
    {
        _touched.Clear();
        var reach = BreachShape.Reach(hole);
        var from = (hole.Position - new Vector2(reach, reach)).Floored();
        var to = (hole.Position + new Vector2(reach, reach)).Floored();
        for (var y = from.Y; y <= to.Y; y++)
        {
            for (var x = from.X; x <= to.X; x++)
            {
                var tile = new Vector2i(x, y);
                var closest = Vector2.Clamp(hole.Position, tile, tile + Vector2.One);
                if (Vector2.DistanceSquared(closest, hole.Position) > reach * reach || !TryWall(face.Grid, face.Map, tile, out var wall))
                    continue;

                var turn = -Transform(wall).LocalRotation;
                var local = hole;
                local.Position = turn.RotateVec(hole.Position - (tile + new Vector2(0.5f, 0.5f)));
                local.Direction = turn.RotateVec(hole.Direction);
                var breach = EnsureComp<TechnovoidBreachComponent>(wall);
                Trim(breach.Holes);
                breach.Holes.Add(local);
                Dirty(wall, breach);
                if (hole.Cuts)
                    _touched.Add(wall);
            }
        }
    }

    private static void Trim(List<BreachHole> holes)
    {
        if (holes.Count < MaxHoles)
            return;

        for (var i = 0; i < holes.Count; i++)
        {
            if (holes[i].Cuts)
                continue;

            holes.RemoveAt(i);
            return;
        }

        holes.RemoveAt(0);
    }

    private void Settle(EntityUid gridUid, MapGridComponent grid)
    {
        _fallen.Clear();
        foreach (var uid in _touched)
        {
            var breach = Comp<TechnovoidBreachComponent>(uid);
            breach.Solid &= BreachShape.Solid(breach.Holes);
        }

        for (var pass = 0; pass < 3; pass++)
        {
            var before = _fallen.Count;
            foreach (var uid in _touched)
            {
                if (!_fallen.Contains(uid) && !Holds(uid, gridUid, grid))
                    _fallen.Add(uid);
            }

            if (_fallen.Count == before)
                break;
        }

        foreach (var uid in _touched)
        {
            if (_fallen.Contains(uid))
            {
                _audio.PlayPvs(FallSound, Transform(uid).Coordinates);
                QueueDel(uid);
                continue;
            }

            if (Comp<TechnovoidBreachComponent>(uid).Solid != ulong.MaxValue)
                _opened.Add(uid);
        }

        _touched.Clear();
        _fallen.Clear();
    }

    private bool Holds(EntityUid uid, EntityUid gridUid, MapGridComponent grid)
    {
        var solid = Comp<TechnovoidBreachComponent>(uid).Solid;
        if (solid == ulong.MaxValue)
            return true;

        if (BitOperations.PopCount(solid) < MinCells)
            return false;

        var xform = Transform(uid);
        var tile = _maps.TileIndicesFor(gridUid, grid, xform.Coordinates);
        foreach (var side in Sides)
        {
            var cells = 0;
            for (var i = 0; i < BreachShape.Cells; i++)
            {
                var column = side.X > 0 ? BreachShape.Cells - 1 : side.X < 0 ? 0 : i;
                var row = side.Y > 0 ? BreachShape.Cells - 1 : side.Y < 0 ? 0 : i;
                if ((solid & (1UL << (row * BreachShape.Cells + column))) != 0)
                    cells++;
            }

            if (cells < TieCells)
                continue;

            var next = tile + Whole(xform.LocalRotation.RotateVec(side));
            var anchored = _maps.GetAnchoredEntitiesEnumerator(gridUid, grid, next);
            while (anchored.MoveNext(out var other))
            {
                if (_airtights.HasComp(other.Value) && !Gone(other.Value))
                    return true;
            }
        }

        return false;
    }
}
