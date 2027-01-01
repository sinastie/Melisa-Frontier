using System.Numerics;
using Content.Client.SubFloor;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.SubFloor;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Graphics;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._Technovoid.Diseases;

public sealed partial class BlightVisualsSystem : EntitySystem
{
    [Dependency] private FixtureSystem _shapes = default!;
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private SubFloorHideSystem _floors = default!;

    private static readonly ProtoId<ShaderPrototype> Soak = "TechnovoidSoak";
    private const int Frames = 4;
    private const int FrameBudget = 3;
    private const float FrameTime = 0.22f;
    private const int SlowRound = 6;
    private static readonly TextureLoadParameters Crisp = new()
    {
        Srgb = true,
        SampleParameters = new TextureSampleParameters { Filter = false },
    };

    private readonly Dictionary<BlightKey, EntityUid> _cells = new();
    private readonly Dictionary<EntityUid, BlightLook> _looks = new();
    private readonly HashSet<EntityUid> _dirty = new();
    private readonly List<EntityUid> _done = new();
    private readonly List<(Transform Turn, IPhysShape Shape)> _hard = new();
    private readonly BlightPainter _painter = new();
    private readonly BlobPainter _blobs = new();
    private readonly InkPainter _ink = new();
    private readonly BlightSpot _spot = new();
    private int _frame;
    private int _slow;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidBlightComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<TechnovoidBlightComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<TechnovoidBlightComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<TileChangedEvent>(OnTileChanged);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        foreach (var look in _looks.Values)
            look.Dispose();

        _looks.Clear();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var budget = FrameBudget;
        foreach (var uid in _dirty)
        {
            if (budget <= 0)
                break;

            _done.Add(uid);
            if (TryComp<TechnovoidBlightComponent>(uid, out var blight) && TryComp<SpriteComponent>(uid, out var sprite))
                budget -= Bake((uid, blight, sprite));
        }

        foreach (var uid in _done)
            _dirty.Remove(uid);

        _done.Clear();
        var step = (int) (_timing.CurTime.TotalSeconds / FrameTime);
        if (step % Frames == _frame)
            return;

