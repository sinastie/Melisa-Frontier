using System.Linq;
using Content.Shared._Goobstation.ChronoLegionnaire.Components;
using Content.Shared._LuaM.RpPanel;
using Content.Shared.Administration;
using Content.Shared.Cuffs.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction.Components;
using Content.Shared.Stunnable;
using Content.Shared.Verbs;

namespace Content.Server._LuaM.RpPanel;

public sealed partial class RpPanelSystem
{
    private bool CanOpen(EntityUid user, EntityUid target)
    {
        return user != target && HasConsent(user, target) && IsOnlyBound(user) || CanAct(user, target, true);
    }

    private bool IsBoundPartner(EntityUid user, EntityUid target)
    {
        return HasConsent(user, target) && IsOnlyBound(target);
    }

    private bool IsOnlyBound(EntityUid uid)
    {
        return TryComp<CuffableComponent>(uid, out var cuffable)
               && !cuffable.CanStillInteract
               && _actionBlocker.CanConsciouslyPerformAction(uid)
               && !HasComp<StunnedComponent>(uid)
               && !HasComp<AdminFrozenComponent>(uid)
               && !HasComp<InsideStasisComponent>(uid)
               && !(TryComp<BlockMovementComponent>(uid, out var block) && block.BlockInteraction);
    }

    private void AddOwnStopVerbs(EntityUid user, EntityUid clicked, GetVerbsEvent<Verb> args)
    {
        if (user != clicked || !TryComp<RpPanelOwnerComponent>(user, out var panel))
            return;

        foreach (var partner in panel.Consents.Keys.Where(partner => !TerminatingOrDeleted(partner) && HasConsent(user, partner)))
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("toy-consent-stop", ("name", Identity.Name(partner, EntityManager, user))),
                Priority = 10,
                Act = () => StopConsent(user, partner),
            });
        }
    }
}
