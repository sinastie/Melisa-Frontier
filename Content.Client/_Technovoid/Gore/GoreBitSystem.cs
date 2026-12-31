using System.Numerics;
using Content.Client._Technovoid.Fluids.Liquid;
using Content.Client.Clickable;
using Content.Shared._Technovoid.Gore;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Hands.Components;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.Utility;
using Robust.Shared.Graphics;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Color = Robust.Shared.Maths.Color;

namespace Content.Client._Technovoid.Gore;

public sealed partial class GoreBitSystem : EntitySystem
{
    [Dependency] private IClickMapManager _clicks = default!;
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private LiquidSystem _liquids = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private WoundVisualsSystem _wounds = default!;

    private const float Gravity = 9.5f;
    private const float Bounce = 0.32f;
    private const float RestLift = 0.7f;
    private const float DropGap = 0.05f;
    private const int MaxGuts = 24;
    private static readonly EntProtoId GutProto = "TechnovoidGoreBit";
    private static readonly TimeSpan FreshTime = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan GutTime = TimeSpan.FromSeconds(60);
    private static readonly TextureLoadParameters Loading = new()
    {
        Srgb = true,
        SampleParameters = new TextureSampleParameters { Filter = false },
    };

    private readonly Queue<EntityUid> _waiting = new();
    private readonly GorePainter _painter = new();
    private Studio _studio = default!;