        _frame = step % Frames;
        var slow = step / 2 % SlowRound;
        slow = slow < Frames ? slow : SlowRound - slow;
        var turned = slow != _slow;
        _slow = slow;
        foreach (var (uid, look) in _looks)
        {
            if (look.Cord)
                Twitch(uid, look, step);
            else if (look.Moves && (look.Lively || turned) && TryComp<SpriteComponent>(uid, out var sprite))
                _sprites.LayerSetTexture((uid, sprite), 0, look.Textures[look.Lively ? _frame : _slow]);
        }
    }

    private void OnStartup(Entity<TechnovoidBlightComponent> ent, ref ComponentStartup args)
    {
        Place(ent);
    }

    private void OnState(Entity<TechnovoidBlightComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Place(ent);
    }

    private void OnShutdown(Entity<TechnovoidBlightComponent> ent, ref ComponentShutdown args)
    {
        _dirty.Remove(ent);
        if (!_looks.Remove(ent, out var look))
            return;

        look.Dispose();
        if (look.Key is not { } key || !_cells.TryGetValue(key, out var current) || current != ent.Owner)
            return;

        _cells.Remove(key);
        Touch(key);
    }

    private void OnTileChanged(ref TileChangedEvent args)
    {
        foreach (var change in args.Changes)
        {
            foreach (var (uid, look) in _looks)
            {
                if (look.Key is { } key
                    && key.Grid == args.Entity.Owner
                    && Math.Abs(key.Spot.X - change.GridIndices.X) < 2
                    && Math.Abs(key.Spot.Y - change.GridIndices.Y) < 2)
                {
                    _dirty.Add(uid);
                }
            }
        }
    }

    private void Place(Entity<TechnovoidBlightComponent> ent)
    {
        var xform = Transform(ent);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var map))
            return;

        if (!_looks.TryGetValue(ent, out var look))
            _looks[ent] = look = new BlightLook();

        if (TryComp<SpriteComponent>(ent, out var sprite) && !HasComp<SubFloorHideComponent>(ent))
        {
            _sprites.SetVisible((ent, sprite), true);
            _sprites.LayerSetVisible((ent, sprite), 0, true);
        }

        var state = (ent.Comp.Growth, ent.Comp.Surface, ent.Comp.Parent);
        var spread = look.State != state;
        look.State = state;
        var key = new BlightKey(grid, _map.TileIndicesFor(grid, map, xform.Coordinates), ent.Comp.Strain, ent.Comp.Stale);
        if (look.Key is { } old && old != key && _cells.TryGetValue(old, out var before) && before == ent.Owner)
        {
            _cells.Remove(old);
            Touch(old);
            spread = true;
        }

        look.Key = key;
        _cells[key] = ent;
        _dirty.Add(ent);
        if (spread)
            Touch(look.Key.Value);
    }

    private void Touch(BlightKey key)
    {
        if (!_prototypes.TryIndex(key.Strain, out var strain) || strain.Look == StrainLook.Ink)
            return;

        for (var dy = -1; dy < 2; dy++)
        {
            for (var dx = -1; dx < 2; dx++)
            {
                if (_cells.TryGetValue(key with { Spot = key.Spot + new Vector2i(dx, dy) }, out var near))
                    _dirty.Add(near);
            }
        }
    }

    private int Bake(Entity<TechnovoidBlightComponent, SpriteComponent> ent)
    {
        if (!_looks.TryGetValue(ent, out var look)
            || look.Key is not { } key
            || !_prototypes.TryIndex(ent.Comp1.Strain, out var strain)
            || !TryComp<MapGridComponent>(key.Grid, out var map))
        {
            return 0;
        }

        if (strain.Buried)
        {
            Lay(ent, look, strain.Look, key);
            return 0;
        }

        Describe((ent, ent.Comp1), strain.Look, key, map);
        var wide = strain.Look == StrainLook.Ink;
        var side = wide ? InkPainter.Side : BlightPainter.Side;
        look.Moves = _spot.Moves;
        look.Lively = _spot.Lively;
        var count = look.Moves ? Frames : 1;
        for (var i = 0; i < count; i++)
        {
            look.Textures[i] ??= _clyde.CreateBlankTexture<Rgba32>((side, side), "technovoid-blight", Crisp);
            var pixels = Paint(strain.Look, i);
            if (_spot.Burning && !wide)
                BlightPainter.Singe(pixels, _spot, i);

            Clip(pixels, side, wide ? InkPainter.Tile : side / 2);
            if (_spot.Wall)
                Trim(pixels, side, wide ? InkPainter.Tile : side / 2, key.Grid, map, key.Spot);

            look.Textures[i]!.SetSubImage(Vector2i.Zero, new Vector2i(side, side), new ReadOnlySpan<Rgba32>(pixels));
        }

        var sprite = (ent.Owner, ent.Comp2);
        _sprites.LayerSetTexture(sprite, 0, look.Textures[!look.Moves ? 0 : look.Lively ? _frame : _slow]);
        _sprites.LayerSetScale(sprite, 0, wide ? new Vector2(0.5f, 0.5f) : Vector2.One);
        if (look.Soaks != _spot.Soaks)
        {
            look.Soaks = _spot.Soaks;
            ent.Comp2.LayerSetShader(0, look.Soaks ? _prototypes.Index(Soak).Instance() : null);
        }

        return count;
    }

    private Rgba32[] Paint(StrainLook look, int frame)
    {
        if (look == StrainLook.Ink)
            return _ink.Paint(_spot, frame);

        return BlobPainter.Paints(look) ? _blobs.Paint(_spot, frame) : _painter.Paint(_spot, frame);
    }

    private void Clip(Rgba32[] pixels, int side, int tile)
    {
        var margin = (side - tile) / 2;
        for (var dy = -1; dy < 2; dy++)
        {
            for (var dx = -1; dx < 2; dx++)
            {
                if (!_spot.Hides(dx, dy))
                    continue;

                var left = dx < 0 ? 0 : dx == 0 ? margin : margin + tile;
                var top = dy < 0 ? 0 : dy == 0 ? margin : margin + tile;
                var right = dx == 0 ? left + tile : left + margin;
                var bottom = dy == 0 ? top + tile : top + margin;
                for (var y = top; y < bottom; y++)
                    Array.Clear(pixels, y * side + left, right - left);
            }
        }
    }

    private void Trim(Rgba32[] pixels, int side, int tile, EntityUid grid, MapGridComponent map, Vector2i spot)
    {
        _hard.Clear();
        var anchored = _map.GetAnchoredEntities(grid, map, spot);
        while (anchored.MoveNext(out var uid))
        {
            if (!TryComp<FixturesComponent>(uid, out var fixtures))
                continue;

            var turn = new Transform(Vector2.Zero, Transform(uid.Value).LocalRotation);
            foreach (var fixture in fixtures.Fixtures.Values)
            {
                if (fixture.Hard)
                    _hard.Add((turn, fixture.Shape));
            }
        }

        if (_hard.Count == 0)
            return;

        var margin = (side - tile) / 2;
        for (var y = 0; y < tile; y++)
        {
            for (var x = 0; x < tile; x++)
            {
                var at = new Vector2((x + 0.5f) / tile - 0.5f, 0.5f - (y + 0.5f) / tile);
                var inside = false;
                foreach (var (turn, shape) in _hard)
                    inside |= _shapes.TestPoint(shape, turn, at);

                if (!inside)
                    pixels[(y + margin) * side + x + margin] = default;
            }
        }
    }

    private void Describe(Entity<TechnovoidBlightComponent> ent, StrainLook look, BlightKey key, MapGridComponent map)
    {
        var blight = ent.Comp;
        var (grid, spot, _, _) = key;
        var covered = _floors.HasFloorCover(grid, map, spot);
        var top = covered && !blight.Wall && blight.Surface > 0;
        _spot.Look = look;
        _spot.X = spot.X;
        _spot.Y = -spot.Y;
        _spot.Seed = grid.Id % 97 * 13 + 1;
        _spot.Age = blight.Age;
        _spot.Strands = blight.Strands;
        _spot.Parent = new Vector2i(blight.Parent.X, -blight.Parent.Y);
        _spot.Wall = blight.Wall;
        _spot.Origin = blight.Origin;
        _spot.Burning = blight.Burning;
        _spot.Top = top;
        _spot.Stale = blight.Stale;
        _spot.Dry = blight.Dry / (float) TechnovoidBlightComponent.DrySteps;
        _spot.Soaks = look == StrainLook.Blood && !blight.Burning && (top || blight.Wall || !covered);
        for (var dy = -1; dy < 2; dy++)
        {
            for (var dx = -1; dx < 2; dx++)
            {
                var near = spot + new Vector2i(dx, -dy);
                var hidden = _floors.HasFloorCover(grid, map, near);
                var growth = 0;
                if (_cells.TryGetValue(key with { Spot = near }, out var uid) && TryComp<TechnovoidBlightComponent>(uid, out var other))
                    growth = (top || blight.Wall) && hidden && !other.Wall ? other.Surface : other.Growth;

                _spot.Set(dx, dy, growth / (float) TechnovoidBlightComponent.GrowthSteps, !_map.GetTileRef(grid, map, near).Tile.IsEmpty, hidden);
            }
        }
    }
}

public readonly record struct BlightKey(EntityUid Grid, Vector2i Spot, ProtoId<TechnovoidStrainPrototype> Strain, bool Stale);

public sealed class BlightLook : IDisposable
{
    public readonly OwnedTexture?[] Textures = new OwnedTexture?[4];
    public BlightKey? Key;
    public (byte, byte, Vector2i) State;
    public bool Soaks;
    public bool Cord;
    public StrainLook Kind;
    public bool Twitched;
    public bool Moves;
    public bool Lively;

    public void Dispose()
    {
        foreach (var texture in Textures)
            texture?.Dispose();
    }
}
