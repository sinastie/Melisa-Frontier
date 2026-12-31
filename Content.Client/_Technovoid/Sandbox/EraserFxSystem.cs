using Content.Shared._Technovoid.Sandbox;
using Robust.Client.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Sandbox;

public sealed partial class EraserFxSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IGameTiming _timing = default!;

    public const float ErasedLife = 0.9f;

    public readonly List<(EntityCoordinates Spot, bool Erased, TimeSpan Born)> Effects = new();
    private EraserFxOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<EraserFxEvent>(OnFx);
        _overlay = new EraserFxOverlay(EntityManager, _timing, this);
        _overlays.AddOverlay(_overlay);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
        Effects.Clear();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (Effects.Count == 0)
            return;

        var now = _timing.RealTime;
        Effects.RemoveAll(effect => (now - effect.Born).TotalSeconds > Life(effect.Erased));
    }

    public static float Life(bool erased)
    {
        return erased ? ErasedLife : EraserFxEvent.Window;
    }

    private void OnFx(EraserFxEvent args)
    {
        Effects.Add((GetCoordinates(args.Spot), args.Erased, _timing.RealTime));
    }
}
