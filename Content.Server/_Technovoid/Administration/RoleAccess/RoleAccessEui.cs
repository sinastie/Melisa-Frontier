using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._LuaM.Mapping;
using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Server.Administration.UI;
using Content.Server.Database;
using Content.Server.EUI;
using Content.Server.GameTicking;
using Content.Shared._Technovoid.Administration.RoleAccess;
using Content.Shared.Administration;
using Content.Shared.Eui;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Players;
using Content.Shared.Players.PlayTimeTracking;
using Content.Shared.Roles.Jobs;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using DbRank = Content.Server.Database.AdminRank;
using Timer = Robust.Shared.Timing.Timer;
using Content.Server._Technovoid.Mapping;

namespace Content.Server._Technovoid.Administration.RoleAccess;

public sealed partial class RoleAccessEui : BaseEui
{
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private ILogManager _logs = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IServerDbManager _db = default!;

    private const int Pulse = 10000;

    private const AdminFlags Moderating = AdminFlags.Moderator | AdminFlags.Admin | AdminFlags.Adminhelp | AdminFlags.ViewNotes |
        AdminFlags.EditNotes | AdminFlags.Logs | AdminFlags.Adminchat | AdminFlags.AdminWho | AdminFlags.Ban;

    private const AdminFlags Building = AdminFlags.Mapping | AdminFlags.Spawn | AdminFlags.Fun | AdminFlags.VarEdit;

    private static readonly Dictionary<AccessRole, (string Short, LocId Name, AdminFlags Flags)> Ranks = new()
    {
        [AccessRole.Mapper] = ("map", "access-role-mapper", Building | AdminFlags.Debug | AdminFlags.ViewNotes | AdminFlags.EditNotes),
        [AccessRole.Moderator] = ("mod", "access-role-moderator", Moderating),
        [AccessRole.Admin] = ("adm", "access-role-admin", Moderating | Building | AdminFlags.Round),
        [AccessRole.Host] = ("host", "access-role-host", AdminFlagsHelper.Everything),
    };

    private readonly CancellationTokenSource _closed = new();
    private readonly ISawmill _sawmill;
    private readonly MapperGuardSystem _guard;
    private readonly GameTicker _ticker;
    private readonly SharedJobSystem _jobs;
    private List<PlayerSummary> _people = new();
    private Dictionary<Guid, Admin> _rows = new();
    private Dictionary<int, DbRank> _ranks = new();
    private (NetUserId Id, Admin? Before)? _undo;
    private bool _busy;

    public RoleAccessEui()
    {
        IoCManager.InjectDependencies(this);
        _sawmill = _logs.GetSawmill("admin.perms");
        _guard = _entities.System<MapperGuardSystem>();
        _ticker = _entities.System<GameTicker>();
        _jobs = _entities.System<SharedJobSystem>();
    }

    public override async void Opened()
    {
        base.Opened();
        _admins.OnPermsChanged += OnPermsChanged;
        _players.PlayerStatusChanged += OnStatusChanged;
        Timer.SpawnRepeating(Pulse, StateDirty, _closed.Token);
        await Load();
    }

    public override void Closed()
    {
        base.Closed();
        _admins.OnPermsChanged -= OnPermsChanged;
        _players.PlayerStatusChanged -= OnStatusChanged;
        _closed.Cancel();
    }

    public override EuiStateBase GetNewState()
    {
        return new RoleAccessEuiState(_people.Select(Describe).ToList());
    }

    public override async void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (_busy || IsShutDown || !Can(AdminFlags.Permissions))
            return;

