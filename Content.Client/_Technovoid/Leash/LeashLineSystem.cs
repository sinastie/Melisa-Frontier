using System.Numerics;
using Content.Shared._Technovoid.Leash;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Containers;
using Robust.Shared.Enums;

namespace Content.Client._Technovoid.Leash;

public sealed partial class LeashLineSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlays.AddOverlay(new LeashLineOverlay(EntityManager));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay<LeashLineOverlay>();
    }
}

public sealed class LeashLineOverlay(IEntityManager entities) : Overlay
{
    private const float Density = 64f;
    private const float Step = 0.0625f;
    private const float Lap = 0.02f;
    private const int Bends = 32;
    private const float Neck = 0.06f;
    private const float Hand = 0.14f;
    private const float MostSag = 0.6f;
    private const float SagRate = 0.4f;
    private const float ShadeDrop = 0.03f;
    private static readonly Color Shade = Color.Black.WithAlpha(0.2f);

    private readonly List<Vector2> _path = new();

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye is not { } eye)
            return;

        var sprites = entities.System<SpriteSystem>();
        var transforms = entities.System<SharedTransformSystem>();
        var containers = entities.System<SharedContainerSystem>();
        var up = (-eye.Rotation).RotateVec(Vector2.UnitY);
        var handle = args.WorldHandle;
        handle.SetTransform(Matrix3x2.Identity);
        var lines = entities.EntityQueryEnumerator<TechnovoidLeashLineComponent, TransformComponent>();
        while (lines.MoveNext(out var uid, out var line, out var xform))
        {
            if (xform.MapID != args.MapId
                || !entities.TryGetEntity(line.Target, out var wearer)
                || !entities.TryGetComponent(wearer, out TransformComponent? other)
                || other.MapID != args.MapId)
            {
                continue;
            }

            var from = transforms.GetWorldPosition(xform);
            var to = transforms.GetWorldPosition(other) + up * Neck;
            if (containers.IsEntityInContainer(uid))
                from -= up * Hand;

            Bend(from, to, up, line.Length);
            var texture = sprites.Frame0(line.Line);
            Lay(handle, texture, -up * ShadeDrop, Shade);
            Lay(handle, texture, Vector2.Zero, Color.White);
        }
    }

    private void Bend(Vector2 from, Vector2 to, Vector2 up, float length)
    {
        var distance = (to - from).Length();
        var slack = MathF.Max(0f, length - distance);
        var sag = MathF.Min(MostSag, MathF.Sqrt(slack * MathF.Max(distance, 0.5f)) * SagRate);
        var middle = (from + to) / 2f - up * sag * 2f;
        _path.Clear();
        _path.Add(from);
        var last = from;
        var rest = Step;
        for (var i = 1; i <= Bends; i++)
        {
            var t = i / (float) Bends;
            var point = Vector2.Lerp(Vector2.Lerp(from, middle, t), Vector2.Lerp(middle, to, t), t);
            var span = (point - last).Length();
            while (span >= rest && span > 0f)
            {
                last += (point - last) * (rest / span);
                _path.Add(last);
                span = (point - last).Length();
                rest = Step;
            }

            rest -= span;
            last = point;
        }

        _path.Add(to);
    }

    private void Lay(DrawingHandleWorld handle, Texture texture, Vector2 shift, Color color)
    {
        var size = new Vector2(texture.Width / Density, Step + Lap);
        var slice = Step * Density;
        var slices = Math.Max(1, (int) (texture.Height / slice));
        for (var i = 1; i < _path.Count; i++)
        {
            var span = _path[i] - _path[i - 1];
            if (span.LengthSquared() < 0.0001f)
                continue;

            var center = (_path[i] + _path[i - 1]) / 2f + shift;
            var top = i % slices * slice;
            var quad = new Box2Rotated(Box2.CenteredAround(center, size), span.ToWorldAngle(), center);
            handle.DrawTextureRectRegion(texture, quad, color, new UIBox2(0f, top, texture.Width, top + slice));
        }
    }
}
