using System.Numerics;
using Content.Client.Graphics;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Graphics;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client._Technovoid.Fluids.Liquid;

public abstract class LiquidOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> FieldShader = "LuaMLiquidField";
    private static readonly ProtoId<ShaderPrototype> SurfaceShader = "LuaMLiquidSurface";
    private static readonly ProtoId<ShaderPrototype> LitShader = "LuaMLiquidLit";
    private static readonly Vector2i[] Links = [new(1, 0), new(0, 1), new(1, 1), new(-1, 1)];

    private const float Pixel = 1f / EyeManager.PixelsPerMeter;
    private const float SmallestOnScreen = 0.9f;
    private const float PaintInterval = 1f / 30f;
    private const float KeepTime = 5f;
    private const float Reach = 1.74f;
    private const float FloorBend = 0.21f;
    private const float WallBend = 0.06f;
    private const float WetLimit = 0.5f;
    private const float ClockLoop = 900f;
    private const int SizeStep = 64;
    private const int MaxSize = 2048;
    private const int Margin = 1;
    private const float PoolCore = 0.84f;
    private const float BandReach = 1.45f;
    private const float BandEdge = 1.25f;
    private const float InkSteps = 62f;
    private const float InkPack = 256f;
    private const byte Touched = 1;
    private const byte Soaked = 2;

    private readonly LiquidSystem _system;
    private readonly IClyde _clyde;
    private readonly SharedMapSystem _maps;
    private readonly SharedTransformSystem _transforms;
    private readonly bool _wall;
    private readonly ShaderInstance[] _fields = new ShaderInstance[LiquidView.FieldCount];
    private readonly ShaderInstance _surface;
    private readonly ShaderInstance _lit;
    private readonly OverlayResourceCache<LiquidView> _views = new();
    private readonly LiquidBatch _blobs = new();
    private readonly Vector2[] _ripples = new Vector2[LiquidSystem.MaxRipples];
    private readonly Vector2[] _waves = new Vector2[LiquidSystem.MaxRipples];
    private readonly List<EntityUid> _stale = new();
    private readonly Action _paintField;
    private readonly Action _paintSurface;
    private List<Entity<MapGridComponent>> _grids = new();
    private byte[] _marks = new byte[1024];
    private Box2i _region;
    private Matrix3x2 _toTarget;
    private DrawingHandleWorld _handle = default!;
    private LiquidLayer _layer = default!;
    private ShaderInstance _pass = default!;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities;

    protected LiquidOverlay(LiquidSystem system, IClyde clyde, IPrototypeManager prototypes, SharedMapSystem maps,
        SharedTransformSystem transforms, bool wall)
    {
        _system = system;
        _clyde = clyde;
        _maps = maps;
        _transforms = transforms;
        _wall = wall;
        for (var i = 0; i < _fields.Length; i++)
        {
            _fields[i] = prototypes.Index(FieldShader).InstanceUnique();
            _fields[i].SetParameter("part", (float) i);
        }

        _surface = prototypes.Index(SurfaceShader).InstanceUnique();
        _lit = prototypes.Index(LitShader).InstanceUnique();
        _paintField = PaintField;
        _paintSurface = PaintSurface;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (!_wall)
            _system.Masks.Clear();

        if (_system.Stains.Count == 0 && (_wall || _system.Pools.Count == 0))
            return false;

        _grids.Clear();
        _maps.FindGridsIntersecting(args.MapId, args.WorldAABB, ref _grids, approx: true, includeMap: true);
        return _grids.Count > 0;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var view = _views.GetForViewport(args.Viewport, static _ => new LiquidView());
        var scale = Vector2.TransformNormal(Vector2.UnitX, args.Viewport.GetWorldToLocalMatrix()).Length();
        var texel = Pixel;
        while (scale > 0f && texel < 0.5f && texel * scale < SmallestOnScreen)
            texel *= 2f;

        _handle = args.WorldHandle;
        foreach (var grid in _grids)
        {
            var world = _transforms.GetWorldMatrix(grid.Owner);
            if (!Matrix3x2.Invert(world, out var inverse))
                continue;

            if (!view.Layers.TryGetValue(grid.Owner, out var layer))
            {
                layer = new LiquidLayer();
                view.Layers[grid.Owner] = layer;
            }

            layer.Seen = _system.Clock;
            var seen = inverse.TransformBox(args.WorldBounds).Intersect(grid.Comp.LocalAABB);
            if (seen.Width <= 0f || seen.Height <= 0f)
                continue;

            var tiles = new Box2i(
                (int) MathF.Floor(seen.Left), (int) MathF.Floor(seen.Bottom),
                (int) MathF.Ceiling(seen.Right), (int) MathF.Ceiling(seen.Top));
            var fine = texel;
            while (Math.Max(tiles.Width, tiles.Height) + Margin * 2 > MaxSize * fine)
                fine *= 2f;

            if (_system.Clock - layer.Painted >= PaintInterval
                || layer.Texel != fine
                || tiles.Left < layer.Region.Left
                || tiles.Bottom < layer.Region.Bottom
                || tiles.Right > layer.Region.Right
                || tiles.Top > layer.Region.Top)
                Paint(view, layer, grid.Owner, tiles, fine);

            if (layer.Tiles.Count == 0 || layer.Surface == null)
                continue;

            _handle.SetTransform(world);
            _handle.UseShader(_lit);
            layer.Tiles.Draw(_handle, layer.Surface.Texture);
            AddMasks(layer, world);
        }

        _handle.SetTransform(Matrix3x2.Identity);
        _handle.UseShader(null);
        Forget(view);
    }

    private void Forget(LiquidView view)
    {
        _stale.Clear();
        foreach (var (uid, layer) in view.Layers)
        {
            if (_system.Clock - layer.Seen > KeepTime)
                _stale.Add(uid);
        }

        foreach (var uid in _stale)
        {
            view.Layers[uid].Surface?.Dispose();
            view.Layers.Remove(uid);
        }
    }

    private void AddMasks(LiquidLayer layer, in Matrix3x2 world)
    {
        if (_wall || layer.Surface == null)
            return;

        var height = layer.Surface.Size.Y;
        foreach (var tile in layer.Wet)
        {
            var left = (tile.X - layer.Region.Left) / layer.Texel;
            var bottom = height - (tile.Y - layer.Region.Bottom) / layer.Texel;
            var side = 1f / layer.Texel;
            _system.Masks.Add(new LiquidMask(
                layer.Surface.Texture,
                new UIBox2(left, bottom - side, left + side, bottom),
                new Box2(tile.X, tile.Y, tile.X + 1f, tile.Y + 1f),
                world,
                Vector2.Transform(new Vector2(tile.X + 0.5f, tile.Y + 0.5f), world)));
        }
    }

    private void Paint(LiquidView view, LiquidLayer layer, EntityUid grid, Box2i tiles, float texel)
    {
        _region = new Box2i(tiles.Left - Margin, tiles.Bottom - Margin, tiles.Right + Margin, tiles.Top + Margin);
        layer.Region = _region;
        layer.Texel = texel;
        layer.Painted = _system.Clock;
        layer.Tiles.Clear();
        layer.Wet.Clear();
        _blobs.Clear();
        var cells = _region.Width * _region.Height;
        if (_marks.Length < cells)
            _marks = new byte[cells];
        else
            Array.Clear(_marks, 0, cells);

        foreach (var stain in _system.Stains)
        {
            if (stain.Wall == _wall && stain.Frame == grid)
                AddStain(stain);
        }

        if (!_wall)
        {
            foreach (var pool in _system.Pools.Values)
            {
                if (pool.Active && pool.Frame == grid)
                    AddPool(pool);
            }
        }

        if (_blobs.Count == 0)
            return;

        var size = new Vector2i((int) (_region.Width / texel), (int) (_region.Height / texel));
        layer.Surface = Fit(layer.Surface, size, RenderTargetColorFormat.Rgba8, false);
        var fields = Vector2i.ComponentMax(layer.Surface.Size, view.Fields[0]?.Size ?? Vector2i.Zero);
        for (var i = 0; i < view.Fields.Length; i++)
            view.Fields[i] = Fit(view.Fields[i], fields, RenderTargetColorFormat.Rgba16F, true);

        AddTiles(layer, grid);
        if (layer.Tiles.Count == 0)
            return;

        _layer = layer;
        _toTarget = ToTarget(layer.Origin, texel, fields.Y);
        for (var i = 0; i < view.Fields.Length; i++)
        {
            _pass = _fields[i];
            _handle.RenderInRenderTarget(view.Fields[i]!, _paintField, Color.Black);
        }

        var count = 0;
        if (!_wall)
        {
            foreach (var ripple in _system.Ripples)
            {
                if (ripple.Frame != grid || count >= _ripples.Length)
                    continue;

                _ripples[count] = ripple.Position;
                _waves[count++] = new Vector2(ripple.Age, ripple.Power);
            }
        }

        _surface.SetParameter("tones", view.Fields[0]!.Texture);
        _surface.SetParameter("mixture", view.Fields[1]!.Texture);
        _surface.SetParameter("traits", view.Fields[2]!.Texture);
        _surface.SetParameter("origin", layer.Origin);
        _surface.SetParameter("extent", (Vector2) fields * texel);
        _surface.SetParameter("span", (Vector2) layer.Surface.Size * texel);
        _surface.SetParameter("up", _system.UpIn(grid));
        _surface.SetParameter("clock", _system.Clock % ClockLoop);
        _surface.SetParameter("artPixel", texel);
        _surface.SetParameter("ripples", _ripples);
        _surface.SetParameter("waves", _waves);
        _surface.SetParameter("rippleCount", count);
        _toTarget = ToTarget(layer.Origin, texel, layer.Surface.Size.Y);
        _handle.RenderInRenderTarget(layer.Surface, _paintSurface, Color.Transparent);
    }

    private void PaintField()
    {
        _handle.SetTransform(_toTarget);
        _handle.UseShader(_pass);
        _blobs.Draw(_handle, Texture.White);
        _handle.UseShader(null);
        _handle.SetTransform(Matrix3x2.Identity);
    }

    private void PaintSurface()
    {
        _handle.SetTransform(_toTarget);
        _handle.UseShader(_surface);
        _layer.Tiles.Draw(_handle, Texture.White);
        _handle.UseShader(null);
        _handle.SetTransform(Matrix3x2.Identity);
    }

    private static Matrix3x2 ToTarget(Vector2 origin, float texel, int height)
    {
        return new Matrix3x2(1f / texel, 0f, 0f, -1f / texel, -origin.X / texel, height + origin.Y / texel);
    }

    private IRenderTexture Fit(IRenderTexture? target, Vector2i size, RenderTargetColorFormat format, bool filter)
    {
        size = new Vector2i((size.X + SizeStep - 1) / SizeStep * SizeStep, (size.Y + SizeStep - 1) / SizeStep * SizeStep);
        if (target != null
            && target.Size.X >= size.X
            && target.Size.Y >= size.Y
            && target.Size.X <= size.X * 2
            && target.Size.Y <= size.Y * 2)
            return target;

        target?.Dispose();
        return _clyde.CreateRenderTarget(size, new RenderTargetFormatParameters(format),
            new TextureSampleParameters { Filter = filter }, "luam-liquid");
    }

    private void AddTiles(LiquidLayer layer, EntityUid grid)
    {
        var wanted = _wall ? LiquidCell.Solid : LiquidCell.Floor;
        var span = (Vector2) layer.Surface!.Size * layer.Texel;
        var data = new Vector2(_wall ? 1f : 0f, 0f);
        for (var y = 0; y < _region.Height; y++)
        {
            for (var x = 0; x < _region.Width; x++)
            {
                var mark = _marks[y * _region.Width + x];
                if (mark == 0)
                    continue;

                var tile = new Vector2i(_region.Left + x, _region.Bottom + y);
                if (_system.CellAt(grid, tile) != wanted)
                    continue;

                layer.Tiles.Add(tile, tile + Vector2i.One, new Vector2(x, y) / span, new Vector2(x + 1f, y + 1f) / span,
                    data, Color.White);
                if ((mark & Soaked) != 0)
                    layer.Wet.Add(tile);
            }
        }
    }

    private void AddStain(LiquidStain stain)
    {
        var margin = stain.StrokeCount > 0 ? 2f : 1f;
        if (stain.Position.X < _region.Left - margin
            || stain.Position.Y < _region.Bottom - margin
            || stain.Position.X > _region.Right + margin
            || stain.Position.Y > _region.Top + margin)
            return;

        var material = stain.Material;
        var used = stain.Age / stain.Life;
        var keep = used < 0.6f ? 1f : MathF.Max(0f, 1f - 0.8f * (used - 0.6f) / 0.4f);
        var spread = 0.6f + 0.4f * keep;
        var dry = MathF.Min(1f, stain.Age * 1.5f) * material.Drying;
        var density = material.Density * (1f - stain.Faint) * (stain.Wall ? 0.8f : 1f);
        var axis = stain.Axis;
        var origin = stain.Position;
        var down = Vector2.Zero;
        var open = 1f;
        if (stain.Wall)
        {
            down = -_system.UpIn(stain.Frame);
            open = Math.Clamp(1f + Vector2.Dot(stain.Face, down) * 1.6f, 0f, 1f);
            origin -= stain.Face * (stain.Depth * (0.2f + 0.8f * open)) + down * (stain.Lift * open);
        }

        for (var i = 0; i < stain.Count; i++)
        {
            var blob = stain.Blobs[i];
            var offset = new Vector2(blob.X * axis.X - blob.Y * axis.Y, blob.X * axis.Y + blob.Y * axis.X) * spread;
            AddBlob(origin + offset, blob.Z * keep * Reach, material, dry, density, Touched);
        }

        for (var i = 1; i < stain.StrokeCount; i++)
            AddBand(stain.Strokes[i - 1], stain.Strokes[i], keep, material, dry, density);

        if (open < 0.05f)
            return;

        var side = new Vector2(-down.Y, down.X);
        for (var i = 0; i < stain.DripCount; i++)
        {
            var drip = stain.Drips[i];
            var length = drip.Y * open * (1f - MathF.Exp(-stain.Time * drip.Z * 0.6f));
            var count = Math.Max(1, (int) MathF.Ceiling(length / (drip.W * 0.8f)));
            for (var j = 1; j <= count; j++)
            {
                var part = j / (float) count;
                var radius = drip.W * (j == count ? 1.15f : 0.62f + 0.25f * (1f - part));
                AddBlob(origin + side * (drip.X + MathF.Sin(j * 1.7f + drip.X * 99f) * 0.004f) + down * (length * part),
                    radius * keep * Reach, material, MathF.Min(1f, dry * 1.2f), density, Touched);
            }
        }
    }

    private void AddPool(LiquidPool pool)
    {
        if (pool.Tile.X < _region.Left - 2
            || pool.Tile.Y < _region.Bottom - 2
            || pool.Tile.X > _region.Right + 1
            || pool.Tile.Y > _region.Top + 1
            || pool.Radius < 0.01f)
            return;

        var material = pool.Material;
        var radius = pool.Radius;
        var mark = pool.Dry <= WetLimit ? (byte) (Touched | Soaked) : Touched;
        AddBlob(pool.Position, radius * PoolCore * Reach, material, pool.Dry, material.Density, mark);
        foreach (var lobe in pool.Lobes)
        {
            var grown = Grown(pool.Shown, lobe.W);
            AddBlob(pool.Position + new Vector2(lobe.X, lobe.Y) * (radius * grown), radius * lobe.Z * (0.45f + 0.55f * grown) * Reach,
                material, pool.Dry, material.Density, mark);
        }

        foreach (var bead in pool.Beads)
        {
            var grown = Grown(pool.Shown, bead.W);
            if (grown > 0f)
            {
                AddBlob(pool.Position + new Vector2(bead.X, bead.Y) * radius, bead.Z * grown * pool.Fade * Reach,
                    material, pool.Dry, material.Density, mark);
            }
        }

        for (var i = 0; i < Links.Length; i++)
        {
            if (!_system.TryGetPool(pool.Frame, pool.Tile + Links[i], out var other))
                continue;

            var gap = other.Position - pool.Position;
            var length = gap.Length();
            var thin = MathF.Min(radius, other.Radius);
            if (thin < 0.05f || length > 1.5f || length > (radius + other.Radius) * 2.1f)
                continue;

            var seed = pool.Seed + (uint) i * 7919u;
            var count = Math.Max(2, (int) MathF.Ceiling(length / 0.22f));
            for (var j = 1; j < count; j++)
            {
                var part = j / (float) count;
                var width = (radius + (other.Radius - radius) * part)
                    * (0.62f + 0.2f * LiquidSystem.Noise(ref seed))
                    * MathF.Min(1f, 1.25f - length * 0.3f);
                var sway = new Vector2(LiquidSystem.Noise(ref seed) - 0.5f, LiquidSystem.Noise(ref seed) - 0.5f) * 0.1f;
                AddBlob(pool.Position + gap * part + sway, width * Reach, material, pool.Dry, material.Density, mark);
            }
        }

        if (pool.Shown <= 0.55f)
            return;

        var fill = MathF.Min(1f, (pool.Shown - 0.55f) / 0.35f);
        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                if (x == 0 && y == 0 || _system.CellAt(pool.Frame, pool.Tile + new Vector2i(x, y)) != LiquidCell.Solid)
                    continue;

                AddBlob(new Vector2(pool.Tile.X + 0.5f + x * 0.78f, pool.Tile.Y + 0.5f + y * 0.78f),
                    0.52f * fill * Reach, material, pool.Dry, material.Density, mark);
            }
        }
    }

    private static float Grown(float shown, float lag)
    {
        var part = Math.Clamp((shown * 1.5f - lag) / 0.6f, 0f, 1f);
        return part * part * (3f - 2f * part);
    }

    private void AddBand(in LiquidStroke from, in LiquidStroke to, float keep, in LiquidMaterial material, float dry, float density)
    {
        var ink = Math.Clamp((from.Ink + to.Ink) * 0.5f * keep, 0f, 1f);
        if (ink < 0.03f)
            return;

        var fromSide = from.Normal * (from.Width * BandReach);
        var toSide = to.Normal * (to.Width * BandReach);
        var low = Vector2.Min(Vector2.Min(from.Position - fromSide, from.Position + fromSide),
            Vector2.Min(to.Position - toSide, to.Position + toSide));
        var high = Vector2.Max(Vector2.Max(from.Position - fromSide, from.Position + fromSide),
            Vector2.Max(to.Position - toSide, to.Position + toSide));
        if (!Touch(low, high, Touched))
            return;

        _blobs.AddBand(from.Position, fromSide, to.Position, toSide, new Vector2(from.Along, to.Along), BandEdge,
            new Vector2(density * (0.28f + 0.72f * ink), Pack(material) + (1f + MathF.Round(ink * InkSteps)) * InkPack),
            new Color(material.Color.X, material.Color.Y, material.Color.Z, dry));
    }

    private bool Touch(Vector2 low, Vector2 high, byte mark)
    {
        var bend = _wall ? WallBend : FloorBend;
        var left = Math.Max(_region.Left, (int) MathF.Floor(low.X - bend));
        var bottom = Math.Max(_region.Bottom, (int) MathF.Floor(low.Y - bend));
        var right = Math.Min(_region.Right - 1, (int) MathF.Floor(high.X + bend));
        var top = Math.Min(_region.Top - 1, (int) MathF.Floor(high.Y + bend));
        if (left > right || bottom > top)
            return false;

        for (var y = bottom; y <= top; y++)
        {
            for (var x = left; x <= right; x++)
                _marks[(y - _region.Bottom) * _region.Width + x - _region.Left] |= mark;
        }

        return true;
    }

    private static float Pack(in LiquidMaterial material)
    {
        return MathF.Floor(Math.Clamp(material.Film, 0f, 1f) * 100f) * 2f + Math.Clamp(material.Fizz, 0f, 1f) * 0.9f + 0.5f;
    }

    private void AddBlob(Vector2 spot, float radius, in LiquidMaterial material, float dry, float density, byte mark)
    {
        if (radius < 0.004f)
            return;

        var half = new Vector2(radius, radius);
        if (!Touch(spot - half, spot + half, mark))
            return;

        _blobs.Add(spot - half, spot + half, -Vector2.One, Vector2.One, new Vector2(density, Pack(material)),
            new Color(material.Color.X, material.Color.Y, material.Color.Z, dry));
    }

    protected override void DisposeBehavior()
    {
        foreach (var field in _fields)
            field.Dispose();

        _surface.Dispose();
        _lit.Dispose();
        _views.Dispose();
        base.DisposeBehavior();
    }
}

public sealed class LiquidFloorOverlay : LiquidOverlay
{
    public LiquidFloorOverlay(LiquidSystem system, IClyde clyde, IPrototypeManager prototypes, SharedMapSystem maps,
        SharedTransformSystem transforms) : base(system, clyde, prototypes, maps, transforms, false)
    {
        ZIndex = (int) Content.Shared.DrawDepth.DrawDepth.Puddles;
    }
}

public sealed class LiquidWallOverlay : LiquidOverlay
{
    public LiquidWallOverlay(LiquidSystem system, IClyde clyde, IPrototypeManager prototypes, SharedMapSystem maps,
        SharedTransformSystem transforms) : base(system, clyde, prototypes, maps, transforms, true)
    {
        ZIndex = (int) Content.Shared.DrawDepth.DrawDepth.Objects;
    }
}
