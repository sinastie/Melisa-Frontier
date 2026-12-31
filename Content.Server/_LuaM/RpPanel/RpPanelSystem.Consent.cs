using System.Linq;
using Content.Server.EUI;
using Content.Shared._LuaM.RpPanel;
using Content.Shared._Technovoid.Consent; // Technovoid
using Content.Shared.Database;
using Content.Shared.IdentityManagement;
using Content.Shared.Verbs;
using Robust.Shared.Player;

namespace Content.Server._LuaM.RpPanel;

public sealed partial class RpPanelSystem
{
    [Dependency] private EuiManager _eui = default!;

    private static readonly TimeSpan ConsentRefusePause = TimeSpan.FromMinutes(5);

    private readonly List<RpConsentEui> _consentWindows = new();

    public bool HasConsent(EntityUid user, EntityUid target)
    {
        return user == target || Allows(user, target) && Allows(target, user);
    }

    public void StopConsent(EntityUid by, EntityUid other)
    {
        if (TerminatingOrDeleted(other) || !TryComp<RpPanelOwnerComponent>(by, out var panel))
            return;

        var stopped = panel.Consents.Remove(other);
        stopped |= GetOpenConsent(by, other) != ConsentGroup.None; // Technovoid
        ForgetOpenConsent(by, other); // Technovoid
        if (TryComp<RpPanelOwnerComponent>(other, out var otherPanel))
            stopped |= otherPanel.Consents.Remove(by);

        if (!stopped)
            return;

        panel.Refusals[other] = _timing.CurTime + ConsentRefusePause;

        foreach (var window in _consentWindows.Where(w => !w.Waiting && IsBetween(w, by, other)).ToArray())
            window.Close();

        Popup(by, "rp-consent-stopped-self");
        Popup(other, "rp-consent-stopped-other");
        _adminLogger.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(by):player} stopped ERP consent with {ToPrettyString(other):target}");
        UpdatePanel(by);
        UpdatePanel(other);
    }

    public void AcceptConsent(RpConsentEui window)
    {
        if (!window.Waiting)
            return;

        if (window.Player.AttachedEntity != window.Target ||
            !CanErp(window.User, window.Target) ||
            !TryComp<ActorComponent>(window.User, out var user) ||
            user.PlayerSession.UserId != window.UserId ||
            !TryComp<RpPanelOwnerComponent>(window.User, out var userPanel) ||
            !TryComp<RpPanelOwnerComponent>(window.Target, out var targetPanel))
        {
            window.Close();
            return;
        }

        window.Waiting = false;
        window.StateDirty();
        userPanel.Consents[window.Target] = window.Player.UserId;
        userPanel.Refusals.Remove(window.Target);
        targetPanel.Consents[window.User] = window.UserId;
        targetPanel.Refusals.Remove(window.User);

        _adminLogger.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(window.Target):player} gave ERP consent to {ToPrettyString(window.User):target}");
        UpdatePanel(window.User);
        UpdatePanel(window.Target);
        ProcessInteraction(window.User, window.Target, window.Interaction, window.PrivateMode, window.Dominance, window.Mood);
    }

    public void OnConsentClosed(RpConsentEui window)
    {
        _consentWindows.Remove(window);

        if (!window.Waiting)
            return;

        window.Waiting = false;
        if (TryComp<RpPanelOwnerComponent>(window.Target, out var panel))
            panel.Refusals[window.User] = _timing.CurTime + ConsentRefusePause;

        if (TerminatingOrDeleted(window.User))
            return;

        Popup(window.User, "rp-consent-refused");
        _adminLogger.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(window.Target):player} refused ERP consent to {ToPrettyString(window.User):target}");
        UpdatePanel(window.User);
    }

    public RpConsentEuiState GetConsentWindowState(RpConsentEui window)
    {
        var name = TerminatingOrDeleted(window.User) ? string.Empty : Identity.Name(window.User, EntityManager, window.Target);
        return new RpConsentEuiState(GetNetEntity(window.User), name, window.Interaction, window.Until, window.Waiting);
    }

    private bool Allows(EntityUid owner, EntityUid other)
    {
        return TryComp<RpPanelOwnerComponent>(owner, out var panel)
               && TryComp<ActorComponent>(other, out var actor)
               && panel.Consents.TryGetValue(other, out var id)
               && id == actor.PlayerSession.UserId;
    }

    private void AskConsent(EntityUid user, EntityUid target, RpInteraction interaction, bool privateMode, int dominance, RpErpMood mood)
    {
        if (!CanRunInteraction(user, target, interaction.Range, out _) ||
            !TryComp<ActorComponent>(user, out var userActor) ||
            !TryComp<ActorComponent>(target, out var targetActor) ||
            !TryComp<RpPanelOwnerComponent>(target, out var targetPanel))
            return;

        var now = _timing.CurTime;
        if (targetPanel.Refusals.TryGetValue(user, out var until) && until > now)
        {
            Popup(user, "rp-consent-refused");
            return;
        }

        if (_consentWindows.Any(w => w.Waiting && (w.User == user || w.Target == target || IsBetween(w, user, target))))
        {
            Popup(user, "rp-consent-busy");
            return;
        }

        var window = new RpConsentEui(this, user, userActor.PlayerSession.UserId, target, interaction.ID,
            privateMode, dominance, mood, now + RpPanelOwnerComponent.ConsentAnswerTime);
        _consentWindows.Add(window);
        _eui.OpenEui(window, targetActor.PlayerSession);

        Popup(user, "rp-consent-sent");
        UpdatePanel(user);
    }

    private void UpdateConsents()
    {
        if (_consentWindows.Count == 0)
            return;

        var now = _timing.CurTime;
        foreach (var window in _consentWindows.ToArray())
        {
            if (TerminatingOrDeleted(window.User) || TerminatingOrDeleted(window.Target) || window.Waiting && now >= window.Until)
                window.Close();
        }
    }

    private void UpdatePanel(EntityUid uid)
    {
        if (!TryComp<RpPanelOwnerComponent>(uid, out var panel) || panel.Target is not { } target || TerminatingOrDeleted(target))
            return;

        var (status, until) = GetConsentStatus(uid, target);
        var state = new RpPanelBuiState(GetNetEntity(uid), GetNetEntity(target), TargetAllowsErp(uid, target), status, until,
            GetChosenConsent(target, uid), CanStopConsent(uid, target)); // Technovoid
        _ui.SetUiState(uid, RpPanelKey.Key, state);
        _ui.SetUiState(uid, RpPanelKey.Wheel, state);
    }

    private (RpConsentStatus Status, TimeSpan Until) GetConsentStatus(EntityUid user, EntityUid target)
    {
        if (HasConsent(user, target))
            return (RpConsentStatus.Granted, TimeSpan.Zero);

        if (_consentWindows.FirstOrDefault(w => w.Waiting && w.User == user && w.Target == target) is { } window)
            return (RpConsentStatus.Waiting, window.Until);

        return TryComp<RpPanelOwnerComponent>(target, out var panel) &&
               panel.Refusals.TryGetValue(user, out var until) && until > _timing.CurTime
            ? (RpConsentStatus.Refused, until)
            : (RpConsentStatus.None, TimeSpan.Zero);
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

    private static bool IsBetween(RpConsentEui window, EntityUid first, EntityUid second)
    {
        return window.User == first && window.Target == second || window.User == second && window.Target == first;
    }
}
