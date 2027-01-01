using System.Numerics;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Client._Technovoid.Diseases;

public sealed class AcheOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> Shader = "TechnovoidAche";

    private readonly AilmentVisionSystem _visions;
    private readonly ShaderInstance _shader;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;
    public override bool RequestScreenTexture => IsShown;

    private bool IsShown => _visions.Pain > 0f || _visions.Stab > 0f || _visions.Twin > 0f;

    public AcheOverlay(AilmentVisionSystem visions, IPrototypeManager prototypes)
    {
        _visions = visions;
        _shader = prototypes.Index(Shader).InstanceUnique();
        ZIndex = 5;
    }

    protected override void DisposeBehavior()
    {
        _shader.Dispose();
        base.DisposeBehavior();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return IsShown && _visions.IsOwn(args.Viewport.Eye);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null)
            return;

        var handle = args.WorldHandle;
        _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
        _shader.SetParameter("pain", _visions.Pain);
        _shader.SetParameter("beat", _visions.Beat);
        _shader.SetParameter("stab", _visions.Stab);
        _shader.SetParameter("twin", _visions.Twin);
        _shader.SetParameter("motion", _visions.Calm ? 0f : 1f);
        _shader.SetParameter("temple", new Vector2(0.5f + 0.3f * _visions.Side, 0.66f));
        handle.UseShader(_shader);
        handle.DrawRect(args.WorldBounds, Color.White);
        handle.UseShader(null);
    }
}
