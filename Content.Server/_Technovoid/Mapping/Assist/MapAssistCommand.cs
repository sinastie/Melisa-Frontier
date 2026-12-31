using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._Technovoid.Mapping.Assist;

[AdminCommand(AdminFlags.Mapping)]
public sealed partial class MapAssistCommand : LocalizedEntityCommands
{
    [Dependency] private MapAssistSystem _assist = default!;

    public override string Command => "mapassist";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player is not { } player)
        {
            shell.WriteError(Loc.GetString("shell-cannot-run-command-from-server"));
            return;
        }

        _assist.Toggle(player);
    }
}
