using System.Numerics;
using Content.Shared._Technovoid.Diseases;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Graphics;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._Technovoid.Diseases;

public sealed partial class BlightVisualsSystem : EntitySystem
{
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SpriteSystem _sprites = default!;

    private const int Frames = 4;
    private const int FrameBudget = 3;
    private const float FrameTime = 0.22f;
    private const int SlowRound = 6;
    private static readonly TextureLoadParameters Crisp = new()
    {
        Srgb = true,
        SampleParameters = new TextureSampleParameters { Filter = false },
    };

    private readonly Dictionary<(EntityUid Grid, Vector2i Spot, ProtoId<TechnovoidStrainPrototype> Strain), EntityUid> _cells = new();
    private readonly Dictionary<EntityUid, BlightLook> _looks = new();
    private readonly HashSet<EntityUid> _dirty = new();
    private readonly List<EntityUid> _done = new();
    private readonly BlightPainter _painter = new();
    private readonly BlobPainter _blobs = new();
    private readonly InkPainter _ink = new();
    private readonly StrandPainter _strands = new();
    private readonly BlightSpot _spot = new();
    private int _frame;
    private int _slow;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidBlightComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<TechnovoidBlightComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<TechnovoidBlightComponent, ComponentShutdown>(OnShutdown);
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
            if (look.Moves && (look.Lively || turned) && TryComp<SpriteComponent>(uid, out var sprite))
                _sprites.LayerSetTexture((uid, sprite), 0, look.Textures[look.Lively ? _frame : _slow]);
        }
    }

    private void OnStartup(Entity<TechnovoidBlightComponent> ent, ref ComponentStartup args)
    {
        Place(ent);
        if (TryComp<SpriteComponent>(ent, out var sprite))
            _sprites.SetVisible((ent, sprite), false);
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

    private void Place(Entity<TechnovoidBlightComponent> ent)
    {
        var xform = Transform(ent);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var map))
            return;

        if (!_looks.TryGetValue(ent, out var look))
            _looks[ent] = look = new BlightLook();

        var growth = ent.Comp.Growth;
        var spread = look.Growth != growth;
        look.Growth = growth;
        look.Key = (grid, _map.TileIndicesFor(grid, map, xform.Coordinates), ent.Comp.Strain);
        _cells[look.Key.Value] = ent;
        _dirty.Add(ent);
        if (spread)
            Touch(look.Key.Value);
    }

    private void Touch((EntityUid Grid, Vector2i Spot, ProtoId<TechnovoidStrainPrototype> Strain) key)
    {
        if (!_prototypes.TryIndex(key.Strain, out var strain) || strain.Look == StrainLook.Ink || StrandPainter.Paints(strain.Look))
            return;

        for (var dy = -1; dy < 2; dy++)
        {
            for (var dx = -1; dx < 2; dx++)
            {
                if (_cells.TryGetValue((key.Grid, key.Spot + new Vector2i(dx, dy), key.Strain), out var near))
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

        Describe((ent, ent.Comp1), strain.Look, key.Grid, map, key.Spot);
        var wide = strain.Look == StrainLook.Ink || StrandPainter.Paints(strain.Look);
        var side = wide ? InkPainter.Side : BlightPainter.Side;
        look.Moves = _spot.Moves;
        look.Lively = _spot.Lively;
        var count = look.Moves ? Frames : 1;
        for (var i = 0; i < count; i++)
        {
            look.Textures[i] ??= _clyde.CreateBlankTexture<Rgba32>((side, side), "technovoid-blight", Crisp);
            var pixels = Paint(strain.Look, i);
            look.Textures[i]!.SetSubImage(Vector2i.Zero, new Vector2i(side, side), new ReadOnlySpan<Rgba32>(pixels));
        }

        var sprite = (ent.Owner, ent.Comp2);
        _sprites.LayerSetTexture(sprite, 0, look.Textures[!look.Moves ? 0 : look.Lively ? _frame : _slow]);
        _sprites.LayerSetScale(sprite, 0, wide ? new Vector2(0.5f, 0.5f) : Vector2.One);
        _sprites.SetVisible(sprite, true);
        return count;
    }

    private Rgba32[] Paint(StrainLook look, int frame)
    {
        if (look == StrainLook.Ink)
            return _ink.Paint(_spot, frame);

        if (StrandPainter.Paints(look))
            return _strands.Paint(_spot, frame);

        return BlobPainter.Paints(look) ? _blobs.Paint(_spot, frame) : _painter.Paint(_spot, frame);
    }

    private void Describe(Entity<TechnovoidBlightComponent> ent, StrainLook look, EntityUid grid, MapGridComponent map, Vector2i spot)
    {
        var blight = ent.Comp;
        _spot.Look = look;
        _spot.X = spot.X;
        _spot.Y = -spot.Y;
        _spot.Seed = grid.Id % 97 * 13 + 1;
        _spot.Age = blight.Age;
        _spot.Strands = blight.Strands;
        _spot.Parent = new Vector2i(blight.Parent.X, -blight.Parent.Y);
        _spot.Wall = blight.Wall;
        _spot.Origin = blight.Origin;
        _spot.Burning = blight.Burning && look == StrainLook.Ink;
        _spot.Dry = blight.Dry / 8f;
        for (var dy = -1; dy < 2; dy++)
        {
            for (var dx = -1; dx < 2; dx++)
            {
                var near = spot + new Vector2i(dx, -dy);
                var growth = _cells.TryGetValue((grid, near, blight.Strain), out var uid) && TryComp<TechnovoidBlightComponent>(uid, out var other)
                    ? other.Growth / (float) TechnovoidBlightComponent.GrowthSteps
                    : 0f;
                _spot.Set(dx, dy, growth, !_map.GetTileRef(grid, map, near).Tile.IsEmpty);
            }
        }
    }
}

public sealed class BlightLook : IDisposable
{
    public readonly OwnedTexture?[] Textures = new OwnedTexture?[4];
    public (EntityUid Grid, Vector2i Spot, ProtoId<TechnovoidStrainPrototype> Strain)? Key;
    public byte Growth;
    public bool Moves;
    public bool Lively;

    public void Dispose()
    {
        foreach (var texture in Textures)
            texture?.Dispose();
    }
}
