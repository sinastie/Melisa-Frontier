using System.Linq;
using Content.Server._Technovoid.Consent;
using Content.Shared._LuaM.RpPanel;
using Content.Shared._Technovoid.Consent;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Robust.Shared.Player;

namespace Content.Server._LuaM.RpPanel;

public sealed partial class RpPanelSystem
{
    private bool MayAct(EntityUid user, EntityUid target, ConsentGroup need)
    {
        return HasConsent(user, target) || ErpConsent.Covers(GetOpenConsent(target, user), need);
    }

    private ConsentGroup GetOpenConsent(EntityUid owner, EntityUid other)
    {
        return TryComp<RpPanelOwnerComponent>(owner, out var panel)
               && !(panel.Refusals.TryGetValue(other, out var until) && until > _timing.CurTime)
            ? GetChosenConsent(owner, other)
            : ConsentGroup.None;
    }

    private ConsentGroup GetChosenConsent(EntityUid owner, EntityUid other)
    {
        return CanErp(other, owner) && TryComp<ActorComponent>(owner, out var actor)
            ? ErpConsent.GetOpen(_netCfg.GetClientCVar(actor.PlayerSession.Channel, ConsentCVars.Groups))
            : ConsentGroup.None;
    }

    private bool CanStopConsent(EntityUid by, EntityUid other)
    {
        return HasConsent(by, other) || GetOpenConsent(by, other) != ConsentGroup.None;
    }

    private bool ArePartners(EntityUid uid, EntityUid other)
    {
        return HasConsent(uid, other)
               || TryComp<TechnovoidOpenConsentComponent>(uid, out var open)
               && open.Partners.Contains(other)
               && GetOpenConsent(uid, other) != ConsentGroup.None;
    }

    private List<EntityUid> GetPartners(Entity<RpPanelOwnerComponent> ent)
    {
        IEnumerable<EntityUid> known = ent.Comp.Consents.Keys;
        if (TryComp<TechnovoidOpenConsentComponent>(ent, out var open))
            known = known.Union(open.Partners);

        return known.Where(partner => !TerminatingOrDeleted(partner) && ArePartners(ent, partner)).ToList();
    }

    private void NoteOpenConsent(EntityUid user, EntityUid target)
    {
        if (HasConsent(user, target) || !EnsureComp<TechnovoidOpenConsentComponent>(target).Partners.Add(user))
            return;

        var name = Identity.Name(user, EntityManager, target);
        _popup.PopupEntity(Loc.GetString("technovoid-consent-used", ("name", name)), target, target, PopupType.Medium);
    }

    private void ForgetOpenConsent(EntityUid by, EntityUid other)
    {
        if (TryComp<TechnovoidOpenConsentComponent>(by, out var open))
            open.Partners.Remove(other);
    }

    private string GetErpRefusal(EntityUid user, EntityUid target)
    {
        if (!IsAdult(user) || !IsAdult(target))
            return "rp-wheel-erp-age";

        return IsErpEnabled(user) ? "technovoid-consent-target-off" : "technovoid-consent-self-off";
    }
}
