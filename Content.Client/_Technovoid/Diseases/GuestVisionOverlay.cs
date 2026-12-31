using System.Numerics;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Utility;

namespace Content.Client._Technovoid.Diseases;

public sealed class GuestVisionOverlay(AilmentVisionSystem visions, SpriteSystem sprites, SharedTransformSystem transform) : Overlay
{
    private readonly Texture _guest = sprites.Frame0(new SpriteSpecifier.Rsi(FloorVisionOverlay.Sheet, "guest"));

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return visions.IsOwn(args.Viewport.Eye) && visions is { Grid: not null, Guest: not null };
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (visions.Grid is not { } grid || visions.Guest is not { } guest)
            return;

        var spot = Vector2.Transform(guest, transform.GetWorldMatrix(grid));
        var turn = args.Viewport.Eye?.Rotation ?? Angle.Zero;
        var clock = visions.Clock;
        var handle = args.WorldHandle;
        var alpha = visions.GuestShade * (visions.Calm ? 0.85f : 0.84f + MathF.Sin(clock * 3f) * 0.06f);
        handle.DrawTextureRect(_guest, new Box2Rotated(Box2.CenteredAround(spot, Vector2.One), -turn, spot), Color.White.WithAlpha(alpha));
        if (visions.Calm || BlightNoise.Hash((int) (clock * 6f), 1, 3) < 0.85f)
            return;

        var shift = spot + (-turn).RotateVec(new Vector2(0.06f, 0f));
        handle.DrawTextureRect(_guest, new Box2Rotated(Box2.CenteredAround(shift, Vector2.One), -turn, shift), Color.White.WithAlpha(alpha * 0.5f));
    }
}
