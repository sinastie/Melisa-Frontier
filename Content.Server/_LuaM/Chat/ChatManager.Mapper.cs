using System.Linq;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.Database;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server.Chat.Managers;

internal sealed partial class ChatManager
{
    private void SendMapperChat(ICommonSession player, string message)
    {
        if (!_adminManager.HasAdminFlag(player, AdminFlags.Mapping))
            return;

        var wrapped = Loc.GetString("chat-manager-send-admin-chat-wrap-message",
            ("adminChannelName", Loc.GetString("chat-manager-mapper-channel-name")),
            ("playerName", player.Name),
            ("message", FormattedMessage.EscapeText(message)));

        foreach (var client in _adminManager.Mappers.Select(mapper => mapper.Channel).ToArray())
        {
            var heard = client != player.Channel;
            ChatMessageToOne(ChatChannel.Mapper,
                message,
                wrapped,
                default,
                false,
                client,
                audioPath: heard ? _netConfigManager.GetClientCVar(client, CCVars.AdminChatSoundPath) : default,
                audioVolume: heard ? _netConfigManager.GetClientCVar(client, CCVars.AdminChatSoundVolume) : default,
                author: player.UserId);
        }

        _adminLogger.Add(LogType.Chat, $"Mapper chat from {player:Player}: {message}");
    }
}
