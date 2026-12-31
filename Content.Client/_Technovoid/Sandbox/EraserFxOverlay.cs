using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Sandbox;

public sealed class EraserFxOverlay : Overlay
{
    private const int Shards = 22;
    private const float Golden = 2.39996f;
    private const float Arm = 0.24f;
    private const float Thick = 0.05f;

    private readonly IEntityManager _entities;
    private readonly IGameTiming _timing;
    private readonly EraserFxSystem _fx;
    private readonly SharedTransformSystem _transform;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public EraserFxOverlay(IEntityManager entities, IGameTiming timing, EraserFxSystem fx)
    {
        _entities = entities;
        _timing = timing;
        _fx = fx;
        _transform = entities.System<SharedTransformSystem>();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _fx.Effects.Count > 0;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var now = _timing.RealTime;
        foreach (var (spot, erased, born) in _fx.Effects)
        {
            if (!_entities.TryGetComponent(spot.EntityId, out TransformComponent? xform) || xform.MapID != args.MapId)
                continue;

            var time = (float) ((now - born).TotalSeconds / EraserFxSystem.Life(erased));
            if (time is < 0f or > 1f)
                continue;

            var center = Vector2.Transform(spot.Position, _transform.GetWorldMatrix(spot.EntityId));
            if (erased)
                DrawErased(handle, center, time);
            else
                DrawArmed(handle, center, time);
        }
    }

    private static void DrawArmed(DrawingHandleWorld handle, Vector2 center, float time)
    {
        var half = 0.5f + 0.5f * MathF.Pow(1f - time, 3f);
        var fade = MathF.Min(1f, (1f - time) * 4f);
        var color = HudPalette.Bad.WithAlpha(fade);
        handle.DrawCircle(center, half * 0.9f, HudPalette.Bad.WithAlpha(0.18f * fade));
        for (var corner = 0; corner < 4; corner++)
        {
            var side = new Vector2(corner % 2 == 0 ? -1f : 1f, corner < 2 ? -1f : 1f);
            var point = center + side * half;
            Bar(handle, point, point - new Vector2(side.X * Arm, side.Y * Thick), color);
            Bar(handle, point, point - new Vector2(side.X * Thick, side.Y * Arm), color);
        }
    }

    private static void DrawErased(DrawingHandleWorld handle, Vector2 center, float time)
    {
        var ease = 1f - MathF.Pow(1f - time, 3f);
        var fade = 1f - time;
        var flash = MathF.Max(0f, 1f - time * 4f);
        handle.DrawCircle(center, 0.3f + 0.7f * ease, HudPalette.Cream.WithAlpha(0.7f * flash));
        for (var ring = 0; ring < 3; ring++)
            handle.DrawCircle(center, 0.3f + 1.4f * ease - ring * 0.03f, HudPalette.Bad.WithAlpha(fade), false);

        for (var shard = 0; shard < Shards; shard++)
        {
            var angle = new Angle(shard * Golden);
            var reach = 0.5f + shard * 7 % 11 / 11f * 1.2f;
            var size = (0.08f + shard % 3 * 0.04f) * fade;
            var point = center + angle.ToVec() * reach * ease;
            var color = shard % 3 == 0 ? HudPalette.Cream : HudPalette.Bad;
            handle.DrawRect(new Box2Rotated(Box2.CenteredAround(point, new Vector2(size)), new Angle(angle.Theta + time * 6f), point), color.WithAlpha(fade));
        }
    }

    private static void Bar(DrawingHandleWorld handle, Vector2 from, Vector2 to, Color color)
    {
        handle.DrawRect(new Box2(Vector2.Min(from, to), Vector2.Max(from, to)), color);
    }
}
