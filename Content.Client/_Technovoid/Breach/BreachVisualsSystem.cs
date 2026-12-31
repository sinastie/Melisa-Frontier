using System.Numerics;
using Content.Shared._Technovoid.Breach;
using Content.Shared.Doors.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Color = Robust.Shared.Maths.Color;

namespace Content.Client._Technovoid.Breach;

public sealed partial class BreachVisualsSystem : EntitySystem
{
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private const int FrameBudget = 6;
    private const float ColdHeat = 0.03f;
    private static readonly ProtoId<ShaderPrototype> CutShader = "LuaMBreachCut";
    private static readonly ProtoId<ShaderPrototype> UnshadedShader = "unshaded";
    private static readonly ResPath GutsPath = new("/Textures/_LuaM/Breach/guts.png");

    private readonly Dictionary<EntityUid, BreachLook> _looks = new();
    private readonly HashSet<EntityUid> _dirty = new();
    private readonly List<EntityUid> _done = new();
    private BreachAtlas _atlas = default!;
    private BreachBaker _baker = default!;
    private EntityQuery<SpriteComponent> _sprites;
    private EntityQuery<MapGridComponent> _grids;
    private EntityQuery<TechnovoidBreachComponent> _breaches;

    public override void Initialize()
    {
        base.Initialize();

        _sprites = GetEntityQuery<SpriteComponent>();
        _grids = GetEntityQuery<MapGridComponent>();
        _breaches = GetEntityQuery<TechnovoidBreachComponent>();
        _atlas = new BreachAtlas(_clyde);
        using (var stream = _resources.ContentFileRead(GutsPath))
        using (var guts = Image.Load<Rgba32>(stream))
            _baker = new BreachBaker(guts);

        SubscribeLocalEvent<TechnovoidBreachComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<TechnovoidBreachComponent, ComponentShutdown>(OnShutdown);
        InitializeGlass();
        _overlays.AddOverlay(new BreachAirOverlay(this, _prototypes));
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _overlays.RemoveOverlay<BreachAirOverlay>();
        foreach (var look in _looks.Values)
            look.Cutter?.Dispose();

        _looks.Clear();
        _atlas.Clear();
    }

    private void OnState(Entity<TechnovoidBreachComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Breathe(ent);
        if (!_looks.TryGetValue(ent, out var look) || look.Signature != Sign(ent.Comp.Holes))
            _dirty.Add(ent);
    }

    private void OnShutdown(Entity<TechnovoidBreachComponent> ent, ref ComponentShutdown args)
    {
        _dirty.Remove(ent);
        _breaths.Remove(ent);
        Drop(ent);
    }

    private static int Sign(List<BreachHole> holes)
    {
        var code = new HashCode();
        foreach (var hole in holes)
        {
            code.Add(hole.Seed);
            code.Add(hole.Position);
        }

        return code.ToHashCode();
    }

    private void Drop(EntityUid uid)
    {
        if (!_looks.Remove(uid, out var look))
            return;

        _atlas.Return(look.Slot);
        if (_sprites.TryComp(uid, out var sprite) && !TerminatingOrDeleted(uid))
        {
            for (var i = 0; _sprite.TryGetLayer((uid, sprite), i, out var layer, false); i++)
            {
                if (look.Cutter != null && layer.Shader == look.Cutter)
                    sprite.LayerSetShader(i, shader: null);
            }

            _sprite.RemoveLayer((uid, sprite), BreachLayers.Heat, false);
            _sprite.RemoveLayer((uid, sprite), BreachLayers.Skin, false);
        }

        look.Cutter?.Dispose();
    }

    private BreachLook Look(EntityUid uid)
    {
        if (_looks.TryGetValue(uid, out var look))
            return look;

        look = new BreachLook(_atlas.Take());
        _looks[uid] = look;
        return look;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var budget = FrameBudget;
        BakeWalls(ref budget);
        BakeGlass(ref budget);
        UpdateRemnants();
        UpdateLooks();
        UpdateVents(frameTime);
    }

    private void BakeWalls(ref int budget)
    {
        foreach (var uid in _dirty)
        {
            if (budget <= 0)
                break;

            _done.Add(uid);
            if (!_breaches.TryComp(uid, out var breach) || !_sprites.TryComp(uid, out var sprite))
                continue;

            budget -= Math.Max(1, breach.Holes.Count);
            Bake((uid, sprite), breach);
        }

        foreach (var uid in _done)
            _dirty.Remove(uid);

        _done.Clear();
    }

    private void Bake(Entity<SpriteComponent> wall, TechnovoidBreachComponent breach)
    {
        var look = Look(wall);
        var now = _timing.CurTime;
        look.Signature = Sign(breach.Holes);
        _baker.Bake(breach.Holes, Place(wall), now);
        _atlas.Write(look.Slot, BreachPart.Skin, _baker.Skin);
        _atlas.Write(look.Slot, BreachPart.Heat, _baker.Heat);
        _atlas.Write(look.Slot, BreachPart.Cut, _baker.Cut);

        var skin = _sprite.LayerMapReserve(wall.AsNullable(), BreachLayers.Skin);
        _sprite.LayerSetTexture(wall.AsNullable(), skin, _atlas.Region(look.Slot, BreachPart.Skin));
        if (_baker.HasHeat)
        {
            var heat = _sprite.LayerMapReserve(wall.AsNullable(), BreachLayers.Heat);
            _sprite.LayerSetTexture(wall.AsNullable(), heat, _atlas.Region(look.Slot, BreachPart.Heat));
            _sprite.LayerSetVisible(wall.AsNullable(), heat, true);
            wall.Comp.LayerSetShader(heat, UnshadedShader.Id);
            look.HeatStart = now;
            look.Hot = true;
        }
        else if (look.Hot)
        {
            Cool(wall, look);
        }

        if (_baker.HasCut)
            Carve(wall, look, false);
    }

