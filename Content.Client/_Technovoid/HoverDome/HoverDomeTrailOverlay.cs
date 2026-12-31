using System.Numerics;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._Technovoid.HoverDome;

public readonly record struct HoverDomeTrace(EntityCoordinates Spot, Color Tint, TimeSpan Born);

public sealed partial class HoverDomeTrailOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const float Strength = 0.22f;
    private static readonly Vector2 Corner = new(-1f, -0.6875f);
    private static readonly TimeSpan Life = TimeSpan.FromSeconds(0.2);
    private static readonly SpriteSpecifier.Rsi Glass =
        new(new ResPath("/Textures/_Technovoid/Objects/Vehicles/hover_dome_glass.rsi"), "dome");

    private readonly Queue<HoverDomeTrace> _traces = new();

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities;

    public HoverDomeTrailOverlay()
    {
        IoCManager.InjectDependencies(this);
    }

    public void Add(HoverDomeTrace trace)
    {
        _traces.Enqueue(trace);
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        while (_traces.TryPeek(out var trace) && _timing.RealTime - trace.Born >= Life)
            _traces.Dequeue();

        return _traces.Count > 0;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var transform = _entities.System<SharedTransformSystem>();
        var texture = _entities.System<SpriteSystem>().Frame0(Glass);
        var turn = -(args.Viewport.Eye?.Rotation ?? Angle.Zero);
        var handle = args.WorldHandle;
        foreach (var trace in _traces)
        {
            if (!trace.Spot.IsValid(_entities))
                continue;

            var spot = transform.ToMapCoordinates(trace.Spot);
            if (spot.MapId != args.MapId)
                continue;

            var left = 1f - (float) ((_timing.RealTime - trace.Born) / Life);
            handle.SetTransform(Matrix3Helpers.CreateTransform(spot.Position, turn));
            handle.DrawTexture(texture, Corner, trace.Tint.WithAlpha(left * Strength));
        }

        handle.SetTransform(Matrix3x2.Identity);
    }
}
