using System.Linq;
using Content.Server.Administration.Logs;
using Content.Shared._Technovoid.EventRoles;
using Content.Shared.Database;
using Content.Shared.Ghost;
using Content.Shared.Mobs.Systems;
using Content.Shared.Roles;
using Content.Shared.Verbs;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._Technovoid.AdminArrival;

public sealed partial class AdminArrivalSystem
{
    [Dependency] private IAdminLogManager _log = default!;
    [Dependency] private MobStateSystem _states = default!;

    private readonly Dictionary<NetUserId, Shift> _shifts = new();

    private sealed record Shift(EntityUid Body, EntityUid? Old, ProtoId<JobPrototype>? OldJob, EntityCoordinates? From);

    private void AddShifts(GetVerbsEvent<Verb> args, ICommonSession session)
    {
        if (_shifts.TryGetValue(session.UserId, out var shift) && (args.User == shift.Body || HasComp<GhostComponent>(args.User)))
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("event-role-end"),
                Message = Loc.GetString("event-role-end-hint"),
                Icon = new SpriteSpecifier.Texture(new ResPath(Icons + "vanish.png")),
                Priority = 24,
                Impact = LogImpact.Medium,
                Act = () => EndShift(session),
            });
        }

        if (args.User == shift?.Body || !CanStart(args.User) || !_preferences.TryGetCachedPreferences(session.UserId, out _))
            return;

        var category = new VerbCategory("event-role", Icons + "job.png");
        foreach (var role in _prototypes.EnumeratePrototypes<EventRolePrototype>())
        {
            if (!role.Flags.Any(flag => _admins.HasAdminFlag(session, flag)))
                continue;

            var job = _prototypes.Index(role.Job);
            args.Verbs.Add(new Verb
            {
                Text = job.LocalizedName,
                Message = job.LocalizedDescription,
                Category = category,
                Icon = _prototypes.Index(job.Icon).Icon,
                Priority = 100 - role.Order,
                Impact = LogImpact.High,
                Act = () => StartShift(session, role),
            });
        }
    }

    private bool CanStart(EntityUid self)
    {
        return _maps.IsInitialized(Transform(self).MapUid)
            && !Paused(self)
            && (HasComp<GhostComponent>(self) || _states.IsAlive(self));
    }

    private void StartShift(ICommonSession session, EventRolePrototype role)
    {
        if (session.AttachedEntity is not { } self
            || !CanStart(self)
            || !role.Flags.Any(flag => _admins.HasAdminFlag(session, flag))
            || !_minds.TryGetMind(session, out var mindId, out var mind))
        {
            return;
        }

        var user = session.UserId;
        if (_shifts.TryGetValue(user, out var last) && self == last.Body)
            return;

        var old = last?.Old;
        var oldJob = last?.OldJob;
        var from = last?.From;
        if (mind.OwnedEntity is { } owned && !TerminatingOrDeleted(owned) && !HasComp<GhostComponent>(owned) && owned != last?.Body)
        {
            old = owned;
            from = _transform.GetMoverCoordinates(owned);
            oldJob = _jobs.MindTryGetJobId(mindId, out var job) ? job : null;
        }

        if (AppearAs(session, role.Job, GetLook(user)) is not { } body)
            return;

        if (last != null && !TerminatingOrDeleted(last.Body))
            QueueDel(last.Body);

        _shifts[user] = new Shift(body, old, oldJob, from);
        _log.Add(LogType.Action, LogImpact.High, $"{session.Name} started an event shift as {role.ID}: {ToPrettyString(body)}");
    }

    private void EndShift(ICommonSession session)
    {
        var user = session.UserId;
        if (!_shifts.TryGetValue(user, out var shift) || session.AttachedEntity is not { } self)
            return;

        var wait = 0f;
        if (self == shift.Body)
        {
            var look = GetLook(user);
            Play(look, _transform.GetMoverCoordinates(self), self, true, false);
            wait = LeaveTime(look);
        }

        After(wait, () => CloseShift(user));
    }

    private void CloseShift(NetUserId user)
    {
        if (!_minds.TryGetMind(user, out var mindId, out var mind) || !_shifts.Remove(user, out var shift))
            return;

        if (shift.Old is { } old && !TerminatingOrDeleted(old))
        {
            if (_parked.TryGetValue(user, out var parked) && parked.Body == old)
            {
                _parked.Remove(user);
                var to = shift.From is { } from && !TerminatingOrDeleted(from.EntityId) ? from : _ticker.GetObserverSpawnPoint();
                _transform.SetCoordinates(old, to);
                _transform.AttachToGridOrMap(old);
            }

            Enter(user, old, shift.OldJob);
        }
        else if (mind.OwnedEntity == shift.Body)
        {
            _ghosts.SpawnGhost((mindId.Value, mind));
        }

        _log.Add(LogType.Action, LogImpact.Medium, $"{user} ended the event shift: {ToPrettyString(shift.Body)}");
        if (TerminatingOrDeleted(shift.Body))
            return;

        Release(shift.Body);
        QueueDel(shift.Body);
    }
}
