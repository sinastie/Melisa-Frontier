using Content.Shared._LuaM.Mapping;
using Robust.Client.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._LuaM.Mapping;

public sealed partial class GridGlueFxSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IGameTiming _timing = default!;

    public const float GluedLife = 0.9f;
    public const float LooseLife = 1.8f;
    private const int Limit = 2048;

    public readonly List<(EntityCoordinates Spot, bool Glued, TimeSpan Born)> Flashes = new();
    private GridGlueOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<GridGlueFxEvent>(OnFx);
        _overlay = new GridGlueOverlay(EntityManager, _timing, this);
        _overlays.AddOverlay(_overlay);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
        Flashes.Clear();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (Flashes.Count == 0)
            return;

        var now = _timing.RealTime;
        Flashes.RemoveAll(flash => (now - flash.Born).TotalSeconds > (flash.Glued ? GluedLife : LooseLife));
    }

    private void OnFx(GridGlueFxEvent args)
    {
        var now = _timing.RealTime;
        foreach (var spot in args.Glued)
            Add(GetCoordinates(spot), true, now);
        foreach (var spot in args.Loose)
            Add(GetCoordinates(spot), false, now);
    }

    private void Add(EntityCoordinates spot, bool glued, TimeSpan now)
    {
        if (Flashes.Count >= Limit)
            Flashes.RemoveAt(0);
        Flashes.Add((spot, glued, now));
    }
}
