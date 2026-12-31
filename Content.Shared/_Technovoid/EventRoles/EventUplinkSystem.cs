using Content.Shared.Popups;
using Content.Shared.Store.Components;
using Content.Shared.UserInterface;

namespace Content.Shared._Technovoid.EventRoles;

public sealed partial class EventUplinkSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<EventUplinkComponent, ActivatableUIOpenAttemptEvent>(OnOpenAttempt);
    }

    public bool IsMaster(EntityUid user, EntityUid store)
    {
        return HasComp<UplinkMasterComponent>(user) && HasComp<StoreComponent>(store);
    }

    public bool IsStaff(EntityUid user)
    {
        return HasComp<UplinkMasterComponent>(user) || HasComp<EventRoleComponent>(user);
    }

    public bool IsAllowed(EntityUid user, EventUplink kind)
    {
        return HasComp<UplinkMasterComponent>(user)
            || TryComp(user, out EventRoleComponent? role) && role.Uplinks.Contains(kind);
    }

    private void OnOpenAttempt(Entity<EventUplinkComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (args.Cancelled || IsAllowed(args.User, ent.Comp.Kind))
            return;

        args.Cancel();
        _popup.PopupClient(Loc.GetString("event-uplink-denied"), ent, args.User);
    }
}
