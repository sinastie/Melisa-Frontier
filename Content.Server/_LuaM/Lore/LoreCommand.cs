using Content.Server.Administration;
using Content.Server.EUI;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._LuaM.Lore;

[AdminCommand(AdminFlags.Host)]
public sealed partial class LoreCommand : LocalizedCommands
{
    [Dependency] private EuiManager _eui = default!;

    public override string Command => "lore";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player is not { } player)
        {
            shell.WriteError(Loc.GetString("shell-cannot-run-command-from-server"));
            return;
        }

        _eui.OpenEui(new LoreEditorEui(), player);
    }
}
