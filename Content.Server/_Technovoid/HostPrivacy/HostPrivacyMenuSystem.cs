using Content.Server._Technovoid.HostVeil;
using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Shared._Technovoid.HostPrivacy;
using Content.Shared.Database;
using Content.Shared.Mind;
using Content.Shared.Popups;
using Content.Shared.Strip.Components;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._Technovoid.HostPrivacy;

public sealed partial class HostPrivacyMenuSystem : EntitySystem
{
    [Dependency] private HostVeilSystem _hosts = default!;
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    private readonly HashSet<NetUserId> _noStrip = new();
    private readonly HashSet<NetUserId> _noExamine = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerAttachedEvent>(OnAttached);
        SubscribeLocalEvent<GetVerbsEvent<Verb>>(OnVerbs);
        _admins.OnPermsChanged += OnPermsChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _admins.OnPermsChanged -= OnPermsChanged;
    }

    private void Toggle(ICommonSession session, HashSet<NetUserId> users, string key)
    {
        if (!_hosts.IsHost(session) || session.AttachedEntity is not { } self)
            return;

        var closed = users.Add(session.UserId);
        if (!closed)
            users.Remove(session.UserId);

        RefreshAll(session);
        _popup.PopupEntity(Loc.GetString($"{key}-{(closed ? "closed" : "opened")}"), self, self);
    }

    private void RefreshAll(ICommonSession session)
    {
        if (session.AttachedEntity is not { } self)
            return;

        Refresh(self, session.UserId);
        if (_minds.TryGetMind(session, out _, out var mind) && mind.OwnedEntity is { } body && body != self)
            Refresh(body, session.UserId);
    }

    private void Refresh(EntityUid uid, NetUserId user)
    {
        if (TerminatingOrDeleted(uid))
            return;

        var noStrip = _noStrip.Contains(user);
        var noExamine = _noExamine.Contains(user);
        if (!noStrip && !noExamine)
        {
            RemComp<HostPrivacyComponent>(uid);
            return;
        }

        var privacy = EnsureComp<HostPrivacyComponent>(uid);
        privacy.NoStrip = noStrip;
        privacy.NoExamine = noExamine;
        Dirty(uid, privacy);
        if (noStrip)
            _ui.CloseUi(uid, StrippingUiKey.Key);
    }

    private void OnAttached(PlayerAttachedEvent args)
    {
        Refresh(args.Entity, args.Player.UserId);
    }

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (_hosts.IsHost(args.Player))
            return;

        var stripping = _noStrip.Remove(args.Player.UserId);
        if (_noExamine.Remove(args.Player.UserId) || stripping)
            RefreshAll(args.Player);
    }

    private void OnVerbs(GetVerbsEvent<Verb> args)
    {
        if (args.User != args.Target || !TryComp(args.User, out ActorComponent? actor) || !_hosts.IsHost(actor.PlayerSession))
            return;

        AddVerb(args, actor.PlayerSession, _noStrip, "host-privacy-strip", "outfit", 19);
        AddVerb(args, actor.PlayerSession, _noExamine, "host-privacy-examine", "examine", 18);
    }

    private void AddVerb(
        GetVerbsEvent<Verb> args,
        ICommonSession session,
        HashSet<NetUserId> users,
        string key,
        string icon,
        int priority)
    {
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString($"{key}-{(users.Contains(session.UserId) ? "open" : "close")}"),
            Message = Loc.GetString($"{key}-hint"),
            Icon = new SpriteSpecifier.Texture(new ResPath($"/Textures/Interface/VerbIcons/{icon}.svg.192dpi.png")),
            Priority = priority,
            Impact = LogImpact.Low,
            Act = () => Toggle(session, users, key),
        });
    }
}
