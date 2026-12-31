using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Shared._Technovoid.EventRoles;
using Content.Shared.Administration;
using Robust.Shared.Player;

namespace Content.Server._Technovoid.EventRoles;

public sealed partial class UplinkMasterSystem : EntitySystem
{
    [Dependency] private IAdminManager _admins = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerAttachedEvent>(OnAttached);
        SubscribeLocalEvent<UplinkMasterComponent, PlayerDetachedEvent>(OnDetached);
        _admins.OnPermsChanged += OnPermsChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _admins.OnPermsChanged -= OnPermsChanged;
    }

    private void OnAttached(PlayerAttachedEvent args)
    {
        Refresh(args.Player, args.Entity);
    }

    private void OnDetached(Entity<UplinkMasterComponent> ent, ref PlayerDetachedEvent args)
    {
        RemCompDeferred<UplinkMasterComponent>(ent);
    }

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (args.Player.AttachedEntity is { } self)
            Refresh(args.Player, self);
    }

    private void Refresh(ICommonSession session, EntityUid self)
    {
        if (_admins.HasAdminFlag(session, AdminFlags.Host, includeDeAdmin: true))
            EnsureComp<UplinkMasterComponent>(self);
        else
            RemComp<UplinkMasterComponent>(self);
    }
}
