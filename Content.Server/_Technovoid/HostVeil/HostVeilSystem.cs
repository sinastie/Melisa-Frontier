using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Shared._Technovoid.HostVeil;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Eye;
using Content.Shared.Follower;
using Content.Shared.Follower.Components;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._Technovoid.HostVeil;

public sealed partial class HostVeilSystem : EntitySystem
{
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private FollowerSystem _follower = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private SharedEyeSystem _eye = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private VisibilitySystem _visibility = default!;

    private readonly HashSet<NetUserId> _users = new();
    private readonly HashSet<NetUserId> _ghostWatchers = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GetVisMaskEvent>(OnVisMask);
        SubscribeLocalEvent<PlayerAttachedEvent>(OnAttached);
        SubscribeLocalEvent<GetVerbsEvent<Verb>>(OnVerbs);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<HostVeilComponent, ComponentShutdown>(OnShutdown);
        SubscribeNetworkEvent<HostGhostSightEvent>(OnGhostSight);
        _admins.OnPermsChanged += OnPermsChanged;
        _players.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _admins.OnPermsChanged -= OnPermsChanged;
        _players.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    public bool IsHost(ICommonSession session)
    {
        return _admins.HasAdminFlag(session, AdminFlags.Host, includeDeAdmin: true);
    }

    public bool CanSee(ICommonSession viewer, EntityUid target)
    {
        return !HasComp<HostVeilComponent>(target) || IsHost(viewer);
    }

    public void Hide(EntityUid uid, NetUserId? user = null)
    {
        EnsureComp<HostVeilComponent>(uid).User = user;
        var visibility = EnsureComp<VisibilityComponent>(uid);
        _visibility.AddLayer((uid, visibility), (ushort) VisibilityFlags.Host);
        if (HasComp<FollowedComponent>(uid))
            _follower.StopAllFollowers(uid);
    }

    public void Toggle(ICommonSession session)
    {
        if (!IsHost(session) || session.AttachedEntity is not { } self)
            return;

        if (_users.Contains(session.UserId))
        {
            TurnOff(session.UserId);
            _popup.PopupEntity(Loc.GetString("host-veil-off"), self, self);
            return;
        }

        _users.Add(session.UserId);
        _eye.RefreshVisibilityMask(self);
        Hide(self, session.UserId);
        if (_minds.TryGetMind(session, out _, out var mind)
            && mind.OwnedEntity is { } body
            && body != self
            && !TerminatingOrDeleted(body))
        {
            Hide(body, session.UserId);
        }

        _popup.PopupEntity(Loc.GetString("host-veil-on"), self, self);
    }

    private void TurnOff(NetUserId user)
    {
        _users.Remove(user);
        Uncover(user, null, null);
    }

    private void Uncover(NetUserId user, EntityUid? self, EntityUid? body)
    {
        var query = AllEntityQuery<HostVeilComponent>();
        while (query.MoveNext(out var uid, out var veil))
        {
            if (veil.User == user && uid != self && uid != body)
                RemCompDeferred<HostVeilComponent>(uid);
        }
    }

    private void OnVisMask(ref GetVisMaskEvent args)
    {
        if (!TryComp(args.Entity, out ActorComponent? actor) || !IsHost(actor.PlayerSession))
            return;

        args.VisibilityMask |= (int) VisibilityFlags.Host;
        if (_ghostWatchers.Contains(actor.PlayerSession.UserId) && _admins.HasAdminFlag(actor.PlayerSession, AdminFlags.Host))
            args.VisibilityMask |= (int) VisibilityFlags.Ghost;
    }

    private void OnGhostSight(HostGhostSightEvent message, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (!_admins.HasAdminFlag(session, AdminFlags.Host))
            return;

        if (message.Shown)
            _ghostWatchers.Add(session.UserId);
        else
            _ghostWatchers.Remove(session.UserId);

        if (session.AttachedEntity is { } self)
            _eye.RefreshVisibilityMask(self);
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.Disconnected)
            _ghostWatchers.Remove(args.Session.UserId);
    }

    private void OnAttached(PlayerAttachedEvent args)
    {
        _eye.RefreshVisibilityMask(args.Entity);
        var user = args.Player.UserId;
        if (!_users.Contains(user))
        {
            if (TryComp(args.Entity, out HostVeilComponent? veil) && veil.User != user)
                RemCompDeferred<HostVeilComponent>(args.Entity);
            return;
        }

        Hide(args.Entity, user);
        _minds.TryGetMind(args.Player, out _, out var mind);
        Uncover(user, args.Entity, mind?.OwnedEntity);
    }

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (_users.Contains(args.Player.UserId) && !IsHost(args.Player))
            TurnOff(args.Player.UserId);
        if (args.Player.AttachedEntity is { } self)
            _eye.RefreshVisibilityMask(self);
    }

    private void OnShutdown(Entity<HostVeilComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent) && TryComp(ent, out VisibilityComponent? visibility))
            _visibility.RemoveLayer((ent.Owner, visibility), (ushort) VisibilityFlags.Host);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _users.Clear();
    }

    private void OnVerbs(GetVerbsEvent<Verb> args)
    {
        if (args.User != args.Target || !TryComp(args.User, out ActorComponent? actor) || !IsHost(actor.PlayerSession))
            return;

        var session = actor.PlayerSession;
        var on = _users.Contains(session.UserId);
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString(on ? "host-veil-verb-off" : "host-veil-verb-on"),
            Message = Loc.GetString("host-veil-verb-hint"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/_LuaM/Interface/AdminArrival/veil.png")),
            Priority = 20,
            Impact = LogImpact.Medium,
            Act = () => Toggle(session),
        });
    }
}
