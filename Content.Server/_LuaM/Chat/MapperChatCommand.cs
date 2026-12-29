using Content.Server.Administration;
using Content.Server.Chat.Managers;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._LuaM.Chat;

[AdminCommand(AdminFlags.Mapping)]
public sealed partial class MapperChatCommand : LocalizedCommands
{
    [Dependency] private IChatManager _chat = default!;

    public override string Command => "msay";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player is not { } player)
        {
            shell.WriteError(Loc.GetString("shell-cannot-run-command-from-server"));
            return;
        }

        var message = string.Join(" ", args).Trim();
        if (message.Length > 0)
            _chat.TrySendOOCMessage(player, message, OOCChatType.Mapper);
    }
}
