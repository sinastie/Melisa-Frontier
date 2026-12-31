using System.Numerics;
using Content.Shared._LuaM.CCVar;
using Content.Shared._LuaM.Fluids;
using Content.Shared._LuaM.Gore;
using Content.Shared.CCVar;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Content.Shared.Physics;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Content.Shared._Technovoid.Fluids;
using Content.Shared._Technovoid.Gore;

namespace Content.Client._Technovoid.Fluids.Liquid;

public sealed partial class LiquidSystem : EntitySystem
{
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transforms = default!;

    private const float MaxStep = 0.05f;
    private const float ViewRange = 18f;
    private const float CellTime = 0.4f;
    private const float SweepInterval = 1f;
    private const float LookInterval = 0.25f;
    private const float MinSolidWidth = 0.8f;
    private const int MaxCells = 4096;
    private const uint ForgetFrames = 240;
    private static readonly float[] ParticleShare = [0f, 0.35f, 0.65f, 1f];

    private readonly Dictionary<LiquidSpot, (LiquidCell Cell, float Until)> _cells = new();
    private readonly Dictionary<string, LiquidMaterial> _materials = new();
    private readonly Dictionary<string, LiquidLookPrototype> _looks = new();
    private EntityQuery<FixturesComponent> _fixtures;
    private EntityQuery<MapGridComponent> _grids;
    private EntityQuery<PhysicsComponent> _bodies;
    private EntityQuery<TransformComponent> _xforms;

    private MapId _map;
    private Vector2 _center;
    private Vector2 _up = Vector2.UnitY;
    private EntityUid _upFrame;
    private Vector2 _upLocal = Vector2.UnitY;
    private float _range = ViewRange;
    private float _calm;
    private float _share = 1f;
    private float _blood = 1f;
    private float _nextSweep;
    private uint _frame;

    public readonly List<LiquidMask> Masks = new();
    public float Clock { get; private set; }

    public override void Initialize()
    {
        base.Initialize();

        UpdatesAfter.Add(typeof(TransformSystem));
        _fixtures = GetEntityQuery<FixturesComponent>();
        _grids = GetEntityQuery<MapGridComponent>();
        _bodies = GetEntityQuery<PhysicsComponent>();
        _xforms = GetEntityQuery<TransformComponent>();
        SubscribeNetworkEvent<TechnovoidBloodSprayEvent>(OnSpray);
        SubscribeLocalEvent<PuddleComponent, ComponentShutdown>(OnPuddleShutdown);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        Subs.CVar(_cfg, LuaMCVars.BloodEffects, _ => UpdateShare());
        Subs.CVar(_cfg, LuaMCVars.BloodAmount, _ => UpdateShare());
        Subs.CVar(_cfg, CCVars.ParticleQuality, _ => UpdateShare());
        UpdateShare();
        LoadLooks();
        _overlays.AddOverlay(new LiquidFloorOverlay(this, _clyde, _prototypes, _maps, _transforms));
        _overlays.AddOverlay(new LiquidWallOverlay(this, _clyde, _prototypes, _maps, _transforms));
        _overlays.AddOverlay(new LiquidDropOverlay(this, _prototypes, _transforms));
    }

    public override void Shutdown()
    {
        base.Shutdown();

        Remove<LiquidFloorOverlay>();
        Remove<LiquidWallOverlay>();
        Remove<LiquidDropOverlay>();
    }

    private void Remove<T>() where T : Overlay
    {
        if (!_overlays.TryGetOverlay<T>(out var overlay))
            return;

        _overlays.RemoveOverlay(overlay);
        overlay.Dispose();
    }

    private void UpdateShare()
    {
        var quality = Math.Clamp(_cfg.GetCVar(CCVars.ParticleQuality), 0, ParticleShare.Length - 1);
        _share = _cfg.GetCVar(LuaMCVars.BloodEffects) ? ParticleShare[quality] : 0f;
        _blood = Math.Clamp(_cfg.GetCVar(LuaMCVars.BloodAmount), 0f, 2f);
        if (_blood <= 0f)
            HideBlood();

        if (_share > 0f)
            return;

        _drops.Clear();
        _arteries.Clear();
        _ripples.Clear();
        _walkers.Clear();
        _bleeders.Clear();
        for (var i = _stains.Count - 1; i >= 0; i--)
            RemoveStain(i);
    }

