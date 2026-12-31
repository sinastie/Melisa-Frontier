using Content.Server.EUI;
using Content.Shared._Technovoid.Lore;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._Technovoid.Lore;

[AnyCommand]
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

        LoreBlockKind? filter = null;
        if (args.Length > 0 && Enum.TryParse<LoreBlockKind>(args[0], true, out var parsed))
            filter = parsed;

        _eui.OpenEui(new LoreEditorEui(filter), player);
    }
}
