using System.Linq;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared.Administration;
using Robust.Server.Player;
using Robust.Shared.Console;
using Robust.Shared.Network;

namespace Content.Server.Administration.Commands;

[AdminCommand(AdminFlags.Host)]
public sealed class SetAdminCommand : IConsoleCommand
{
    [Dependency] private readonly IServerDbManager _db = default!;
    [Dependency] private readonly IAdminManager _admins = default!;
    [Dependency] private readonly IPlayerManager _players = default!;
    [Dependency] private readonly ILogManager _log = default!;

    public string Command => "setadmin";
    public string Description => "Выдаёт или снимает постоянную админку с рангом из базы.";
    public string Help => "setadmin | setadmin <ник> <ранг|none> [титул]";

    public async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var sawmill = _log.GetSawmill("admin.setadmin");
        void Say(string text)
        {
            shell.WriteLine(text);
            sawmill.Info(text);
        }

        var (list, ranks) = await _db.GetAllAdminAndRanksAsync();

        if (args.Length == 0)
        {
            Say("setadmin: ранги " + (ranks.Length == 0 ? "нет" : string.Join(", ", ranks.Select(r => $"{r.Id}={r.Name}"))));
            foreach (var (admin, name) in list)
            {
                var rank = ranks.FirstOrDefault(r => r.Id == admin.AdminRankId)?.Name ?? "без ранга";
                Say($"setadmin: админ {name ?? admin.UserId.ToString()}, {rank}, {admin.Title ?? "без титула"}");
            }
            return;
        }

        if (args.Length < 2)
        {
            Say("setadmin: " + Help);
            return;
        }

        var record = await _db.GetPlayerRecordByUserName(args[0]);
        if (record == null)
        {
            Say($"setadmin: игрок {args[0]} ни разу не заходил на сервер");
            return;
        }

        var userId = record.UserId;
        var existing = await _db.GetAdminDataForAsync(userId);

        if (args[1] == "none")
        {
            if (existing == null)
            {
                Say($"setadmin: {record.LastSeenUserName} и так не админ");
                return;
            }

            await _db.RemoveAdminAsync(userId);
            Reload(userId);
            Say($"setadmin: {record.LastSeenUserName} больше не админ");
            return;
        }

        var found = ranks.FirstOrDefault(r => r.Id.ToString() == args[1] || string.Equals(r.Name, args[1], StringComparison.OrdinalIgnoreCase));
        if (found == null)
        {
            Say($"setadmin: нет ранга {args[1]}, есть {string.Join(", ", ranks.Select(r => r.Name))}");
            return;
        }

        var title = args.Length > 2 ? string.Join(' ', args.Skip(2)) : null;

        if (existing == null)
        {
            await _db.AddAdminAsync(new Admin
            {
                UserId = userId.UserId,
                AdminRankId = found.Id,
                Title = title,
                Flags = new List<AdminFlag>(),
            });
        }
        else
        {
            existing.AdminRankId = found.Id;
            existing.Title = title ?? existing.Title;
            await _db.UpdateAdminAsync(existing);
        }

        Reload(userId);
        Say($"setadmin: {record.LastSeenUserName} теперь {found.Name}" + (title == null ? "" : $", титул {title}"));
    }

    private void Reload(NetUserId userId)
    {
        if (_players.TryGetSessionById(userId, out var session))
            _admins.ReloadAdmin(session);
    }
}
