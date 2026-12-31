using System.Numerics;
using Content.Shared._LuaM.Explosion;
using Content.Shared.CCVar;
using Content.Shared.Explosion.Components;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using Content.Shared._Technovoid.Explosion;

namespace Content.Client._Technovoid.Explosion;

public sealed partial class BlastSystem : EntitySystem
{
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPointLightSystem _lights = default!;
    [Dependency] private SharedTransformSystem _transforms = default!;

    private const int MaxBlasts = 96;
    private const int MaxSettled = 36;
    private const int MaxActive = 40;
    private const int MaxPulses = 24;
    private const int MaxLights = 8;
    private const float ViewRange = 32f;
    private const float MaxReach = 13f;
    private const float MaxLightRadius = 22f;
    private const float MaxStep = 0.05f;
    private const float CheckTime = 1.6f;
    private const float CheckInterval = 0.12f;
    private const float FloorInterval = 0.25f;
    private const float PulseRadius = 0.5f;
    private const float CrowdStep = 0.12f;
    private const float MinCrowdShare = 0.3f;
    private const float HurriedFade = 4f;
    private const float MinSolidWidth = 0.8f;
    private const int BlockingLayers = (int) (CollisionGroup.Impassable | CollisionGroup.HighImpassable);
    private static readonly float[] ParticleShare = [0f, 0.35f, 0.65f, 1f];
    private static readonly EntProtoId LightPrototype = "ExplosionLight";
    private static readonly ProtoId<BlastStylePrototype> FallbackStyle = "LuaMBlastCharge";
    private static readonly ProtoId<ShaderPrototype> FireShader = "LuaMBlastFire";
    private static readonly ProtoId<ShaderPrototype> ScorchShader = "LuaMBlastScorch";
    private static readonly ProtoId<ShaderPrototype> SmokeShader = "LuaMBlastSmoke";
    private static readonly ProtoId<ShaderPrototype> BitsShader = "LuaMBlastBits";

    private readonly List<Blast> _blasts = new();
    private readonly List<EntityUid> _pending = new();
    private readonly List<BlastPulseEvent> _pulses = new();
    private readonly List<List<int>> _rings = new();
    private readonly Dictionary<string, BlastStylePrototype> _styles = new();
    private List<Entity<MapGridComponent>> _found = new();
    private EntityQuery<FixturesComponent> _fixtures;
    private EntityQuery<MapGridComponent> _grids;
    private EntityQuery<PhysicsComponent> _bodies;
    private int _seed;

    public List<Blast> Blasts => _blasts;

    public override void Initialize()
    {
        base.Initialize();

        _fixtures = GetEntityQuery<FixturesComponent>();
        _grids = GetEntityQuery<MapGridComponent>();
        _bodies = GetEntityQuery<PhysicsComponent>();
        SubscribeLocalEvent<ExplosionVisualsComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeNetworkEvent<BlastPulseEvent>(OnPulse);
        LoadStyles();
        _overlays.AddOverlay(new BlastOverlay(this));
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _overlays.RemoveOverlay<BlastOverlay>();
        for (var i = _blasts.Count - 1; i >= 0; i--)
            Remove(i);
    }

    private void OnStartup(Entity<ExplosionVisualsComponent> ent, ref ComponentStartup args)
    {
        _pending.Add(ent);
    }

