using Robust.Client.Graphics;
using Robust.Shared.Enums;

namespace Content.Client._Technovoid.Diseases.Glitches;

public sealed class EyelidOverlay(GlitchSystem glitches) : Overlay
{
    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return glitches.Lids > 0f && glitches.IsOwn(args.Viewport.Eye);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var bounds = args.ViewportBounds;
        var lid = bounds.Height * 0.5f * glitches.Lids;
        args.ScreenHandle.DrawRect(new UIBox2(bounds.Left, bounds.Top, bounds.Right, bounds.Top + lid), Color.Black);
        args.ScreenHandle.DrawRect(new UIBox2(bounds.Left, bounds.Bottom - lid, bounds.Right, bounds.Bottom), Color.Black);
    }
}
