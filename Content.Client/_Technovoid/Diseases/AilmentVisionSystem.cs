using System.Linq;
using System.Numerics;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Camera;
using Content.Shared.CCVar;
using Content.Shared.Maps;
using Content.Shared.Mobs.Systems;
using Content.Shared.Physics;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Graphics;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Diseases;

public sealed partial class AilmentVisionSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEyeManager _eyes = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private TurfSystem _turf = default!;

    private const float FadeTime = 2.5f;
    private const int FloorRadius = 8;

    private readonly Dictionary<DiseaseVision, float> _powers = new();
    private readonly List<Vector2i> _floor = new();
    private Vector2i _center;
    private TimeSpan _nextFloor;

    public IReadOnlyList<Vector2i> Floor => _floor;
    public EntityUid? Grid { get; private set; }
    public bool Calm { get; private set; }
    public float Clock => (float) _timing.RealTime.TotalSeconds;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidAilmentComponent, GetEyeOffsetEvent>(OnEyeOffset);
        Subs.CVar(_cfg, CCVars.ReducedMotion, value => Calm = value, true);
        _overlays.AddOverlay(new FloorVisionOverlay(this, _sprites, _transform));
        _overlays.AddOverlay(new GuestVisionOverlay(this, _sprites, _transform));
        _overlays.AddOverlay(new ScreenVisionOverlay(this, _prototypes));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay<FloorVisionOverlay>();
        _overlays.RemoveOverlay<GuestVisionOverlay>();
        _overlays.RemoveOverlay<ScreenVisionOverlay>();
    }

    public float Power(DiseaseVision vision)
    {
        return _powers.GetValueOrDefault(vision);
    }

    public bool IsOwn(IEye? eye)
    {
        return eye != null && eye == _eyes.CurrentEye;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var player = _player.LocalEntity;
        var ailment = CompOrNull<TechnovoidAilmentComponent>(player);
        if (ailment == null && _powers.Count == 0)
            return;

        foreach (var vision in _powers.Keys.Concat(ailment?.Visions.Keys.ToArray() ?? []).Distinct().ToArray())
        {
            var target = ailment?.Visions.GetValueOrDefault(vision) ?? 0f;
            var power = _powers.GetValueOrDefault(vision);
            var step = frameTime / FadeTime;
            power = power < target ? MathF.Min(target, power + step) : MathF.Max(target, power - step);
            if (power > 0f)
                _powers[vision] = power;
            else
                _powers.Remove(vision);
        }

        if (player is not { } uid || !TryComp(uid, out TransformComponent? xform))
            return;

        UpdateFloor(xform);
        UpdateGuest(uid, xform, frameTime);
        UpdateBugs(xform, frameTime);
        UpdateVoices(uid);
    }

    private void UpdateFloor(TransformComponent xform)
    {
        var needed = Power(DiseaseVision.Bloom) > 0f || Power(DiseaseVision.Swarm) > 0f || Power(DiseaseVision.Guest) > 0f;
        if (!needed || xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var map))
        {
            _floor.Clear();
            Grid = null;
            return;
        }

        var center = _map.TileIndicesFor(grid, map, xform.Coordinates);
        if (grid == Grid && center == _center || grid == Grid && _timing.RealTime < _nextFloor)
            return;

        _nextFloor = _timing.RealTime + TimeSpan.FromSeconds(0.5);
        Grid = grid;
        _center = center;
        _floor.Clear();
        for (var y = -FloorRadius; y <= FloorRadius; y++)
        {
            for (var x = -FloorRadius; x <= FloorRadius; x++)
            {
                var spot = center + new Vector2i(x, y);
                if (x * x + y * y <= FloorRadius * FloorRadius
                    && _map.TryGetTileRef(grid, map, spot, out var tile)
                    && !tile.Tile.IsEmpty
                    && !_turf.IsTileBlocked(tile, CollisionGroup.Impassable))
                {
                    _floor.Add(spot);
                }
            }
        }
    }

    private void OnEyeOffset(Entity<TechnovoidAilmentComponent> ent, ref GetEyeOffsetEvent args)
    {
        var power = Power(DiseaseVision.Sway);
        if (power <= 0f || Calm)
            return;

        var time = Clock;
        args.Offset += new Vector2(MathF.Sin(time * 0.7f), MathF.Sin(time * 0.9f + 1.3f) * 0.6f) * power * 0.35f;
    }
}