    private void Cool(Entity<SpriteComponent> wall, BreachLook look)
    {
        look.Hot = false;
        if (_sprite.LayerMapTryGet(wall.AsNullable(), BreachLayers.Heat, out var heat, false))
            _sprite.LayerSetVisible(wall.AsNullable(), heat, false);
    }

    private void Carve(Entity<SpriteComponent> ent, BreachLook look, bool glass)
    {
        if (look.Cutter == null)
        {
            look.Cutter = _prototypes.Index(CutShader).InstanceUnique();
            look.Cutter.SetParameter("detail", _atlas.Page(look.Slot));
            look.Cutter.SetParameter("cutArea", _atlas.Area(look.Slot, BreachPart.Cut));
            look.Cutter.SetParameter("crackArea", _atlas.Area(look.Slot, BreachPart.Skin));
            look.Cutter.SetParameter("glass", glass ? 1f : 0f);
            look.Direction = Turn(ent);
            look.Cutter.SetParameter("turn", Spin(look.Direction));
        }

        var skin = _sprite.LayerMapTryGet(ent.AsNullable(), BreachLayers.Skin, out var found, false) ? found : -1;
        var heat = _sprite.LayerMapTryGet(ent.AsNullable(), BreachLayers.Heat, out found, false) ? found : -1;
        for (var i = 0; _sprite.TryGetLayer(ent.AsNullable(), i, out _, false); i++)
        {
            if (i != skin && i != heat)
                ent.Comp.LayerSetShader(i, look.Cutter);
        }
    }

    private RsiDirection Turn(Entity<SpriteComponent> ent)
    {
        for (var i = 0; _sprite.TryGetLayer(ent.AsNullable(), i, out var layer, false); i++)
        {
            if (layer.ActualState is not { } state || state.RsiDirections == RsiDirectionType.Dir1)
                continue;

            var angle = (_transform.GetWorldRotation(ent) + _eye.CurrentEye.Rotation).Reduced().FlipPositive();
            return SpriteComponent.Layer.GetDirection(RsiDirectionType.Dir4, angle);
        }

        return RsiDirection.South;
    }

    private static Vector2 Spin(RsiDirection direction)
    {
        return direction switch
        {
            RsiDirection.North => new Vector2(-1f, 0f),
            RsiDirection.East => new Vector2(0f, -1f),
            RsiDirection.West => new Vector2(0f, 1f),
            _ => new Vector2(1f, 0f),
        };
    }

    private void UpdateLooks()
    {
        foreach (var (uid, look) in _looks)
        {
            if (!look.Hot && look.Cutter == null || !_sprites.TryComp(uid, out var sprite))
                continue;

            if (look.Hot)
                Fade((uid, sprite), look);

            if (look.Cutter == null)
                continue;

            var direction = Turn((uid, sprite));
            if (direction == look.Direction)
                continue;

            look.Direction = direction;
            look.Cutter.SetParameter("turn", Spin(direction));
        }
    }

    private void Fade(Entity<SpriteComponent> wall, BreachLook look)
    {
        var left = MathF.Exp(-(float) (_timing.CurTime - look.HeatStart).TotalSeconds / BreachBaker.Cooling);
        if (left < ColdHeat)
        {
            Cool(wall, look);
            return;
        }

        if (_sprite.LayerMapTryGet(wall.AsNullable(), BreachLayers.Heat, out var heat, false))
            _sprite.LayerSetColor(wall.AsNullable(), heat, new Color(1f, 0.35f + 0.65f * left, 0.2f + 0.8f * left, MathF.Min(1f, left)));
    }

    private BreachPlace Place(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } gridUid || !_grids.TryComp(gridUid, out var grid))
            return default;

        var tile = _maps.TileIndicesFor(gridUid, grid, xform.Coordinates);
        return new BreachPlace(tile,
            Joined(gridUid, grid, tile, xform.LocalRotation, new Vector2(-1f, 0f)),
            Joined(gridUid, grid, tile, xform.LocalRotation, new Vector2(1f, 0f)),
            Joined(gridUid, grid, tile, xform.LocalRotation, new Vector2(0f, 1f)),
            Joined(gridUid, grid, tile, xform.LocalRotation, new Vector2(0f, -1f)));
    }

    private bool Joined(EntityUid gridUid, MapGridComponent grid, Vector2i tile, Angle turn, Vector2 side)
    {
        var step = turn.RotateVec(side);
        var anchored = _maps.GetAnchoredEntitiesEnumerator(gridUid, grid, tile + Whole(step));
        while (anchored.MoveNext(out var other))
        {
            if (HasComp<TechnovoidBreachableComponent>(other.Value)
                || HasComp<TechnovoidBreakableGlassComponent>(other.Value)
                || HasComp<DoorComponent>(other.Value))
                return true;
        }

        return false;
    }

    private static Vector2i Whole(Vector2 vector)
    {
        return new Vector2i((int) MathF.Round(vector.X), (int) MathF.Round(vector.Y));
    }
}