    private void HideBlood()
    {
        _arteries.Clear();
        _bleeders.Clear();
        _drops.RemoveAll(static drop => drop.Material.Blood);
        foreach (var walker in _walkers.Values)
        {
            if (walker.Soaked.Blood)
                walker.Wet = 0f;
        }

        for (var i = _stains.Count - 1; i >= 0; i--)
        {
            if (_stains[i].Material.Blood)
                RemoveStain(i);
        }
    }

    private float AmountOf(in LiquidMaterial material)
    {
        return material.Blood ? _blood : 1f;
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<LiquidLookPrototype>() || args.WasModified<ReagentPrototype>())
            LoadLooks();
    }

    private void LoadLooks()
    {
        _materials.Clear();
        _looks.Clear();
        foreach (var look in _prototypes.EnumeratePrototypes<LiquidLookPrototype>())
        {
            foreach (var reagent in look.Reagents)
                _looks[reagent] = look;
        }
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var eye = _eye.CurrentEye;
        var position = eye.Position;
        Clock += frameTime;
        _frame++;
        _calm = position.MapId == _map && Vector2.DistanceSquared(position.Position, _center) < 4f ? _calm + frameTime : 0f;
        _map = position.MapId;
        _center = position.Position;
        _up = (-eye.Rotation).RotateVec(Vector2.UnitY);
        _upFrame = EntityUid.Invalid;
        _range = ViewRange * MathF.Max(1f, MathF.Max(eye.Zoom.X, eye.Zoom.Y));

        var delta = MathF.Min(frameTime, MaxStep * 2f);
        UpdatePools(delta);
        if (_map != MapId.Nullspace && _share > 0f && delta > 0f)
        {
            UpdateWalkers(delta);
            UpdateArteries(delta);
        }

        for (var left = delta; left > 0f; left -= MaxStep)
            UpdateDrops(MathF.Min(left, MaxStep));

        UpdateStains(frameTime);
        if (Clock < _nextSweep)
            return;

        _nextSweep = Clock + SweepInterval;
        Sweep();
    }

    private void Sweep()
    {
        if (_cells.Count > MaxCells)
            _cells.Clear();

        for (var i = _stains.Count - 1; i >= 0; i--)
        {
            if (TerminatingOrDeleted(_stains[i].Frame))
                RemoveStain(i);
        }

        _forgotten.Clear();
        foreach (var (uid, walker) in _walkers)
        {
            if (_frame - walker.Seen > ForgetFrames)
                _forgotten.Add(uid);
        }

        foreach (var uid in _forgotten)
            _walkers.Remove(uid);
    }

    public LiquidCell CellAt(EntityUid frame, Vector2i tile)
    {
        var spot = new LiquidSpot(frame, tile);
        if (_cells.TryGetValue(spot, out var known) && known.Until > Clock)
            return known.Cell;

        var cell = Probe(frame, tile);
        _cells[spot] = (cell, Clock + CellTime);
        return cell;
    }

    private LiquidCell Probe(EntityUid frame, Vector2i tile)
    {
        if (!_grids.TryComp(frame, out var grid)
            || !_maps.TryGetTileRef(frame, grid, tile, out var found)
            || found.Tile.IsEmpty)
            return LiquidCell.Space;

        var anchored = _maps.GetAnchoredEntitiesEnumerator(frame, grid, tile);
        while (anchored.MoveNext(out var ent))
        {
            if (!_bodies.TryComp(ent.Value, out var body)
                || !body.CanCollide
                || !_fixtures.TryComp(ent.Value, out var fixtures))
                continue;

            foreach (var fixture in fixtures.Fixtures.Values)
            {
                if (!fixture.Hard || (fixture.CollisionLayer & (int) CollisionGroup.Impassable) == 0)
                    continue;

                var bounds = fixture.Shape.ComputeAABB(Robust.Shared.Physics.Transform.Empty, 0);
                if (bounds.Width >= MinSolidWidth && bounds.Height >= MinSolidWidth)
                    return LiquidCell.Solid;
            }
        }

        return LiquidCell.Floor;
    }

    public Vector2 UpIn(EntityUid frame)
    {
        if (_upFrame == frame)
            return _upLocal;

        _upFrame = frame;
        _upLocal = _xforms.TryComp(frame, out var xform)
            ? (-_transforms.GetWorldRotation(xform)).RotateVec(_up)
            : _up;
        return _upLocal;
    }

    public bool IsOn(EntityUid frame, MapId map)
    {
        return _xforms.TryComp(frame, out var xform) && xform.MapID == map;
    }

    private bool TryLocate(EntityUid uid, TransformComponent xform, out EntityUid frame, out Vector2 spot)
    {
        frame = xform.GridUid ?? xform.MapUid ?? EntityUid.Invalid;
        spot = default;
        if (!frame.IsValid() || xform.MapID != _map || (MetaData(uid).Flags & MetaDataFlags.InContainer) != 0)
            return false;

        var world = _transforms.GetWorldPosition(xform);
        if (Vector2.DistanceSquared(world, _center) > _range * _range)
            return false;

        spot = xform.ParentUid == frame
            ? xform.LocalPosition
            : Vector2.Transform(world, _transforms.GetInvWorldMatrix(frame));
        return true;
    }

    private LiquidMaterial MaterialOf(string reagent)
    {
        if (_materials.TryGetValue(reagent, out var material))
            return material;

        var known = _prototypes.TryIndex<ReagentPrototype>(reagent, out var prototype);
        var color = known ? prototype!.SubstanceColor : Color.White;
        if (_looks.TryGetValue(reagent, out var look))
        {
            material = new LiquidMaterial(Rgb(look.Color ?? color), look.Density, look.Film, look.Fizz, look.Drying, look.Blood);
        }
        else
        {
            var thin = known && prototype!.EvaporationSpeed > FixedPoint2.Zero;
            var fizz = known ? Math.Clamp(prototype!.Fizziness, 0f, 1f) * 0.6f : 0f;
            material = new LiquidMaterial(Rgb(color), thin ? 0.8f : 3f, 0f, fizz, thin ? 0f : 0.7f);
        }

        _materials[reagent] = material;
        return material;
    }

    private void Blend(EntityUid uid, LiquidPool pool)
    {
        var count = 0;
        var total = 0f;
        var color = Vector3.Zero;
        var traits = Vector4.Zero;
        var blood = 0f;
        if (_solutions.TryGetSolution(uid, pool.Solution, out _, out var solution))
        {
            foreach (var (reagent, quantity) in solution.Contents)
            {
                var amount = quantity.Float();
                if (amount <= 0f)
                    continue;

                var material = MaterialOf(reagent.Prototype);
                color += material.Color * amount;
                traits += new Vector4(material.Density, material.Film, material.Fizz, material.Drying) * amount;
                total += amount;
                if (material.Blood)
                    blood += amount;

                count++;
            }
        }

        pool.Reagents = count;
        if (total <= 0f)
        {
            pool.NextLook = Clock + LookInterval;
            pool.Material = new LiquidMaterial(Rgb(pool.Fallback), 2.5f, 0f, 0f, 0.7f);
            pool.Blood = 0f;
            return;
        }

        traits /= total;
        pool.Blood = blood / total;
        pool.Material = new LiquidMaterial(color / total, traits.X, traits.Y, traits.Z, traits.W, pool.Blood > 0.5f);
    }

    private static Vector3 Rgb(Color color)
    {
        return new Vector3(color.R, color.G, color.B);
    }

    private float Between(float min, float max)
    {
        return _random.NextFloat(min, max);
    }

    private Vector2 Jitter(float radius)
    {
        return new Vector2(Between(-radius, radius), Between(-radius, radius));
    }

    private static Vector2 Direction(float angle)
    {
        return new Vector2(MathF.Cos(angle), MathF.Sin(angle));
    }
}
