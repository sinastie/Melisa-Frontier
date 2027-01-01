using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._Technovoid.Command;

[AdminCommand(AdminFlags.Host)]
public sealed partial class MobCommandCommand : LocalizedEntityCommands
{
    [Dependency] private TechnovoidCommandSystem _command = default!;

    public override string Command => "mobcommand";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player?.AttachedEntity is not { } user || !_command.Toggle(user, null))
            shell.WriteError(Loc.GetString("mobcommand-denied"));
    }
}
