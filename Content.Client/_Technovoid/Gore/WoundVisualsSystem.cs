using System.Numerics;
using Content.Client._Technovoid.Fluids.Liquid;
using Content.Client.Clickable;
using Content.Client.Graphics;
using Content.Shared._LuaM.CCVar;
using Content.Shared._Technovoid.Gore;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Hands.Components;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Utility;
using Robust.Shared.Configuration;
using Robust.Shared.Graphics;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using SixLabors.ImageSharp.PixelFormats;
using Color = Robust.Shared.Maths.Color;

namespace Content.Client._Technovoid.Gore;

public sealed partial class WoundVisualsSystem : EntitySystem
{
    [Dependency] private IClickMapManager _clicks = default!;
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private GoreBitSystem _bits = default!;
    [Dependency] private LiquidSystem _liquids = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private const int Blocks = 3;
    private const float SoakSeconds = 3f;
    private const int NoShift = 8;
    private static readonly ProtoId<ShaderPrototype> GoreShader = "TechnovoidGore";
    private static readonly TimeSpan BakeGap = TimeSpan.FromSeconds(0.1);
    private static readonly TimeSpan LookGap = TimeSpan.FromSeconds(0.25);
    private static readonly TimeSpan FreshTime = TimeSpan.FromSeconds(1);
    private static readonly Vector3 SoakDark = new(0.042f, 0.0018f, 0.0027f);
    private static readonly Vector3 SoakLit = new(0.281f, 0.0052f, 0.007f);

    private static readonly HumanoidVisualLayers[] Layers =
    [
        HumanoidVisualLayers.Chest,
        HumanoidVisualLayers.Head,
        HumanoidVisualLayers.LArm,
        HumanoidVisualLayers.RArm,
        HumanoidVisualLayers.LHand,
        HumanoidVisualLayers.RHand,
        HumanoidVisualLayers.LLeg,
        HumanoidVisualLayers.RLeg,
        HumanoidVisualLayers.LFoot,
        HumanoidVisualLayers.RFoot,
    ];

