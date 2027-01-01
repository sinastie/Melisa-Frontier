using System.Linq;
using Content.Server._Technovoid.Consent;
using Content.Shared._LuaM.RpPanel;
using Content.Shared._Technovoid.Consent;
using Content.Shared.Examine;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Robust.Shared.Player;

namespace Content.Server._LuaM.RpPanel;

public sealed partial class RpPanelSystem
{
    private const int ExaminePriority = -5;

    private void InitializeConsent()
    {
        SubscribeLocalEvent<RpPanelOwnerComponent, ExaminedEvent>(OnConsentExamined);
    }

    private void OnConsentExamined(Entity<RpPanelOwnerComponent> ent, ref ExaminedEvent args)
    {
        if (!HasComp<ActorComponent>(ent)
            || !IsAdult(ent)
            || HasComp<HumanoidAppearanceComponent>(args.Examiner) && !IsAdult(args.Examiner))
        {
            return;
        }

        var open = GetLobbyConsent(ent);
        using (args.PushGroup(nameof(ErpConsent), ExaminePriority))
        {
            args.PushMarkup(Loc.GetString(open switch
            {
                ConsentGroup.None => "technovoid-consent-examine-none",
                ConsentGroup.All => "technovoid-consent-examine-full",
                _ => "technovoid-consent-examine-partial",
            }));

            if (open is not (ConsentGroup.None or ConsentGroup.All))
                args.PushMarkup(Loc.GetString("technovoid-consent-examine-groups", ("groups", ErpConsent.Describe(open))));

            if (IsErpEnabled(ent))
                args.PushMarkup(Loc.GetString(AllowsDarkDisease(ent) ? "technovoid-consent-examine-dark" : "technovoid-consent-examine-no-dark"));
        }
    }

    private bool MayAct(EntityUid user, EntityUid target, ConsentGroup need)
    {
        return user == target || ErpConsent.Covers(GetOpenConsent(target, user), need);
    }

    private ConsentGroup GetOpenConsent(EntityUid owner, EntityUid other)
    {
        return CanErp(other, owner) && !HasStopped(owner, other) ? GetLobbyConsent(owner) : ConsentGroup.None;
    }

    private ConsentGroup GetLobbyConsent(EntityUid owner)
    {
        return IsAdult(owner) && IsErpEnabled(owner) && TryComp<ActorComponent>(owner, out var actor)
            ? ErpConsent.GetOpen(_netCfg.GetClientCVar(actor.PlayerSession.Channel, ConsentCVars.Groups))
            : ConsentGroup.None;
    }

    private bool HasStopped(EntityUid owner, EntityUid other)
    {
        return TryComp<RpPanelOwnerComponent>(owner, out var panel) && panel.Stopped.Contains(other);
    }

    private bool CanStopConsent(EntityUid by, EntityUid other)
    {
        return by != other && GetOpenConsent(by, other) != ConsentGroup.None;
    }

    private bool ArePartners(EntityUid uid, EntityUid other)
    {
        return TryComp<TechnovoidOpenConsentComponent>(uid, out var open)
               && open.Partners.Contains(other)
               && CanStopConsent(uid, other);
    }

    private List<EntityUid> GetPartners(EntityUid uid)
    {
        return TryComp<TechnovoidOpenConsentComponent>(uid, out var open)
            ? open.Partners.Where(partner => !TerminatingOrDeleted(partner) && ArePartners(uid, partner)).ToList()
            : new List<EntityUid>();
    }

    private void NoteOpenConsent(EntityUid user, EntityUid target)
    {
        if (user == target)
            return;

        if (TryComp<RpPanelOwnerComponent>(user, out var panel) && panel.Stopped.Remove(target))
            UpdatePanel(target);

        if (!EnsureComp<TechnovoidOpenConsentComponent>(target).Partners.Add(user))
            return;

        var name = Identity.Name(user, EntityManager, target);
        _popup.PopupEntity(Loc.GetString("technovoid-consent-used", ("name", name)), target, target, PopupType.Medium);
    }

    private void ForgetOpenConsent(EntityUid by, EntityUid other)
    {
        if (TryComp<TechnovoidOpenConsentComponent>(by, out var open))
            open.Partners.Remove(other);
    }

    private void RefuseErp(EntityUid user, EntityUid target, ConsentGroup need)
    {
        _popup.PopupEntity(GetErpRefusal(user, target, need), user, user, PopupType.SmallCaution);
    }

    private string GetErpRefusal(EntityUid user, EntityUid target, ConsentGroup need)
    {
        if (!IsAdult(user) || !IsAdult(target))
            return Loc.GetString("rp-wheel-erp-age");

        if (!IsErpEnabled(user))
            return Loc.GetString("technovoid-consent-self-off");

        if (!IsErpEnabled(target))
            return Loc.GetString("technovoid-consent-target-off");

        return HasStopped(target, user)
            ? Loc.GetString("technovoid-consent-status-stopped")
            : Loc.GetString("technovoid-consent-missing", ("groups", ErpConsent.Describe(need & ~GetOpenConsent(target, user))));
    }
}
