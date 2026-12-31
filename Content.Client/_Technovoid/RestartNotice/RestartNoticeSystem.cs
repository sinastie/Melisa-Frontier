using Content.Shared._Technovoid.RestartNotice;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.RestartNotice;

public sealed partial class RestartNoticeSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    private TimeSpan? _restartAt;

    public TimeSpan? Left => _restartAt - _timing.RealTime;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<RestartNoticeEvent>(ev => _restartAt = _timing.RealTime + ev.Left);
    }
}
