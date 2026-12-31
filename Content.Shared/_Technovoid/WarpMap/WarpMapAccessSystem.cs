using Content.Shared._Technovoid.EventRoles;
using Content.Shared.Popups;
using Content.Shared.UserInterface;

namespace Content.Shared._Technovoid.WarpMap;

public sealed partial class WarpMapAccessSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WarpMapComponent, ActivatableUIOpenAttemptEvent>(OnOpenAttempt);
    }

    public bool IsAllowed(EntityUid user)
    {
        return HasComp<UplinkMasterComponent>(user)
            || TryComp(user, out EventRoleComponent? role)
            && (role.Uplinks.Contains(EventUplink.Medic) || role.Uplinks.Contains(EventUplink.Keeper));
    }

    private void OnOpenAttempt(Entity<WarpMapComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (args.Cancelled || IsAllowed(args.User))
            return;

        args.Cancel();
        _popup.PopupClient(Loc.GetString("warp-map-denied"), ent, args.User);
    }
}
