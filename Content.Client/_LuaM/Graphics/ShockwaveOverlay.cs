using System.Numerics;
using Content.Client._Technovoid.Explosion;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Client._LuaM.Graphics;

public sealed partial class ShockwaveOverlay : Overlay
{
    private const int MaxWaves = 8;
    private const float Duration = 0.7f;
    private const float ArtPixels = 32f;
    private const float FrontPixels = 6f;
    private static readonly ProtoId<ShaderPrototype> Shader = "LuaMShockwave";

    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly BlastSystem _blasts;
    private readonly ShaderInstance _shader;
    private readonly Vector2[] _centers = new Vector2[MaxWaves];
    private readonly float[] _radii = new float[MaxWaves];
    private readonly float[] _strength = new float[MaxWaves];

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;
    public override bool RequestScreenTexture => true;

    public ShockwaveOverlay()
    {
        IoCManager.InjectDependencies(this);
        _blasts = _entities.System<BlastSystem>();
        _shader = _prototypes.Index(Shader).InstanceUnique();
        ZIndex = 1001;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye == null || args.Viewport.Eye != _eye.CurrentEye)
            return false;

        foreach (var blast in _blasts.Blasts)
        {
            if (Visible(blast, args))
                return true;
        }

        return false;
    }

    private static bool Visible(Blast blast, in OverlayDrawArgs args)
    {
        return !blast.Vacuum
            && blast.Time < Duration
            && blast.Style.Wave > 0f
            && blast.Map == args.MapId
            && args.WorldAABB.Enlarged(Radius(blast) + 1f).Contains(blast.WorldCenter);
    }

    private static float Radius(Blast blast)
    {
        return blast.Reach * 2.3f * (1f - MathF.Exp(-blast.Time * 4.6f));
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null)
            return;

        var viewport = args.Viewport;
        var scale = ScreenWorldMapping.From(viewport).PixelsPerMeter / ArtPixels;
        Array.Clear(_strength);
        var count = 0;
        for (var i = _blasts.Blasts.Count - 1; i >= 0 && count < MaxWaves; i--)
        {
            var blast = _blasts.Blasts[i];
            if (!Visible(blast, args))
                continue;

            var center = viewport.WorldToLocal(blast.WorldCenter);
            center.Y = viewport.Size.Y - center.Y;
            _centers[count] = center;
            _radii[count] = Radius(blast) * ArtPixels + FrontPixels;
            _strength[count] = blast.Style.Wave * (9f + blast.Reach * 1.9f) * MathF.Pow(1f - blast.Time / Duration, 1.25f);
            count++;
        }

        if (count == 0)
            return;

        _shader.SetParameter("sceneTexture", ScreenTexture);
        _shader.SetParameter("center", _centers);
        _shader.SetParameter("radius", _radii);
        _shader.SetParameter("strength", _strength);
        _shader.SetParameter("scale", scale);
        _shader.SetParameter("artPixel", PixelArt.Size(viewport));
        var world = args.WorldHandle;
        world.UseShader(_shader);
        world.DrawRect(args.WorldBounds, Color.White);
        world.UseShader(null);
    }

    protected override void DisposeBehavior()
    {
        _shader.Dispose();
        base.DisposeBehavior();
    }
}
