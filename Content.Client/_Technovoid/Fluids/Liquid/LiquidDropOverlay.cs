using System.Numerics;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Client._Technovoid.Fluids.Liquid;

public sealed class LiquidDropOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> LitShader = "LuaMLiquidLit";
    private const float Pixel = 1f / EyeManager.PixelsPerMeter;
    private const float ShadowAlpha = 0.18f;
    private const int MaxTail = 4;

    private readonly LiquidSystem _system;
    private readonly SharedTransformSystem _transforms;
    private readonly ShaderInstance _lit;
    private readonly LiquidBatch _batch = new();
    private readonly List<EntityUid> _frames = new();

    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities | OverlaySpace.WorldSpaceBelowFOV;

    public LiquidDropOverlay(LiquidSystem system, IPrototypeManager prototypes, SharedTransformSystem transforms)
    {
        _system = system;
        _transforms = transforms;
        _lit = prototypes.Index(LitShader).InstanceUnique();
        ZIndex = (int) Content.Shared.DrawDepth.DrawDepth.Puddles + 1;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _system.Drops.Count > 0;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        _frames.Clear();
        foreach (var drop in _system.Drops)
        {
            if (!_frames.Contains(drop.Frame))
                _frames.Add(drop.Frame);
        }

        var handle = args.WorldHandle;
        var shadows = args.Space == OverlaySpace.WorldSpaceEntities;
        handle.UseShader(_lit);
        foreach (var frame in _frames)
        {
            if (!_system.IsOn(frame, args.MapId))
                continue;

            var world = _transforms.GetWorldMatrix(frame);
            if (!Matrix3x2.Invert(world, out var inverse))
                continue;

            var view = inverse.TransformBox(args.WorldBounds).Enlarged(1f);
            var up = _system.UpIn(frame);
            _batch.Clear();
            foreach (var drop in _system.Drops)
            {
                if (drop.Frame != frame || !view.Contains(drop.Position))
                    continue;

                if (shadows)
                    AddShadow(drop);
                else
                    AddDrop(drop, up);
            }

            handle.SetTransform(world);
            _batch.Draw(handle, Texture.White);
        }

        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(null);
    }

    private void AddShadow(in LiquidDrop drop)
    {
        var width = Width(drop.Size);
        if (drop.Adrift > 0f || width <= Pixel || drop.Height <= 0.06f && drop.Size <= 0.02f)
            return;

        Add(drop.Position, new Vector2(width, Pixel), Vector3.Zero, ShadowAlpha);
    }

    private void AddDrop(in LiquidDrop drop, Vector2 up)
    {
        var width = Width(drop.Size);
        var spot = drop.Position + up * drop.Height;
        var velocity = drop.Velocity + up * drop.Lift;
        var speed = velocity.Length();
        var tail = Math.Min(MaxTail, (int) (speed * 0.34f * (drop.Size / 0.025f)));
        var back = speed > 0.001f ? velocity / speed * Pixel : Vector2.Zero;
        var alpha = drop.Material.Density < 1f ? 0.55f : 1f;
        var color = drop.Material.Color * 0.95f;
        for (var i = tail; i > 0; i--)
            Add(spot - back * i, new Vector2(Pixel), color, alpha * (1f - i / (tail + 1f) * 0.55f));

        Add(spot, new Vector2(width), color, alpha);
        if (width > Pixel)
            Add(spot, new Vector2(Pixel), Vector3.Min(color * 1.35f, Vector3.One), alpha);
    }

    private static float Width(float size)
    {
        return MathF.Max(1f, MathF.Round(size * 2f / Pixel * 0.62f)) * Pixel;
    }

    private void Add(Vector2 spot, Vector2 size, Vector3 color, float alpha)
    {
        var from = new Vector2(MathF.Round(spot.X / Pixel), MathF.Round(spot.Y / Pixel)) * Pixel;
        _batch.Add(from, from + size, Vector2.Zero, Vector2.One, Vector2.Zero, new Color(color.X, color.Y, color.Z, alpha));
    }

    protected override void DisposeBehavior()
    {
        _lit.Dispose();
        base.DisposeBehavior();
    }
}