    public override void Initialize()
    {
        base.Initialize();
        _studio = new Studio(this);
        _ui.RootControl.AddChild(_studio);
        SubscribeLocalEvent<TechnovoidLimbChunkComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<TechnovoidLimbChunkComponent, ComponentShutdown>(OnChunkShutdown);
        SubscribeLocalEvent<TechnovoidFlyingBitComponent, ComponentShutdown>(OnBitShutdown);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _ui.RootControl.RemoveChild(_studio);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var time = _timing.CurTime;
        var query = EntityQueryEnumerator<TechnovoidFlyingBitComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var bit, out var sprite, out var xform))
        {
            if (time > bit.Until)
            {
                QueueDel(uid);
                continue;
            }

            if (bit.Landed)
                continue;

            bit.Lift -= Gravity * frameTime;
            bit.Height += bit.Lift * frameTime;
            bit.Turn += bit.Spin * frameTime;
            if (bit.Height <= 0f)
            {
                bit.Height = 0f;
                bit.Lift *= -Bounce;
                bit.Spin *= 0.45f;
                bit.Velocity *= 0.45f;
                bit.Landed = bit.Lift < RestLift;
            }

            if (bit.Drifts)
                _transform.SetLocalPositionNoLerp(uid, xform.LocalPosition + bit.Velocity * frameTime, xform);

            _sprite.SetRotation((uid, sprite), bit.Turn);
            _sprite.SetOffset((uid, sprite), new Vector2(0f, bit.Height));
            bit.NextDrop -= frameTime;
            if (bit.NextDrop > 0f)
                continue;

            bit.NextDrop = DropGap;
            _liquids.Trail(uid, bit.Blood, bit.Height);
        }
    }

    public void SpillGuts(EntityUid body, Angle direction, ProtoId<ReagentPrototype> blood, int seed)
    {
        var xform = Transform(body);
        if (xform.MapID == MapId.Nullspace || Count<TechnovoidFlyingBitComponent>() > MaxGuts)
            return;

        for (var i = 0; i < 3; i++)
        {
            _painter.Begin(new GoreShape(RsiDirection.South, static (_, _, _) => false), Vector3.Zero, _wounds.GetDye(blood));
            var gut = Spawn(GutProto, xform.Coordinates);
            if (!TryComp<SpriteComponent>(gut, out var sprite))
                continue;

            using var image = ToImage(_painter.Gut(seed + i * 31));
            var bit = AddComp<TechnovoidFlyingBitComponent>(gut);
            Dress((gut, sprite), bit, image);
            var heading = direction + new Angle(_random.NextFloat(-0.7f, 0.7f)) - _transform.GetWorldRotation(xform.ParentUid);
            bit.Drifts = true;
            bit.Velocity = heading.ToVec() * _random.NextFloat(0.5f, 1.6f);
            bit.Until = _timing.CurTime + GutTime;
            bit.Blood = blood;
            Launch(bit, _random.NextFloat(1f, 2f));
        }
    }

    private void OnState(Entity<TechnovoidLimbChunkComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (!HasComp<TechnovoidFlyingBitComponent>(ent) && !_waiting.Contains(ent))
            _waiting.Enqueue(ent);
    }

    private void OnChunkShutdown(Entity<TechnovoidLimbChunkComponent> ent, ref ComponentShutdown args)
    {
        RemCompDeferred<TechnovoidFlyingBitComponent>(ent);
    }

    private void OnBitShutdown(Entity<TechnovoidFlyingBitComponent> ent, ref ComponentShutdown args)
    {
        ent.Comp.Look?.Dispose();
        ent.Comp.Look = null;
    }

    private void Launch(TechnovoidFlyingBitComponent bit, float lift)
    {
        bit.Height = 0.25f;
        bit.Lift = lift;
        bit.Spin = _random.NextFloat(5f, 13f) * (_random.Prob(0.5f) ? 1f : -1f);
        bit.Turn = _random.NextAngle();
        bit.Landed = false;
    }

    private void Shoot(DrawingHandleScreen handle)
    {
        while (_waiting.TryDequeue(out var uid))
        {
            if (!TryComp<TechnovoidLimbChunkComponent>(uid, out var chunk) || !TryComp<SpriteComponent>(uid, out var sprite)
                || HasComp<TechnovoidFlyingBitComponent>(uid))
            {
                continue;
            }

            var part = GoreShape.IndexOf(chunk.Part);
            if (part < 0)
                continue;

            if (TryGetEntity(chunk.Body, out var body) && TryComp<SpriteComponent>(body, out var bodySprite)
                && _wounds.TryGetShape((body.Value, bodySprite), Facing(body.Value), out var shape, part) && shape.Has(part))
            {
                Capture(handle, (uid, chunk), (body.Value, bodySprite), part, shape);
                continue;
            }

            if (sprite.BaseRSI is not { } rsi || !_sprite.TryGetLayer((uid, sprite), 0, out var layer, false)
                || rsi.Size != new Vector2i(GoreShape.Side, GoreShape.Side))
            {
                continue;
            }

            var alone = new GoreShape(RsiDirection.South,
                (index, x, y) => index == part && _clicks.IsSolid(rsi, layer.State, RsiDirection.South, new Vector2i(x, y)));
            if (alone.Has(part))
                Snap(handle, (uid, chunk), (uid, sprite), alone, Direction.South);
        }
    }

    private void Capture(DrawingHandleScreen handle, Entity<TechnovoidLimbChunkComponent> chunk, Entity<SpriteComponent> body, int part, GoreShape shape)
    {
        var hidden = new List<SpriteComponent.Layer>();
        SpriteComponent.Layer? shown = null;
        if (_sprite.TryGetLayer(body.AsNullable(), WoundVisualsSystem.LayerOf(part), out var skin, false) && !skin.Visible)
        {
            _sprite.LayerSetVisible(skin, true);
            shown = skin;
        }

        if (TryComp<HandsComponent>(body, out var hands))
        {
            foreach (var keys in hands.RevealedLayers.Values)
            {
                foreach (var key in keys)
                {
                    if (!_sprite.TryGetLayer(body.AsNullable(), key, out var held, false) || !held.Visible)
                        continue;

                    _sprite.LayerSetVisible(held, false);
                    hidden.Add(held);
                }
            }
        }

        Snap(handle, chunk, body, shape, shape.Direction switch
        {
            RsiDirection.North => Direction.North,
            RsiDirection.East => Direction.East,
            RsiDirection.West => Direction.West,
            _ => Direction.South,
        });

        if (shown != null)
            _sprite.LayerSetVisible(shown, false);

        foreach (var held in hidden)
        {
            _sprite.LayerSetVisible(held, true);
        }
    }

    private void Snap(DrawingHandleScreen handle, Entity<TechnovoidLimbChunkComponent> chunk, Entity<SpriteComponent> source, GoreShape shape, Direction direction)
    {
        var target = _clyde.CreateRenderTarget(
            new Vector2i(GoreShape.Side, GoreShape.Side),
            new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb),
            name: "technovoid-gore-bit");
        var (rotation, offset, scale) = (source.Comp.Rotation, source.Comp.Offset, source.Comp.Scale);
        _sprite.SetRotation(source.AsNullable(), Angle.Zero);
        _sprite.SetOffset(source.AsNullable(), Vector2.Zero);
        _sprite.SetScale(source.AsNullable(), Vector2.One);
        handle.RenderInRenderTarget(target,
            () => handle.DrawEntity(source, new Vector2(GoreShape.Side / 2f, GoreShape.Side / 2f), Vector2.One, Angle.Zero, overrideDirection: direction),
            Color.Transparent);
        _sprite.SetRotation(source.AsNullable(), rotation);
        _sprite.SetOffset(source.AsNullable(), offset);
        _sprite.SetScale(source.AsNullable(), scale);

        var marks = new List<WoundMark>(chunk.Comp.Marks);
        var blood = chunk.Comp.Blood;
        var uid = chunk.Owner;
        target.CopyPixelsToMemory<Rgba32>(image =>
        {
            Finish(uid, image, shape, marks, blood);
            target.Dispose();
        });
    }

    private void Finish(EntityUid uid, Image<Rgba32> image, GoreShape shape, List<WoundMark> marks, ProtoId<ReagentPrototype> blood)
    {
        if (!TryComp<TechnovoidLimbChunkComponent>(uid, out var chunk) || !TryComp<SpriteComponent>(uid, out var sprite)
            || HasComp<TechnovoidFlyingBitComponent>(uid))
        {
            return;
        }

        _painter.Begin(shape, Vector3.Zero, _wounds.GetDye(blood));
        foreach (var mark in marks)
        {
            if (mark.Kind == WoundKind.Stump)
                _painter.Chunk(mark);
            else
                _painter.Draw(mark, 1f);
        }

        var pixels = new Rgba32[GoreShape.Area];
        var (left, top, right, bottom) = (GoreShape.Side, GoreShape.Side, -1, -1);
        var wet = _painter.Flesh;
        var source = image.GetPixelSpan();
        for (var i = 0; i < pixels.Length; i++)
        {
            var x = i % GoreShape.Side;
            var y = i / GoreShape.Side;
            var paint = _painter.Paint[i];
            var pixel = source[i];
            if (paint.A == GorePainter.CutCode || paint.A != GorePainter.SolidCode && pixel.A < 24)
                continue;

            if (paint.A >= GorePainter.OverCode)
                pixel = new Rgba32(paint.R, paint.G, paint.B, 255);
            else
            {
                var tone = _painter.Tone[i];
                var soak = tone.A / 255f * 0.8f;
                pixel = new Rgba32(
                    (byte) (pixel.R * (tone.R / 255f) * (1f - soak) + wet.X * soak),
                    (byte) (pixel.G * (tone.G / 255f) * (1f - soak) + wet.Y * soak),
                    (byte) (pixel.B * (tone.B / 255f) * (1f - soak) + wet.Z * soak),
                    pixel.A);
            }

            pixels[i] = pixel;
            left = Math.Min(left, x);
            right = Math.Max(right, x);
            top = Math.Min(top, y);
            bottom = Math.Max(bottom, y);
        }

        if (right < left)
            return;

        var (shiftX, shiftY) = ((left + right + 1) / 2 - GoreShape.Side / 2, (top + bottom + 1) / 2 - GoreShape.Side / 2);
        var centered = new Rgba32[GoreShape.Area];
        for (var i = 0; i < pixels.Length; i++)
        {
            var x = i % GoreShape.Side - shiftX;
            var y = i / GoreShape.Side - shiftY;
            if (pixels[i].A > 0 && x >= 0 && y >= 0 && x < GoreShape.Side && y < GoreShape.Side)
                centered[y * GoreShape.Side + x] = pixels[i];
        }

        using var look = ToImage(centered);
        var bit = AddComp<TechnovoidFlyingBitComponent>(uid);
        bit.Blood = blood;
        Dress((uid, sprite), bit, look);
        if (_timing.CurTime - chunk.Torn < FreshTime)
        {
            Launch(bit, _random.NextFloat(1.4f, 2.6f));
            return;
        }

        bit.Landed = true;
        _sprite.SetRotation((uid, sprite), new Angle(GorePainter.Hash(uid.Id, 1, 7) * MathF.Tau));
    }

    private void Dress(Entity<SpriteComponent> ent, TechnovoidFlyingBitComponent bit, Image<Rgba32> image)
    {
        bit.Look = _clyde.LoadTextureFromImage(image, "technovoid-gore-bit", Loading);
        ent.Comp.NoRotation = true;
        _sprite.LayerSetTexture(ent.AsNullable(), 0, bit.Look);
        _sprite.LayerSetColor(ent.AsNullable(), 0, Color.White);
        _sprite.LayerSetVisible(ent.AsNullable(), 0, true);
        _sprite.SetColor(ent.AsNullable(), Color.White);
        var index = 0;
        foreach (var _ in ent.Comp.AllLayers)
        {
            if (index > 0)
                _sprite.LayerSetVisible(ent.AsNullable(), index, false);

            index++;
        }
    }

    private RsiDirection Facing(EntityUid body)
    {
        return SpriteComponent.Layer.GetDirection(RsiDirectionType.Dir4, _transform.GetWorldRotation(body).Reduced().FlipPositive());
    }

    private static Image<Rgba32> ToImage(Rgba32[] pixels)
    {
        var image = new Image<Rgba32>(GoreShape.Side, GoreShape.Side);
        for (var i = 0; i < pixels.Length; i++)
        {
            image[i % GoreShape.Side, i / GoreShape.Side] = pixels[i];
        }

        return image;
    }

    private sealed class Studio : Control
    {
        private readonly GoreBitSystem _system;

        public Studio(GoreBitSystem system)
        {
            _system = system;
            MouseFilter = MouseFilterMode.Ignore;
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);
            _system.Shoot(handle);
        }
    }
}
