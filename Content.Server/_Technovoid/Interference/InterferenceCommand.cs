using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._Technovoid.Interference;

[AdminCommand(AdminFlags.Fun)]
public sealed partial class InterferenceCommand : LocalizedEntityCommands
{
    [Dependency] private InterferenceCloudSystem _interference = default!;

    public override string Command => "interference";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player?.AttachedEntity is not { } player || EntityManager.GetComponent<TransformComponent>(player).GridUid is not { } grid)
        {
            shell.WriteError(Loc.GetString("cmd-interference-no-grid"));
            return;
        }

        shell.WriteLine(Loc.GetString(_interference.TrySend(grid) ? "cmd-interference-done" : "cmd-interference-busy"));
    }
}
