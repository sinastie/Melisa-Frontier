using System.Numerics;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._Technovoid.AdminArrival;

public abstract class AdminArrivalOverlay : Overlay
{
    private const float Reach = 10f;

    private readonly AdminArrivalSystem _system;
    private readonly ArrivalPainter _painter;
    private readonly bool _front;

    protected AdminArrivalOverlay(AdminArrivalSystem system, ArrivalPainter painter, bool front)
    {
        _system = system;
        _painter = painter;
        _front = front;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _system.Frames.Count > 0;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var rotation = Matrix3Helpers.CreateRotation(-(args.Viewport.Eye?.Rotation ?? Angle.Zero));
        var view = args.WorldAABB.Enlarged(Reach);
        foreach (var frame in _system.Frames)
        {
            if (!_system.TryPlace(frame.Uid, args.MapId, out var position) || !view.Contains(position))
                continue;

            handle.SetTransform(Matrix3x2.Multiply(rotation, Matrix3Helpers.CreateTranslation(position)));
            _painter.Paint(handle, _front, frame.Look, frame.Moment, frame.Seed);
        }

        handle.UseShader(null);
        handle.SetTransform(Matrix3x2.Identity);
    }
}

public sealed class AdminArrivalBackOverlay : AdminArrivalOverlay
{
    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities;

    public AdminArrivalBackOverlay(AdminArrivalSystem system, ArrivalPainter painter) : base(system, painter, false)
    {
        ZIndex = (int) DrawDepth.BelowMobs;
    }
}

public sealed class AdminArrivalFrontOverlay : AdminArrivalOverlay
{
    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    public AdminArrivalFrontOverlay(AdminArrivalSystem system, ArrivalPainter painter) : base(system, painter, true)
    {
    }
}
