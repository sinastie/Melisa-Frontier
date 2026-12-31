using Content.Shared._Technovoid.EventRoles;
using Content.Shared.Strip;

namespace Content.Shared._Technovoid.HostPrivacy;

public sealed partial class HostPrivacySystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<HostPrivacyComponent, StripAccessAttemptEvent>(OnStrip);
    }

    public bool CanExamine(EntityUid user, EntityUid target)
    {
        return !TryComp(target, out HostPrivacyComponent? privacy) || !privacy.NoExamine || IsExempt(user, target);
    }

    private bool IsExempt(EntityUid user, EntityUid target)
    {
        return user == target || HasComp<UplinkMasterComponent>(user);
    }

    private void OnStrip(Entity<HostPrivacyComponent> ent, ref StripAccessAttemptEvent args)
    {
        if (ent.Comp.NoStrip && !IsExempt(args.User, ent))
            args.Cancelled = true;
    }
}
