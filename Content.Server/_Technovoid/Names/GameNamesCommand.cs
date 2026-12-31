using Content.Server._Technovoid.Lore;
using Content.Server.Administration;
using Content.Server.EUI;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._Technovoid.Names;

[AdminCommand(AdminFlags.Host)]
public sealed partial class GameNamesCommand : LocalizedCommands
{
    [Dependency] private EuiManager _eui = default!;

    public override string Command => "gamenames";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player is not { } player)
        {
            shell.WriteError(Loc.GetString("shell-cannot-run-command-from-server"));
            return;
        }

        _eui.OpenEui(new LoreChangesEui(true), player);
    }
}
