using System.Runtime.InteropServices;
using Robust.Server;
using Robust.Shared.Asynchronous;

namespace Content.Server._LuaM.Server;

public sealed partial class GracefulStopSystem : EntitySystem
{
    [Dependency] private IBaseServer _server = default!;
    [Dependency] private ITaskManager _tasks = default!;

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
        _tasks.RunOnMainThread(() => _server.Shutdown(Loc.GetString("server-graceful-stop")));
    }
}
