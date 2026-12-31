using Content.Server._Technovoid.HostVeil;
using Content.Server._Mono.Cleanup;
using Content.Server.Administration.Managers;
using Content.Server.GameTicking;
using Content.Server.Ghost;
using Content.Server.Mind;
using Content.Server.Preferences.Managers;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Shared._Technovoid.AdminArrival;
using Content.Shared._Technovoid.HostVeil;
using Content.Shared.Administration;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Robust.Server.Player;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Console;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.AdminArrival;

public sealed partial class AdminArrivalSystem : EntitySystem
{
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IConsoleHost _console = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IServerPreferencesManager _preferences = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private GhostSystem _ghosts = default!;
    [Dependency] private HostVeilSystem _veil = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MindSystem _minds = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StationSpawningSystem _spawning = default!;
    [Dependency] private StationSystem _stations = default!;

    private const float SoundTail = 4f;
    private const float Settle = 0.05f;
    private const float LeaveSlack = 0.25f;
    private const float Nearby = 1.5f;
    private const float Jump = 2f;
    private static readonly EntProtoId EffectId = "LuaMAdminArrivalEffect";
    private static readonly ProtoId<AdminArrivalPrototype> DefaultLook = "LuaMAdminArrivalRift";
    private static readonly ProtoId<JobPrototype> DefaultJob = "Contractor";

    private readonly Dictionary<NetUserId, ProtoId<AdminArrivalPrototype>?> _looks = new();
    private readonly Dictionary<NetUserId, ProtoId<JobPrototype>> _lastJobs = new();
    private readonly Dictionary<NetUserId, (EntityUid Body, ProtoId<JobPrototype>? Job)> _parked = new();
    private readonly List<(TimeSpan At, Action Act)> _pending = new();
    private readonly List<(EntityUid Body, EntityCoordinates From, NetUserId Admin)> _watched = new();
    private EntityUid? _storage;

    public override void Initialize()
    {
        base.Initialize();
        InitializeVerbs();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        _console.AnyCommandExecuted += OnCommand;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _console.AnyCommandExecuted -= OnCommand;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_watched.Count > 0)
            CheckWatched();