    private void OnPulse(BlastPulseEvent ev)
    {
        if (_pulses.Count < MaxPulses)
            _pulses.Add(ev);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<BlastStylePrototype>())
            LoadStyles();
    }

    private void LoadStyles()
    {
        _styles.Clear();
        foreach (var style in _prototypes.EnumeratePrototypes<BlastStylePrototype>())
        {
            foreach (var explosion in style.Explosions)
                _styles[explosion] = style;
        }
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        Launch();
        if (_blasts.Count == 0)
            return;

        var up = (-_eye.CurrentEye.Rotation).RotateVec(Vector2.UnitY);
        var lit = 0;
        var settled = 0;
        for (var i = _blasts.Count - 1; i >= 0; i--)
        {
            var blast = _blasts[i];
            if (!Track(blast, up))
            {
                Remove(i);
                continue;
            }

            blast.Age += frameTime;
            if (blast.HasParticles)
            {
                for (var left = MathF.Min(frameTime, MaxStep * 2f); left > 0f; left -= MaxStep)
                    blast.Step(MathF.Min(left, MaxStep));
            }

            if (blast.Age >= blast.NextCheck)
            {
                if (blast.Age < CheckTime)
                {
                    blast.NextCheck = blast.Age + CheckInterval;
                    CheckSolids(blast);
                }
                else
                {
                    blast.NextCheck = blast.Age + FloorInterval;
                }

                CheckFloor(blast);
            }

            if (UpdateLight(blast, lit < MaxLights))
                lit++;

            if (blast.Finished)
                Remove(i);
            else if (blast.Settled)
            {
                blast.Settle();
                if (++settled > MaxSettled)
                    blast.Hurry(frameTime * HurriedFade);
            }
        }
    }

    private void Launch()
    {
        if (_pending.Count == 0 && _pulses.Count == 0)
            return;

        try
        {
            foreach (var uid in _pending)
            {
                if (TryComp<ExplosionVisualsComponent>(uid, out var visuals))
                    Launch(visuals);
            }

            var active = CountActive();
            foreach (var pulse in _pulses)
            {
                if (active >= MaxActive)
                    break;

                Start(pulse.Epicenter, pulse.Explosion, PulseRadius, EntityUid.Invalid);
                active++;
            }
        }
        finally
        {
            _pending.Clear();
            _pulses.Clear();
        }
    }

    private void Launch(ExplosionVisualsComponent visuals)
    {
        var last = 0;
        var frame = EntityUid.Invalid;
        var most = Measure(visuals.SpaceTiles, ref last);
        foreach (var (grid, tiles) in visuals.Tiles)
        {
            var count = Measure(tiles, ref last);
            if (count <= most || !_grids.HasComp(grid))
                continue;

            most = count;
            frame = grid;
        }

        Start(visuals.Epicenter, visuals.ExplosionType, last * 0.5f, frame);
    }

    private int CountActive()
    {
        var active = 0;
        foreach (var blast in _blasts)
        {
            if (blast.Age <= blast.FireTime)
                active++;
        }

        return active;
    }

    private void MakeRoom()
    {
        if (_blasts.Count < MaxBlasts)
            return;

        var oldest = 0;
        for (var i = 0; i < _blasts.Count; i++)
        {
            if (!_blasts[i].Settled)
                continue;

            oldest = i;
            break;
        }

        Remove(oldest);
    }

    private static int Measure(Dictionary<int, List<Vector2i>>? rings, ref int last)
    {
        if (rings == null)
            return 0;

        var count = 0;
        foreach (var (ring, tiles) in rings)
        {
            if (tiles.Count == 0)
                continue;

            count += tiles.Count;
            last = Math.Max(last, ring);
        }

        return count;
    }

    private void Start(MapCoordinates epicenter, string explosion, float radius, EntityUid frame)
    {
        if (!_maps.TryGetMap(epicenter.MapId, out var map))
            return;

        var eye = _eye.CurrentEye;
        var reach = MathF.Min(MaxReach, 1.35f + radius * 0.98f);
        var range = ViewRange * MathF.Max(1f, MathF.Max(eye.Zoom.X, eye.Zoom.Y)) + reach;
        if (eye.Position.MapId != epicenter.MapId
            || Vector2.DistanceSquared(eye.Position.Position, epicenter.Position) > range * range)
            return;

        if (_maps.TryFindGridAt(epicenter, out var under, out _))
            frame = under;
        else if (!frame.IsValid())
            frame = map.Value;

        var tileSize = _grids.TryComp(frame, out var grid) ? grid.TileSize : (ushort) 1;
        var local = Vector2.Transform(epicenter.Position, _transforms.GetInvWorldMatrix(frame)) / tileSize;
        var origin = local.Floored();
        if (!_styles.TryGetValue(explosion, out var style))
            style = _prototypes.Index(FallbackStyle);

        var palette = new Vector3[style.Palette.Length];
        for (var i = 0; i < palette.Length; i++)
            palette[i] = Blast.Rgb(style.Palette[i]);

        MakeRoom();
        _seed = (_seed + 97) % 977;
        var blast = new Blast(style, palette, epicenter.MapId, frame, origin, tileSize, local - (Vector2) origin, reach, _seed * 0.37f,
            _prototypes.Index(FireShader).InstanceUnique(),
            _prototypes.Index(ScorchShader).InstanceUnique(),
            _prototypes.Index(SmokeShader).InstanceUnique(),
            _prototypes.Index(BitsShader).InstanceUnique());

        Track(blast, (-eye.Rotation).RotateVec(Vector2.UnitY));
        _found.Clear();
        _maps.FindGridsIntersecting(epicenter.MapId, Box2.CenteredAround(epicenter.Position, new Vector2(blast.Field.Limit * 2f * tileSize)), ref _found);
        foreach (var found in _found)
        {
            if (found.Owner != frame)
                blast.Neighbours.Add(found);
        }

        blast.Look = index => Look(blast, index);
        blast.FloorTick = grid?.LastTileModifiedTick ?? default;
        var center = blast.Field.Index(0, 0);
        blast.Field.Set(center, Probe(blast, Vector2i.Zero) & ~BlastCell.Solid);
        blast.Vacuum = (blast.Field.Get(center) & BlastCell.Space) != 0;
        blast.Field.Flood(blast.Look, _rings);
        blast.Field.BuildWalls(_clyde);
        blast.Prepare();

        blast.Share = ParticleShare[Math.Clamp(_cfg.GetCVar(CCVars.ParticleQuality), 0, ParticleShare.Length - 1)]
            * MathF.Max(MinCrowdShare, 1f / (1f + CountActive() * CrowdStep));
        blast.Emit(blast.Share);
        _blasts.Add(blast);
    }

    private bool Track(Blast blast, Vector2 up)
    {
        if (!TryComp(blast.Frame, out TransformComponent? xform)
            || xform.MapID != blast.Map
            || TerminatingOrDeleted(blast.Frame))
            return false;

        blast.World = blast.ToFrame * _transforms.GetWorldMatrix(xform);
        if (Matrix3x2.Invert(blast.World, out var inverse))
            blast.Up = Vector2.Normalize(Vector2.TransformNormal(up, inverse));

        return true;
    }

    private void Remove(int index)
    {
        var blast = _blasts[index];
        if (blast.Light.IsValid() && !TerminatingOrDeleted(blast.Light))
            QueueDel(blast.Light);

        blast.Dispose();
        _blasts.RemoveAt(index);
    }

    private BlastCell Look(Blast blast, int index)
    {
        var cell = blast.Field.Get(index);
        if ((cell & BlastCell.Known) != 0)
            return cell;

        blast.Field.Set(index, Probe(blast, blast.Field.Tile(index)));
        return blast.Field.Get(index);
    }

    private BlastCell Probe(Blast blast, Vector2i tile)
    {
        if (_grids.TryComp(blast.Frame, out var grid))
        {
            var cell = Probe(blast.Frame, grid, blast.Origin + tile);
            if (cell != BlastCell.Space)
                return cell;
        }

        if (blast.Neighbours.Count == 0)
            return BlastCell.Space;

        var world = Vector2.Transform(new Vector2(tile.X + 0.5f, tile.Y + 0.5f), blast.World);
        foreach (var uid in blast.Neighbours)
        {
            if (!_grids.TryComp(uid, out var other))
                continue;

            var cell = Probe(uid, other, _maps.WorldToTile(uid, other, world));
            if (cell != BlastCell.Space)
                return cell;
        }

        return BlastCell.Space;
    }

    private BlastCell Probe(EntityUid uid, MapGridComponent grid, Vector2i tile)
    {
        if (!_maps.TryGetTileRef(uid, grid, tile, out var found) || found.Tile.IsEmpty)
            return BlastCell.Space;

        var cell = ((ContentTileDefinition) _tiles[found.Tile.TypeId]).MapAtmosphere ? BlastCell.Space : BlastCell.None;
        var anchored = _maps.GetAnchoredEntitiesEnumerator(uid, grid, tile);
        while (anchored.MoveNext(out var ent))
        {
            if (!_bodies.TryComp(ent.Value, out var body)
                || !body.CanCollide
                || !_fixtures.TryComp(ent.Value, out var fixtures))
                continue;

            foreach (var fixture in fixtures.Fixtures.Values)
            {
                if (!fixture.Hard || (fixture.CollisionLayer & BlockingLayers) == 0)
                    continue;

                var bounds = fixture.Shape.ComputeAABB(Robust.Shared.Physics.Transform.Empty, 0);
                if (bounds.Width < MinSolidWidth || bounds.Height < MinSolidWidth)
                    continue;

                if ((fixture.CollisionLayer & (int) CollisionGroup.Opaque) != 0)
                    return BlastCell.Wall;

                cell = BlastCell.Window;
            }
        }

        return cell;
    }

    private void CheckSolids(Blast blast)
    {
        var broken = false;
        for (var i = blast.Field.Solids.Count - 1; i >= 0; i--)
        {
            var index = blast.Field.Solids[i];
            var before = blast.Field.Get(index);
            var tile = blast.Field.Tile(index);
            var now = Probe(blast, tile);
            if ((now & BlastCell.Solid) != 0)
                continue;

            blast.Field.Set(index, now);
            blast.Field.Solids.RemoveAt(i);
            blast.Shatter(tile, (before & BlastCell.Window) != 0, blast.Share);
            broken = true;
        }

        if (!broken)
            return;

        blast.Field.BuildWalls(_clyde);
        blast.Field.BuildFloor(blast.Look);
    }

    private void CheckFloor(Blast blast)
    {
        if (!_grids.TryComp(blast.Frame, out var grid) || grid.LastTileModifiedTick == blast.FloorTick)
            return;

        blast.FloorTick = grid.LastTileModifiedTick;
        blast.Field.Recheck(index => Probe(blast, blast.Field.Tile(index)));
        for (var i = blast.Litter.Count - 1; i >= 0; i--)
        {
            if ((blast.CellAt(blast.Litter[i].Position) & BlastCell.Space) != 0)
                blast.Litter.RemoveSwap(i);
        }
    }

    private bool UpdateLight(Blast blast, bool allowed)
    {
        var energy = allowed ? blast.LightPower * (1.6f + blast.Reach * 0.25f) : 0f;
        if (energy < 0.03f)
        {
            if (blast.Light.IsValid() && blast.Time > 0.6f)
            {
                if (!TerminatingOrDeleted(blast.Light))
                    QueueDel(blast.Light);
                blast.Light = EntityUid.Invalid;
            }

            return false;
        }

        if (!blast.Light.IsValid() || TerminatingOrDeleted(blast.Light))
        {
            var spot = Vector2.Transform(blast.Center, blast.ToFrame);
            blast.Light = Spawn(LightPrototype, new EntityCoordinates(blast.Frame, spot));
            _lights.EnsureLight(blast.Light);
            _lights.SetRadius(blast.Light, MathF.Min(MaxLightRadius, blast.Reach * 2.1f + 3f));
        }

        var color = Vector3.Lerp(blast.Ramp(0.66f), Vector3.One, MathF.Min(1f, 0.15f + 0.8f * MathF.Exp(-blast.Time * 14f)));
        _lights.SetEnergy(blast.Light, energy);
        _lights.SetColor(blast.Light, new Color(color.X, color.Y, color.Z));
        return true;
    }
}
