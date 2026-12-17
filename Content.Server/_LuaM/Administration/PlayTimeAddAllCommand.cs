using System.Linq;
using Content.Server.Administration;
using Content.Server.Database;
using Content.Server.Players.JobWhitelist;
using Content.Server.Players.PlayTimeTracking;
using Content.Shared.Administration;
using Content.Shared.Players.PlayTimeTracking;
using Robust.Server.Player;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server._LuaM.Administration;

[AdminCommand(AdminFlags.Ban)]
public sealed partial class PlayTimeAddAllCommand : IConsoleCommand
{
    private const int DefaultMinutes = 60000;

    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private JobWhitelistManager _whitelist = default!;
    [Dependency] private ILogManager _log = default!;
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private PlayTimeTrackingManager _playTime = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    public string Command => "playtime_addall";
    public string Description => "Выдаёт игрокам время на все роли и общий вайтлист.";
    public string Help => "playtime_addall <ник> [ник ...] [минуты, по умолчанию 60000]";

    public async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var names = args.ToList();
        var minutes = DefaultMinutes;
        if (names.Count > 1 && int.TryParse(names[^1], out var parsed))
        {
            minutes = parsed;
            names.RemoveAt(names.Count - 1);
        }

        if (names.Count == 0 || minutes <= 0)
        {
            shell.WriteError(Help);
            return;
        }

        var sawmill = _log.GetSawmill("playtime");
        var time = TimeSpan.FromMinutes(minutes);
        var trackers = _prototypes.EnumeratePrototypes<PlayTimeTrackerPrototype>().Select(p => p.ID).ToList();

        foreach (var name in names)
        {
            var data = await _locator.LookupIdByNameAsync(name);
            if (data == null)
            {
                shell.WriteError($"{name}: игрок не найден");
                sawmill.Warning($"playtime_addall {name}: игрок не найден");
                continue;
            }

            if (_players.TryGetSessionById(data.UserId, out var session) && _playTime.TryGetTrackerTimes(session, out _))
            {
                foreach (var tracker in trackers)
                {
                    _playTime.AddTimeToTracker(session, tracker, time);
                }

                _playTime.QueueSendTimers(session);
                _playTime.SaveSession(session);
            }
            else
            {
                var current = (await _db.GetPlayTimes(data.UserId)).ToDictionary(p => p.Tracker, p => p.TimeSpent);
                await _db.UpdatePlayTimes(trackers
                    .Select(t => new PlayTimeUpdate(data.UserId, t, current.GetValueOrDefault(t) + time))
                    .ToList());
            }

            if (!await _db.GetWhitelistStatusAsync(data.UserId))
                _whitelist.AddGlobalWhitelist(data.UserId);

            var line = $"{data.Username}: +{minutes} мин на {trackers.Count} ролей, вайтлист выдан";
            shell.WriteLine(line);
            sawmill.Info($"playtime_addall {line}");
        }
    }
}
