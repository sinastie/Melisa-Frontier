using Content.Shared._LuaM.RpPanel;
using Content.Shared.Database;
using Content.Shared.Verbs;

namespace Content.Server._LuaM.RpPanel;

public sealed partial class RpPanelSystem
{
    public void StopConsent(EntityUid by, EntityUid other)
    {
        if (TerminatingOrDeleted(other) || !CanStopConsent(by, other) || !TryComp<RpPanelOwnerComponent>(by, out var panel)) // Technovoid
            return;

        panel.Stopped.Add(other); // Technovoid
        ForgetOpenConsent(by, other); // Technovoid

        Popup(by, "rp-consent-stopped-self");
        Popup(other, "rp-consent-stopped-other");
        _adminLogger.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(by):player} stopped ERP consent with {ToPrettyString(other):target}");
        UpdatePanel(by);
        UpdatePanel(other);
    }

    private void UpdatePanel(EntityUid uid)
    {
        if (!TryComp<RpPanelOwnerComponent>(uid, out var panel) || panel.Target is not { } target || TerminatingOrDeleted(target))
            return;

        var state = new RpPanelBuiState(GetNetEntity(uid), GetNetEntity(target), TargetAllowsErp(uid, target),
            GetOpenConsent(target, uid), HasStopped(target, uid), CanStopConsent(uid, target)); // Technovoid
        _ui.SetUiState(uid, RpPanelKey.Key, state);
        _ui.SetUiState(uid, RpPanelKey.Wheel, state);
    }

    private void AddConsentVerb(EntityUid user, EntityUid target, GetVerbsEvent<Verb> args)
    {
        if (user == target || !ArePartners(user, target)) // Technovoid
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("rp-consent-stop-verb"),
            Category = new VerbCategory("rp-panel-verb-category-intimacy", IntimacyIcon),
            Priority = 30,
            Act = () => StopConsent(user, target),
        });
    }
}