        for (var i = _pending.Count - 1; i >= 0; i--)
        {
            var (at, act) = _pending[i];
            if (at > _timing.CurTime)
                continue;

            _pending.RemoveAt(i);
            act();
        }
    }

    public void Watch(ICommonSession admin, EntityUid body)
    {
        if (HasComp<MobStateComponent>(body))
            _watched.Add((body, _transform.GetMoverCoordinates(body), admin.UserId));
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _parked.Clear();
        _shifts.Clear();
        _pending.Clear();
        _watched.Clear();
        _storage = null;
    }

    private void OnCommand(IConsoleShell shell, string commandName, string argStr, string[] args)
    {
        if (shell.Player is not { } admin || commandName is not ("tp" or "tpto" or "warp"))
            return;

        if (!_admins.HasAdminFlag(admin, AdminFlags.Fun) || GetLook(admin.UserId) == null)
            return;

        if (admin.AttachedEntity is { } self)
            Watch(admin, self);

        if (commandName != "tpto")
            return;

        foreach (var arg in args)
        {
            if (_players.TryGetSessionByUsername(arg, out var session))
            {
                if (session != admin && session.AttachedEntity is { } attached)
                    Watch(admin, attached);
            }
            else if (NetEntity.TryParse(arg, out var net) && TryGetEntity(net, out var uid) && uid != admin.AttachedEntity)
            {
                Watch(admin, uid.Value);
            }
        }
    }

    private void CheckWatched()
    {
        foreach (var (body, from, admin) in _watched)
        {
            if (TerminatingOrDeleted(body))
                continue;

            var to = _transform.GetMoverCoordinates(body);
            if (from.EntityId == to.EntityId && (from.Position - to.Position).Length() < Jump)
                continue;

            var look = GetLook(admin);
            var hidden = HasComp<HostVeilComponent>(body);
            Play(look, from, null, true, hidden);
            Play(look, to, body, false, hidden);
        }

        _watched.Clear();
    }

    private ProtoId<AdminArrivalPrototype>? GetLook(NetUserId user)
    {
        return _looks.TryGetValue(user, out var look) ? look : DefaultLook;
    }

    private void Play(ProtoId<AdminArrivalPrototype>? look, EntityCoordinates at, EntityUid? target, bool leaving, bool hidden)
    {
        if (!_prototypes.TryIndex(look, out var proto) || TerminatingOrDeleted(at.EntityId))
            return;

        if (target != null)
            Release(target.Value);

        var uid = SpawnAtPosition(EffectId, at);
        var effect = Comp<AdminArrivalEffectComponent>(uid);
        effect.Effect = look;
        effect.Target = target;
        effect.Start = _timing.CurTime;
        effect.Leaving = leaving;
        effect.From = target == null ? MathF.Min(proto.Life, proto.Reveal + 0.25f) : proto.Life;
        Dirty(uid, effect);
        EnsureComp<TimedDespawnComponent>(uid).Lifetime = proto.Life + SoundTail;
        if (hidden)
            _veil.Hide(uid);

        foreach (var cue in leaving ? proto.LeaveCues : proto.Cues)
        {
            After(cue.At, () =>
            {
                if (!TerminatingOrDeleted(uid))
                    _audio.PlayPvs(cue.Sound, uid);
            });
        }
    }

    private void Release(EntityUid target)
    {
        var query = AllEntityQuery<AdminArrivalEffectComponent>();
        while (query.MoveNext(out var uid, out var effect))
        {
            if (effect.Target != target)
                continue;

            effect.Target = null;
            Dirty(uid, effect);
        }
    }

    private void After(float seconds, Action act)
    {
        _pending.Add((_timing.CurTime + TimeSpan.FromSeconds(seconds), act));
    }

    private float ArriveTime(ProtoId<AdminArrivalPrototype>? look)
    {
        return _prototypes.TryIndex(look, out var proto) ? proto.Reveal : 0f;
    }

    private float LeaveTime(ProtoId<AdminArrivalPrototype>? look)
    {
        return _prototypes.TryIndex(look, out var proto)
            ? (proto.Life - proto.Reveal + LeaveSlack) / AdminArrivalEffectComponent.LeaveSpeed
            : 0f;
    }

    private EntityUid? FindBody(ICommonSession session)
    {
        if (_minds.TryGetMind(session, out _, out var mind)
            && mind.OwnedEntity is { } owned
            && !TerminatingOrDeleted(owned)
            && !HasComp<GhostComponent>(owned))
        {
            return owned;
        }

        return _parked.TryGetValue(session.UserId, out var parked) && !TerminatingOrDeleted(parked.Body)
            ? parked.Body
            : null;
    }

    private void Appear(ICommonSession session, ProtoId<AdminArrivalPrototype>? look)
    {
        if (session.AttachedEntity is not { } self)
            return;

        if (!HasComp<GhostComponent>(self))
        {
            Play(look, _transform.GetMoverCoordinates(self), self, false, HasComp<HostVeilComponent>(self));
            return;
        }

        if (FindBody(session) is { } body)
            Summon(session, self, body, look);
        else
            AppearAs(session, FindJob(session), look);
    }

    private void Summon(ICommonSession session, EntityUid ghost, EntityUid body, ProtoId<AdminArrivalPrototype>? look)
    {
        var user = session.UserId;
        var hidden = HasComp<HostVeilComponent>(ghost);
        ProtoId<JobPrototype>? job = null;
        if (_parked.TryGetValue(user, out var parked) && parked.Body == body)
        {
            job = parked.Job;
            _parked.Remove(user);
        }
        else
        {
            Play(look, _transform.GetMoverCoordinates(body), null, true, hidden);
        }

        if (hidden)
            _veil.Hide(body, user);

        var to = _transform.GetMoverCoordinates(ghost);
        Detach(body);
        _transform.SetCoordinates(body, to);
        _transform.AttachToGridOrMap(body);
        Play(look, to, body, false, hidden);
        After(ArriveTime(look), () => Enter(user, body, job));
    }

    private void Enter(NetUserId user, EntityUid body, ProtoId<JobPrototype>? job)
    {
        if (TerminatingOrDeleted(body) || !_minds.TryGetMind(user, out var mindId, out var mind))
            return;

        if (mind.OwnedEntity == body)
            _minds.UnVisit(mindId.Value, mind);
        else
            _minds.TransferTo(mindId.Value, body, true, mind: mind);

        if (job is { } role)
            _roles.MindAddJobRole(mindId.Value, mind, true, role);
    }

    private ProtoId<JobPrototype> FindJob(ICommonSession session)
    {
        if (_lastJobs.TryGetValue(session.UserId, out var last))
            return last;

        var picked = DefaultJob;
        var best = JobPriority.Never;
        foreach (var (job, priority) in _ticker.GetPlayerProfile(session).JobPriorities)
        {
            if (priority <= best || !_prototypes.TryIndex(job, out var proto) || !CanPlay(proto))
                continue;

            picked = job;
            best = priority;
        }

        return picked;
    }

    private static bool CanPlay(JobPrototype job)
    {
        return job.SetPreference && job.JobEntity == null;
    }

    private EntityUid? AppearAs(ICommonSession session, ProtoId<JobPrototype> job, ProtoId<AdminArrivalPrototype>? look)
    {
        if (session.AttachedEntity is not { } self || !_minds.TryGetMind(session, out var mindId, out var mind))
            return null;

        var user = session.UserId;
        var hidden = HasComp<HostVeilComponent>(self);
        var profile = _ticker.GetPlayerProfile(session);
        var to = _transform.GetMoverCoordinates(self);
        var station = _stations.GetOwningStation(self);
        if (!HasComp<StationJobsComponent>(station))
            station = null;

        EntityUid? old = mind.OwnedEntity is { } owned && !TerminatingOrDeleted(owned) && !HasComp<GhostComponent>(owned)
            ? owned
            : null;
        _jobs.MindTryGetJobId(mindId, out var oldJob);
        if (CanPlay(_prototypes.Index(job)))
            _lastJobs[user] = job;

        var mob = _spawning.SpawnPlayerMob(to, job, profile, station, session: session, free: true);
        EnsureComp<AdminArrivalBodyComponent>(mob);
        if (hidden)
            _veil.Hide(mob, user);
        Play(look, to, mob, false, hidden);

        var arrive = ArriveTime(look);
        After(arrive, () =>
        {
            if (TerminatingOrDeleted(mob))
                return;

            Enter(user, mob, job);
            if (_players.TryGetSessionById(user, out var player) && player.AttachedEntity == mob)
                RaiseLocalEvent(mob, new PlayerSpawnCompleteEvent(mob, player, job, false, true, 0, EntityUid.Invalid, profile), true);
        });

        if (old is not { } body)
            return mob;

        var from = _transform.GetMoverCoordinates(body);
        var leave = arrive;
        if (from.EntityId != to.EntityId || (from.Position - to.Position).Length() > Nearby)
        {
            Play(look, from, body, true, hidden);
            leave = MathF.Max(arrive, LeaveTime(look));
        }

        After(leave + Settle, () =>
        {
            if (_minds.TryGetMind(user, out _, out var current) && current.OwnedEntity == body)
                return;

            PutAway(user, body, oldJob);
        });
        return mob;
    }

    private void Vanish(ICommonSession session)
    {
        if (session.AttachedEntity is not { } self || HasComp<GhostComponent>(self))
            return;

        var user = session.UserId;
        var look = GetLook(user);
        Play(look, _transform.GetMoverCoordinates(self), self, true, HasComp<HostVeilComponent>(self));
        After(LeaveTime(look), () => StepOut(user, self));
    }

    private void StepOut(NetUserId user, EntityUid body)
    {
        if (TerminatingOrDeleted(body)
            || !_minds.TryGetMind(user, out var mindId, out var mind)
            || mind.OwnedEntity != body)
        {
            return;
        }

        _jobs.MindTryGetJobId(mindId, out var job);
        var ghost = mind.VisitingEntity;
        if (ghost == null)
        {
            ghost = Spawn(GameTicker.AdminObserverPrototypeName, _transform.GetMoverCoordinates(body));
            _transform.AttachToGridOrMap(ghost.Value);
            _meta.SetEntityName(ghost.Value, Name(body));
        }

        _minds.TransferTo(mindId.Value, ghost, true, mind: mind);
        if (TryComp(ghost, out GhostComponent? comp))
        {
            _ghosts.SetCanReturnToBody(ghost.Value, false, comp);
            _ghosts.ApplyAdminOOCColor(ghost.Value, mindId.Value);
        }

        PutAway(user, body, job);
    }

    private void PutAway(NetUserId user, EntityUid body, ProtoId<JobPrototype>? job)
    {
        if (TerminatingOrDeleted(body))
            return;

        if (HasComp<AdminArrivalBodyComponent>(body))
        {
            Release(body);
            QueueDel(body);
            return;
        }

        if (_parked.TryGetValue(user, out var other) && other.Body != body && !TerminatingOrDeleted(other.Body))
        {
            Release(body);
            return;
        }

        Detach(body);
        _transform.SetParent(body, EnsureStorage());
        _parked[user] = (body, job);
    }

    private EntityUid EnsureStorage()
    {
        if (_storage is { } map && !TerminatingOrDeleted(map))
            return map;

        map = _maps.CreateMap();
        EnsureComp<CleanupImmuneComponent>(map);
        _maps.SetPaused(map, true);
        _storage = map;
        return map;
    }

    public void Detach(EntityUid body)
    {
        Release(body);
        if (TryComp(body, out BuckleComponent? buckle) && buckle.Buckled)
            _buckle.TryUnbuckle((body, buckle), null, false);
        if (TryComp(body, out PullableComponent? pullable))
            _pulling.TryStopPull(body, pullable);
        if (TryComp(body, out PullerComponent? puller)
            && puller.Pulling is { } pulled
            && TryComp(pulled, out PullableComponent? dragged))
        {
            _pulling.TryStopPull(pulled, dragged);
        }

        _containers.TryRemoveFromContainer(body, true);
    }
}
