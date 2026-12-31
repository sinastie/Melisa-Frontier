using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Mapping;

public sealed class GridGlueOverlay : Overlay
{
    private readonly IEntityManager _entities;
    private readonly IGameTiming _timing;
    private readonly GridGlueFxSystem _fx;
    private readonly SharedTransformSystem _transform;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public GridGlueOverlay(IEntityManager entities, IGameTiming timing, GridGlueFxSystem fx)
    {
        _entities = entities;
        _timing = timing;
        _fx = fx;
        _transform = entities.System<SharedTransformSystem>();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _fx.Flashes.Count > 0;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var now = _timing.RealTime;
        foreach (var (spot, glued, born) in _fx.Flashes)
        {
            if (!_entities.TryGetComponent(spot.EntityId, out TransformComponent? xform) || xform.MapID != args.MapId)
                continue;

            var life = glued ? GridGlueFxSystem.GluedLife : GridGlueFxSystem.LooseLife;
            var time = (float) ((now - born).TotalSeconds / life);
            if (time is < 0f or > 1f)
                continue;

            handle.SetTransform(_transform.GetWorldMatrix(spot.EntityId));
            var fade = 1f - time;
            if (glued)
            {
                var burst = MathF.Max(0f, 1f - time * 3f);
                var size = 0.4f + 0.6f * MathF.Min(1f, time * 4f);
                handle.DrawRect(Box2.CenteredAround(spot.Position, new Vector2(size)), HudPalette.Good.WithAlpha(0.45f * fade));
                handle.DrawRect(Box2.CenteredAround(spot.Position, new Vector2(size)), Color.White.WithAlpha(0.6f * burst));
                handle.DrawRect(Box2.CenteredAround(spot.Position, new Vector2(0.96f)), HudPalette.Good.WithAlpha(0.9f * fade), false);
                continue;
            }

            var pulse = 0.5f + 0.5f * MathF.Cos(time * MathF.PI * 6f);
            handle.DrawRect(Box2.CenteredAround(spot.Position, Vector2.One), HudPalette.Caution.WithAlpha(0.25f * fade * pulse));
            handle.DrawRect(Box2.CenteredAround(spot.Position, new Vector2(0.96f)), HudPalette.Caution.WithAlpha(fade), false);
        }

        handle.SetTransform(Matrix3x2.Identity);
    }
}
