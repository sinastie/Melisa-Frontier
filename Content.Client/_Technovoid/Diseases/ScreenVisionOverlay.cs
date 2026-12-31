using System.Numerics;
using Content.Shared._Technovoid.Diseases;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Client._Technovoid.Diseases;

public sealed class ScreenVisionOverlay : Overlay
{
    private const float FlashEvery = 7f;
    private const float FlashTime = 2.4f;
    private static readonly ProtoId<ShaderPrototype> MaskShader = "GradientCircleMask";
    private static readonly ProtoId<ShaderPrototype> GreyShader = "GreyscaleFullscreen";
    private static readonly (DiseaseVision Vision, Vector3 Color, float Alpha)[] Rims =
    [
        (DiseaseVision.Heat, new Vector3(0.62f, 0.25f, 0.12f), 0.4f),
        (DiseaseVision.Cold, new Vector3(0.42f, 0.56f, 0.64f), 0.4f),
        (DiseaseVision.Ink, new Vector3(0.015f, 0.02f, 0.025f), 0.88f),
        (DiseaseVision.Dusk, new Vector3(0.03f, 0.02f, 0.035f), 0.8f),
        (DiseaseVision.Blush, new Vector3(0.6f, 0.3f, 0.36f), 0.3f),
        (DiseaseVision.Flash, new Vector3(0.88f, 0.88f, 0.84f), 0.5f),
    ];

    private readonly AilmentVisionSystem _visions;
    private readonly ShaderInstance _grey;
    private readonly ShaderInstance[] _rims = new ShaderInstance[Rims.Length];

    public override OverlaySpace Space => OverlaySpace.WorldSpace;
    public override bool RequestScreenTexture => _visions.Power(DiseaseVision.Grey) > 0f;

    public ScreenVisionOverlay(AilmentVisionSystem visions, IPrototypeManager prototypes)
    {
        _visions = visions;
        _grey = prototypes.Index(GreyShader).InstanceUnique();
        for (var i = 0; i < _rims.Length; i++)
            _rims[i] = prototypes.Index(MaskShader).InstanceUnique();
    }

    protected override void DisposeBehavior()
    {
        _grey.Dispose();
        foreach (var rim in _rims)
            rim.Dispose();

        base.DisposeBehavior();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _visions.IsOwn(args.Viewport.Eye);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var grey = _visions.Power(DiseaseVision.Grey);
        if (grey > 0f && ScreenTexture != null)
        {
            _grey.SetParameter("SCREEN_TEXTURE", ScreenTexture);
            handle.UseShader(_grey);
            handle.DrawRect(args.WorldBounds, Color.White.WithAlpha(Math.Clamp(grey, 0f, 1f)));
        }

        var reach = args.ViewportBounds.Width;
        for (var i = 0; i < Rims.Length; i++)
        {
            var (vision, color, alpha) = Rims[i];
            var power = Math.Clamp(_visions.Power(vision) * Beat(vision), 0f, 1f);
            if (power <= 0.01f)
                continue;

            var outer = MathHelper.Lerp(1.1f, 0.55f, power) * reach;
            var inner = MathHelper.Lerp(0.6f, 0.14f, power) * reach;
            var shader = _rims[i];
            shader.SetParameter("time", 0f);
            shader.SetParameter("color", color);
            shader.SetParameter("darknessAlphaOuter", alpha * power);
            shader.SetParameter("outerCircleRadius", outer);
            shader.SetParameter("outerCircleMaxRadius", outer);
            shader.SetParameter("innerCircleRadius", inner);
            shader.SetParameter("innerCircleMaxRadius", inner);
            handle.UseShader(shader);
            handle.DrawRect(args.WorldBounds, Color.White);
        }

        handle.UseShader(null);
    }

    private float Beat(DiseaseVision vision)
    {
        if (_visions.Calm)
            return vision == DiseaseVision.Flash ? 0.35f : 0.9f;

        var clock = _visions.Clock;
        if (vision != DiseaseVision.Flash)
            return 0.9f + MathF.Sin(clock * 1.1f + (int) vision) * 0.1f;

        var moment = clock % FlashEvery;
        return moment < FlashTime ? MathF.Sin(moment / FlashTime * MathF.PI) : 0f;
    }
}
