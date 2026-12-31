using Content.Shared._Technovoid.EventRoles;
using Content.Shared._Technovoid.HoverDome;
using Content.Shared.Popups;
using Content.Shared.UserInterface;

namespace Content.Shared._Technovoid.WarpMap;

public sealed partial class WarpMapAccessSystem : EntitySystem
{
    [Dependency] private EventUplinkSystem _uplinks = default!;
    [Dependency] private HoverDomeDriveSystem _domes = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WarpMapComponent, ActivatableUIOpenAttemptEvent>(OnOpenAttempt);
    }

    public bool IsAllowed(EntityUid user, EntityUid map)
    {
        return _domes.IsPilot(user, map)
            || _uplinks.IsAllowed(user, EventUplink.Medic)
            || _uplinks.IsAllowed(user, EventUplink.Keeper);
    }

    private void OnOpenAttempt(Entity<WarpMapComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (args.Cancelled || IsAllowed(args.User, ent))
            return;

        args.Cancel();
        _popup.PopupClient(Loc.GetString("warp-map-denied"), ent, args.User);
    }
}
