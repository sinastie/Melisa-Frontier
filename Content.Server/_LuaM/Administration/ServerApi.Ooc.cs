using System.Threading.Tasks;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Shared.Chat;
using Content.Shared.Database;
using Robust.Server.ServerStatus;
using Robust.Shared.Utility;

namespace Content.Server.Administration;

public sealed partial class ServerApi
{
    private const int OocNameLimit = 32;
    private const int OocTextLimit = 500;
    private static readonly Color HostOocColor = Color.FromHex("#FF9326");

    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private IAdminLogManager _adminLogger = default!;

    private async Task ActionSendOoc(IStatusHandlerContext context)
    {
        var body = await ReadJson<OocActionBody>(context);
        if (body == null)
            return;

        var name = body.Name.Trim();
        var text = body.Text.Trim();
        if (name.Length is 0 or > OocNameLimit || text.Length is 0 or > OocTextLimit)
        {
            await RespondBadRequest(context, "Name or text length is out of range");
            return;
        }

        await RunOnMainThread(() =>
        {
            var wrapped = _loc.GetString("chat-manager-send-ooc-wrap-message",
                ("playerName", FormattedMessage.EscapeText(name)),
                ("message", FormattedMessage.EscapeText(text)));

            _chatManager.ChatMessageToAll(ChatChannel.OOC, text, wrapped, EntityUid.Invalid, hideChat: false, recordReplay: true,
                colorOverride: body.Host ? HostOocColor : null);

            if (body.Host)
                _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Host OOC from {name}: {text}");
            else
                _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Hook OOC from {name}: {text}");
        });

        await RespondOk(context);
    }

    private sealed class OocActionBody
    {
        public required string Name { get; init; }
        public required string Text { get; init; }
        public bool Host { get; init; }
    }
}
