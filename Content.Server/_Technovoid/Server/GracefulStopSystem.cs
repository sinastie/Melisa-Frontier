using System.Runtime.InteropServices;
using Content.Server._Technovoid.RestartNotice;
using Robust.Server;
using Robust.Shared.Asynchronous;

namespace Content.Server._Technovoid.Server;

public sealed partial class GracefulStopSystem : EntitySystem
{
    [Dependency] private IBaseServer _server = default!;
    [Dependency] private ITaskManager _tasks = default!;
    [Dependency] private RestartNoticeSystem _notice = default!;

    private PosixSignalRegistration? _term;

    public override void Initialize()
    {
        base.Initialize();

        if (OperatingSystem.IsLinux())
            _term = PosixSignalRegistration.Create(PosixSignal.SIGTERM, OnTerm);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _term?.Dispose();
        _term = null;
    }

    private void OnTerm(PosixSignalContext context)
    {
        context.Cancel = true;
        _tasks.RunOnMainThread(() => _server.Shutdown(Loc.GetString(_notice.Left == null ? "server-graceful-stop" : "restart-notice-shutdown")));
    }
}