        _busy = true;
        try
        {
            switch (msg)
            {
                case AccessGrantMessage grant:
                    await Grant(grant.Id, grant.Role);
                    break;
                case AccessPauseMessage pause:
                    await Pause(pause.Id, pause.Paused);
                    break;
                case AccessUndoMessage:
                    await Undo();
                    break;
                case AccessDetailsMessage:
                    Manager.OpenEui(new PermissionsEui(), Player);
                    return;
                default:
                    return;
            }

            await Load();
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task Grant(NetUserId id, AccessRole role)
    {
        var (allowed, name, before) = await Find(id);
        if (!allowed)
        {
            Refuse();
            return;
        }

        if (role == AccessRole.Player)
        {
            if (before == null)
                return;

            await Write(id, null);
            Done(id, before, Loc.GetString("access-done-none", ("name", name)));
            _sawmill.Info($"{Player} removed admin {name}");
            return;
        }

        if (!Ranks.ContainsKey(role) || await FindRank(role) is not { } rank)
        {
            Refuse();
            return;
        }

        await Write(id, new Admin
        {
            UserId = id.UserId,
            AdminRankId = rank.Id,
            Flags = new List<AdminFlag>(),
        });
        Done(id, before, Loc.GetString("access-done-role", ("name", name), ("role", Loc.GetString(Ranks[role].Name))));
        _sawmill.Info($"{Player} set admin {name} to {rank.Name}");
    }

    private async Task Pause(NetUserId id, bool paused)
    {
        var (allowed, name, before) = await Find(id);
        if (!allowed || before == null)
        {
            Refuse();
            return;
        }

        var next = Copy(before);
        next.Suspended = paused;
        await Write(id, next);
        Done(id, before, Loc.GetString(paused ? "access-done-paused" : "access-done-resumed", ("name", name)));
        _sawmill.Info($"{Player} changed admin {name}, suspended: {paused}");
    }

    private async Task Undo()
    {
        if (_undo is not { } undo)
            return;

        _undo = null;
        var (allowed, name, _) = await Find(undo.Id);
        if (undo.Before?.AdminRankId is { } rank)
            allowed = allowed && await _db.GetAdminRankAsync(rank) is { } found && Can(FlagsOf(found));

        if (!allowed || undo.Before != null && !Can(OwnFlags(undo.Before)))
        {
            Refuse();
            return;
        }

        await Write(undo.Id, undo.Before);
        SendMessage(new AccessDoneMessage(Loc.GetString("access-done-undo", ("name", name)), false));
        _sawmill.Info($"{Player} restored previous admin state of {name}");
    }

    private async Task<(bool Allowed, string Name, Admin? Admin)> Find(NetUserId id)
    {
        if (id == Player.UserId || await _db.GetPlayerRecordByUserId(id) is not { } record || Founders.Has(record.LastSeenUserName))
            return (false, string.Empty, null);

        var admin = await _db.GetAdminDataForAsync(id);
        var allowed = admin == null || Can(OwnFlags(admin) | (admin.AdminRank == null ? AdminFlags.None : FlagsOf(admin.AdminRank)));
        return (allowed, record.LastSeenUserName, admin);
    }

    private async Task<DbRank?> FindRank(AccessRole role)
    {
        var (_, ranks) = await _db.GetAllAdminAndRanksAsync();
        if (ranks.FirstOrDefault(rank => RoleOf(rank) == role) is { } found)
            return Can(FlagsOf(found)) ? found : null;

        var (tag, name, flags) = Ranks[role];
        if (!Can(flags))
            return null;

        var fresh = new DbRank
        {
            Name = Loc.GetString(name),
            ShortName = tag,
            Flags = AdminFlagsHelper.FlagsToNames(flags).Select(flag => new AdminRankFlag { Flag = flag }).ToList(),
        };
        await _db.AddAdminRankAsync(fresh);
        _sawmill.Info($"{Player} added admin rank {fresh.Name}");
        return fresh;
    }

    private async Task Write(NetUserId id, Admin? next)
    {
        var exists = await _db.GetAdminDataForAsync(id) != null;
        if (next == null)
        {
            if (exists)
                await _db.RemoveAdminAsync(id);
        }
        else if (exists)
        {
            await _db.UpdateAdminAsync(Copy(next));
        }
        else
        {
            await _db.AddAdminAsync(Copy(next));
        }

        if (_players.TryGetSessionById(id, out var session))
            _admins.ReloadAdmin(session);
    }

    private async Task Load()
    {
        var people = await _db.GetPlayerSummariesAsync(PlayTimeTrackingShared.TrackerOverall);
        var (admins, ranks) = await _db.GetAllAdminAndRanksAsync();
        _people = people;
        _rows = admins.ToDictionary(row => row.Item1.UserId, row => row.Item1);
        _ranks = ranks.ToDictionary(rank => rank.Id);
        if (!IsShutDown)
            StateDirty();
    }

    private void Done(NetUserId id, Admin? before, string text)
    {
        _undo = (id, before == null ? null : Copy(before));
        SendMessage(new AccessDoneMessage(text, true));
    }

    private void Refuse()
    {
        SendMessage(new AccessDoneMessage(Loc.GetString("access-refused"), false));
    }

    private AccessPerson Describe(PlayerSummary summary)
    {
        var person = new AccessPerson
        {
            Id = summary.Id,
            Name = summary.Name,
            First = summary.First,
            Seen = summary.Seen,
            Played = summary.Played,
            Lock = Founders.Has(summary.Name) ? AccessLock.Founder : summary.Id == Player.UserId ? AccessLock.Self : AccessLock.None,
        };

        if (_players.TryGetSessionById(summary.Id, out var session) && session.Status != SessionStatus.Disconnected)
            (person.Place, person.Job) = PlaceOf(session);

        if (!_rows.TryGetValue(summary.Id.UserId, out var admin))
            return person;

        var rank = admin.AdminRankId is { } id ? _ranks.GetValueOrDefault(id) : null;
        person.Role = rank == null || admin.Flags.Count > 0 ? AccessRole.Custom : RoleOf(rank);
        person.Rank = rank?.Name ?? admin.Title;
        person.Paused = admin.Suspended;
        return person;
    }

    private (AccessPlace, string?) PlaceOf(ICommonSession session)
    {
        if (!_ticker.PlayerGameStatuses.TryGetValue(session.UserId, out var status) || status != PlayerGameStatus.JoinedGame ||
            session.AttachedEntity is not { } uid)
            return (AccessPlace.Lobby, null);

        if (_guard.Frozen(uid))
            return (AccessPlace.Lab, null);

        if (_entities.HasComponent<GhostComponent>(uid))
            return (AccessPlace.Ghost, null);

        return (AccessPlace.Round, _jobs.MindTryGetJobName(session.ContentData()?.Mind, out var job) ? job : null);
    }

    private static AccessRole RoleOf(DbRank rank)
    {
        if (FlagsOf(rank).HasFlag(AdminFlags.Host))
            return AccessRole.Host;

        foreach (var (role, data) in Ranks)
        {
            if (role != AccessRole.Host && data.Short.Equals(rank.ShortName, StringComparison.OrdinalIgnoreCase))
                return role;
        }

        return AccessRole.Custom;
    }

    private static Admin Copy(Admin admin)
    {
        return new Admin
        {
            UserId = admin.UserId,
            Title = admin.Title,
            Deadminned = admin.Deadminned,
            Suspended = admin.Suspended,
            AdminRankId = admin.AdminRankId,
            Flags = admin.Flags.Select(flag => new AdminFlag { Flag = flag.Flag, Negative = flag.Negative }).ToList(),
        };
    }

    private static AdminFlags FlagsOf(DbRank rank)
    {
        return AdminFlagsHelper.NamesToFlags(rank.Flags.Select(flag => flag.Flag));
    }

    private static AdminFlags OwnFlags(Admin admin)
    {
        return AdminFlagsHelper.NamesToFlags(admin.Flags.Where(flag => !flag.Negative).Select(flag => flag.Flag));
    }

    private bool Can(AdminFlags flags)
    {
        return _admins.HasAdminFlag(Player, flags);
    }

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (args.Player == Player && !Can(AdminFlags.Permissions))
            Close();
    }

    private async void OnStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.Session != Player && args.NewStatus is SessionStatus.InGame or SessionStatus.Disconnected)
            await Load();
    }
}
