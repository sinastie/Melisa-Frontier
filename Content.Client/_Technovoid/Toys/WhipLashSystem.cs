using System.Numerics;
using Content.Client.Weapons.Melee.Components;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Toys;

[RegisterComponent]
public sealed partial class TechnovoidWhipLashVisualsComponent : Component
{
    [DataField(required: true)]
    public Color Edge;

    [DataField(required: true)]
    public Color Body;

    [DataField(required: true)]
    public Color Shine;

    [ViewVariables]
    public TimeSpan Started;
}

public sealed partial class WhipLashSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidWhipLashVisualsComponent, ComponentStartup>(OnStartup);
        _overlays.AddOverlay(new WhipLashOverlay(EntityManager, _timing));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay<WhipLashOverlay>();
    }

    private void OnStartup(Entity<TechnovoidWhipLashVisualsComponent> ent, ref ComponentStartup args)
    {
        ent.Comp.Started = _timing.RealTime;
    }
}

public sealed class WhipLashOverlay(IEntityManager entities, IGameTiming timing) : Overlay
{
    private const float Crack = 0.16f;
    private const float Hold = 0.21f;
    private const float End = 0.42f;
    private const float Flash = 0.09f;
    private const float Pixel = 1f / 32f;
    private const float Short = 0.45f;
    private const float Loop = 0.34f;
    private const float Fold = 2.7f;
    private const float Sway = 1.5f;
    private const float Reach = 0.2f;
    private const float Shortest = 0.1f;
    private const int Steps = 96;
    private const int Braid = 3;
    private static readonly Vector2 Hand = new(0f, -0.1f);
    private static readonly Color Spark = Color.FromHex("#FFF6D6");
    private static readonly Color Glow = Color.FromHex("#FFD678");

    private readonly List<Vector2i> _cells = new();

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye is not { } eye)
            return;

        var transforms = entities.System<SharedTransformSystem>();
        var handle = args.WorldHandle;
        var lashes = entities.EntityQueryEnumerator<TechnovoidWhipLashVisualsComponent, WeaponArcVisualsComponent, TransformComponent>();
        while (lashes.MoveNext(out var lash, out var arc, out var xform))
        {
            var time = (float) (timing.RealTime - lash.Started).TotalSeconds;
            if (time >= End
                || xform.MapID != args.MapId
                || !entities.TryGetComponent(arc.User, out TransformComponent? holder)
                || holder.MapID != args.MapId)
            {
                continue;
            }

            var origin = transforms.GetWorldPosition(holder);
            var target = eye.Rotation.RotateVec(transforms.GetWorldPosition(xform) - origin);
            if (target.Length() < Shortest)
                continue;

            var hand = target.Normalized() * Reach + Hand;
            handle.SetTransform(Matrix3Helpers.CreateTransform(origin, -eye.Rotation));
            Bend(time, hand, target - hand);
            DrawCord(handle, lash);
            DrawSpark(handle, (time - Crack) / Flash);
        }

        handle.SetTransform(Matrix3x2.Identity);
    }

    private void Bend(float time, Vector2 hand, Vector2 reach)
    {
        var turn = MathF.Atan2(reach.Y, reach.X);
        var side = reach.X >= 0f ? 1f : -1f;
        var flight = Math.Clamp(time / Crack, 0f, 1f);
        var roll = flight * 0.6f + Smooth(flight) * 0.4f;
        var front = roll * (1f + Loop) - Loop;
        var back = MathF.Max(0f, (time - Hold) / (End - Hold));
        var length = reach.Length() * (time < Crack ? Short + (1f - Short) * roll : 1f - back * back);
        var point = hand;
        _cells.Clear();
        _cells.Add(ToCell(point));
        for (var i = 1; i <= Steps; i++)
        {
            var along = i / (float) Steps;
            var bend = time < Crack
                ? Fold * Smooth((along - front) / Loop)
                : Sway * back * MathF.Sin(MathF.Tau * (1.1f * along - back * 0.8f)) * (0.3f + along);
            var angle = turn + side * bend;
            point += new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (length / Steps);
            _cells.Add(ToCell(point));
        }
    }

    private void DrawCord(DrawingHandleWorld handle, TechnovoidWhipLashVisualsComponent lash)
    {
        for (var i = 0; i < _cells.Count; i++)
        {
            var size = GetSize(i);
            var corner = _cells[i] - new Vector2i(size / 2, size / 2);
            Fill(handle, corner - new Vector2i(1, 0), size + 2, size, lash.Edge);
            Fill(handle, corner - new Vector2i(0, 1), size, size + 2, lash.Edge);
        }

        for (var i = 0; i < _cells.Count; i++)
        {
            var size = GetSize(i);
            var corner = _cells[i] - new Vector2i(size / 2, size / 2);
            Fill(handle, corner, size, size, lash.Body);
            if (i / Braid % 2 == 1)
                Fill(handle, corner + new Vector2i(0, size - 1), size, 1, lash.Shine);
        }
    }

    private void DrawSpark(DrawingHandleWorld handle, float progress)
    {
        if (progress is < 0f or >= 1f)
            return;

        var tip = _cells[^1];
        var near = (int) (progress * 4f);
        for (var ray = near; ray <= near + 3; ray++)
        {
            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    var straight = x == 0 != (y == 0);
                    if (straight || x != 0 && ray < near + 2)
                        Fill(handle, tip + new Vector2i(x, y) * ray, 1, 1, straight ? Spark : Glow);
                }
            }
        }
    }

    private static void Fill(DrawingHandleWorld handle, Vector2i corner, int width, int height, Color color)
    {
        handle.DrawRect(new Box2(corner.X * Pixel, corner.Y * Pixel, (corner.X + width) * Pixel, (corner.Y + height) * Pixel), color);
    }

    private static int GetSize(int step)
    {
        return step < Steps * 0.12f ? 3 : step < Steps * 0.6f ? 2 : 1;
    }

    private static Vector2i ToCell(Vector2 point)
    {
        return new Vector2i((int) MathF.Round(point.X / Pixel), (int) MathF.Round(point.Y / Pixel));
    }

    private static float Smooth(float value)
    {
        var part = Math.Clamp(value, 0f, 1f);
        return part * part * (3f - 2f * part);
    }
}