    private readonly GorePainter _painter = new();
    private readonly Rgba32[] _pixels = new Rgba32[GoreShape.Area];
    private bool _shown = true;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidWoundsComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<TechnovoidWoundsComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<TechnovoidWoundVisualsComponent, ComponentShutdown>(OnVisualsShutdown);
        SubscribeLocalEvent<TechnovoidWoundVisualsComponent, BeforePostShaderRenderEvent>(OnBeforeShader);
        Subs.CVar(_cfg, LuaMCVars.BloodAmount, value => _shown = value > 0f, true);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var time = _timing.CurTime;
        var query = EntityQueryEnumerator<TechnovoidWoundVisualsComponent, TechnovoidWoundsComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var visual, out var wounds, out var sprite))
        {
            if (time >= visual.NextLook)
            {
                visual.NextLook = time + LookGap;
                var look = GetLook((uid, sprite));
                if (look != visual.Look)
                {
                    visual.Look = look;
                    visual.Stale = true;
                    Array.Clear(visual.Shapes, 0, visual.Shapes.Length);
                }
            }

            if (!visual.Stale || time < visual.NextBake)
                continue;

            visual.NextBake = time + BakeGap;
            Bake((uid, visual), wounds, sprite, time);
        }
    }

    public bool TryGetShape(Entity<SpriteComponent> body, RsiDirection direction, out GoreShape shape, int front = -1)
    {
        shape = new GoreShape(direction, (part, x, y) => IsSolid(body, Layers[part], direction, x, y), front);
        return shape.Has(0);
    }

    public static HumanoidVisualLayers LayerOf(int part)
    {
        return Layers[part];
    }

    public Vector3? GetDye(ProtoId<ReagentPrototype> blood)
    {
        if (blood == "Blood" || !_prototypes.TryIndex(blood, out var reagent))
            return null;

        var color = reagent.SubstanceColor;
        return new Vector3(color.R, color.G, color.B) * 255f;
    }

    private void OnState(Entity<TechnovoidWoundsComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        if (ent.Comp.Marks.Count == 0)
        {
            RemComp<TechnovoidWoundVisualsComponent>(ent);
            return;
        }

        var visual = EnsureComp<TechnovoidWoundVisualsComponent>(ent);
        visual.Stale = true;
        var time = _timing.CurTime;
        var fresh = time - ent.Comp.Torn < FreshTime && ent.Comp.Torn != visual.Torn;
        var first = visual.Born.Count == 0;
        foreach (var mark in ent.Comp.Marks)
        {
            var key = mark.GetHashCode();
            if (visual.Born.TryAdd(key, first && !fresh ? TimeSpan.Zero : time) && fresh && mark.Heavy)
                Burst((ent.Owner, sprite), ent.Comp, mark);
        }

        visual.Torn = ent.Comp.Torn;
    }

    private void OnShutdown(Entity<TechnovoidWoundsComponent> ent, ref ComponentShutdown args)
    {
        RemCompDeferred<TechnovoidWoundVisualsComponent>(ent);
    }

    private void OnVisualsShutdown(Entity<TechnovoidWoundVisualsComponent> ent, ref ComponentShutdown args)
    {
        ent.Comp.Map?.Dispose();
        ent.Comp.Map = null;
        if (TryComp<SpriteComponent>(ent, out var sprite))
            _sprite.RemovePostShader((ent.Owner, sprite), ContentPostShaderIds.Gore);
    }

    private void Burst(Entity<SpriteComponent> body, TechnovoidWoundsComponent wounds, in WoundMark mark)
    {
        if (!_shown || mark.Kind == WoundKind.Break)
            return;

        var away = _transform.GetWorldRotation(body) + new Angle(mark.Turn / 256f * MathF.Tau + MathF.PI / 2f);
        var power = Math.Clamp(mark.Power / 80f, 0f, 1.5f);
        var clean = mark.Kind == WoundKind.Stump && mark.Power == 0;
        _liquids.Crumble(body, away, clean ? 0.3f : power, clean ? 3 : 8 + (int) (power * 12f), GetDye(wounds.Blood));
        if (mark.Kind == WoundKind.Half)
            _bits.SpillGuts(body, away, wounds.Blood, mark.Seed);
    }

    private void Bake(Entity<TechnovoidWoundVisualsComponent> ent, TechnovoidWoundsComponent wounds, SpriteComponent sprite, TimeSpan time)
    {
        ent.Comp.Stale = false;
        if (!_shown)
        {
            _sprite.RemovePostShader((ent.Owner, sprite), ContentPostShaderIds.Gore);
            ent.Comp.Stale = true;
            return;
        }

        var map = ent.Comp.Map ??= _clyde.CreateBlankTexture<Rgba32>(
            (GoreShape.Side * 4, GoreShape.Side * Blocks),
            "technovoid-gore",
            new TextureLoadParameters { Srgb = true, SampleParameters = new TextureSampleParameters { Filter = false } });
        var skin = GetSkin((ent.Owner, sprite));
        var dye = GetDye(wounds.Blood);
        var missing = 0;
        foreach (var mark in wounds.Marks)
        {
            var part = GoreShape.IndexOf(mark.Part);
            if (mark.Kind != WoundKind.Stump || part < 0)
                continue;

            missing |= 1 << part;
            var child = GoreShape.ChildOf(part);
            if (child >= 0)
                missing |= 1 << child;
        }

        for (var side = 0; side < 4; side++)
        {
            var direction = (RsiDirection) side;
            if (ent.Comp.Shapes[side] is not { } shape)
            {
                TryGetShape((ent.Owner, sprite), direction, out shape);
                ent.Comp.Shapes[side] = shape;
            }

            _painter.Begin(shape, skin, dye, missing);
            foreach (var mark in wounds.Marks)
            {
                var age = (float) (time - ent.Comp.Born.GetValueOrDefault(mark.GetHashCode())).TotalSeconds;
                var soak = Math.Clamp(age / SoakSeconds, 0f, 1f);
                if (soak < 1f)
                    ent.Comp.Stale = true;

                soak = 0.35f + 0.65f * MathF.Sqrt(soak);
                if (mark.Kind == WoundKind.Stump)
                    _painter.Stump(mark, soak);
                else if (mark.Kind == WoundKind.Half)
                    _painter.Half(mark, soak);
                else
                    _painter.Draw(mark, soak);
            }

            SpareHeld((ent.Owner, sprite), direction);
            Upload(map, side, 0, _painter.Paint);
            Upload(map, side, 1, _painter.Tone);
            for (var i = 0; i < GoreShape.Area; i++)
            {
                _pixels[i] = new Rgba32(0, 0, 0, (byte) (_painter.Shift[i] + NoShift));
            }

            Upload(map, side, 2, _pixels);
        }

        if (_sprite.HasPostShader((ent.Owner, sprite), ContentPostShaderIds.Gore))
            return;

        _sprite.SetPostShader((ent.Owner, sprite), new SpriteComponent.PostShaderArgs(
            ContentPostShaderIds.Gore, _prototypes.Index(GoreShader).InstanceUnique())
        {
            RaiseShaderEvent = true,
            Before = [ContentPostShaderIds.Stealth, ContentPostShaderIds.FloorOcclusion, ContentPostShaderIds.WaterSubmersion, .. ContentPostShaderIds.BeforeOutlines],
        });
    }

    private void SpareHeld(Entity<SpriteComponent> body, RsiDirection direction)
    {
        if (!TryComp<HandsComponent>(body, out var hands))
            return;

        foreach (var keys in hands.RevealedLayers.Values)
        {
            foreach (var key in keys)
            {
                if (!_sprite.TryGetLayer(body.AsNullable(), key, out var layer, false)
                    || !layer.Visible || layer.ActualRsi is not { } rsi || rsi.Size != new Vector2i(GoreShape.Side, GoreShape.Side))
                {
                    continue;
                }

                for (var i = 0; i < GoreShape.Area; i++)
                {
                    if (!_clicks.IsSolid(rsi, layer.State, direction, new Vector2i(i % GoreShape.Side, i / GoreShape.Side)))
                        continue;

                    _painter.Paint[i] = default;
                    _painter.Tone[i] = new Rgba32(255, 255, 255, 0);
                    _painter.Shift[i] = 0;
                }
            }
        }
    }

    private static void Upload(OwnedTexture map, int side, int block, Rgba32[] pixels)
    {
        map.SetSubImage(
            new Vector2i(side * GoreShape.Side, block * GoreShape.Side),
            new Vector2i(GoreShape.Side, GoreShape.Side),
            new ReadOnlySpan<Rgba32>(pixels));
    }

    private bool IsSolid(Entity<SpriteComponent> body, HumanoidVisualLayers key, RsiDirection direction, int x, int y)
    {
        return _sprite.TryGetLayer(body.AsNullable(), key, out var layer, false)
            && layer.ActualRsi is { } rsi
            && rsi.Size == new Vector2i(GoreShape.Side, GoreShape.Side)
            && _clicks.IsSolid(rsi, layer.State, direction, new Vector2i(x, y));
    }

    private Vector3 GetSkin(Entity<SpriteComponent> body)
    {
        var color = TryComp<HumanoidAppearanceComponent>(body, out var look) ? look.SkinColor : Color.FromHex("#C8A48C");
        return new Vector3(color.R, color.G, color.B) * 220f;
    }

    private int GetLook(Entity<SpriteComponent> body)
    {
        var hash = new HashCode();
        foreach (var key in Layers)
        {
            if (!_sprite.TryGetLayer(body.AsNullable(), key, out var layer, false))
                continue;

            hash.Add(layer.ActualRsi?.Path);
            hash.Add(layer.State);
        }

        if (TryComp<HandsComponent>(body, out var hands))
        {
            foreach (var keys in hands.RevealedLayers.Values)
            {
                foreach (var key in keys)
                {
                    if (!_sprite.TryGetLayer(body.AsNullable(), key, out var layer, false))
                        continue;

                    hash.Add(layer.ActualRsi?.Path);
                    hash.Add(layer.State);
                }
            }
        }

        return hash.ToHashCode();
    }

    private void OnBeforeShader(Entity<TechnovoidWoundVisualsComponent> ent, ref BeforePostShaderRenderEvent args)
    {
        if (args.Id != ContentPostShaderIds.Gore || ent.Comp.Map is not { } map)
            return;

        var viewport = args.Viewport;
        var eye = viewport.Eye?.Rotation ?? Angle.Zero;
        var (position, rotation) = _transform.GetWorldPositionRotation(ent);
        var turn = args.Sprite.NoRotation ? -eye : rotation;
        var matrix = args.Sprite.LocalMatrix;
        var origin = Project(Vector2.Zero);
        var right = Project(Vector2.UnitX) - origin;
        var up = Project(Vector2.UnitY) - origin;
        var size = right.X * up.Y - up.X * right.Y;
        if (MathF.Abs(size) < 0.0001f)
            size = 0.0001f;

        var facing = args.Sprite.EnableDirectionOverride
            ? args.Sprite.DirectionOverride.Convert(RsiDirectionType.Dir4)
            : SpriteComponent.Layer.GetDirection(RsiDirectionType.Dir4, (rotation + eye).Reduced().FlipPositive());
        args.Shader.SetParameter("gore_map", map);
        args.Shader.SetParameter("gore_light", viewport.Eye?.DrawLight == false ? Texture.White : viewport.LightRenderTarget.Texture);
        args.Shader.SetParameter("gore_origin", origin);
        args.Shader.SetParameter("gore_inverse", new Vector4(up.Y, -up.X, -right.Y, right.X) / size);
        args.Shader.SetParameter("gore_forward", new Vector4(right.X, right.Y, up.X, up.Y));
        args.Shader.SetParameter("gore_side", (float) (int) facing);
        args.Shader.SetParameter("soak_dark", SoakDark);
        args.Shader.SetParameter("soak_lit", SoakLit);
        return;

        Vector2 Project(Vector2 point)
        {
            var spot = viewport.WorldToLocal(position + turn.RotateVec(Vector2.Transform(point, matrix)));
            return new Vector2(spot.X, viewport.Size.Y - spot.Y);
        }
    }
}
