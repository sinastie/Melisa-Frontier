using Content.Shared._LuaM.RpPanel;
using Robust.Client.UserInterface;

namespace Content.Client._LuaM.RpPanel;

public sealed class RpPanelBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private RpPanelWindow? _menu;

    private (NetEntity User, NetEntity Target, bool Erp)? _shown;

    protected override void Open()
    {
        base.Open();

        _menu = this.CreateWindow<RpPanelWindow>();
        _menu.OnSendEmote += (interaction, privateMode, dominance, mood) =>
            SendMessage(new RpPanelSendMessage(interaction, privateMode, dominance, mood));
        _menu.OnSendCustomEmote += (emote, privateMode) =>
            SendMessage(new RpPanelCustomEmoteMessage(emote, privateMode));
        _menu.OnSetArousal += value =>
            SendMessage(new RpPanelSetArousalMessage(value));
        _menu.OnStopConsent += () => SendMessage(new RpPanelStopConsentMessage());
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (_menu is null || state is not RpPanelBuiState newState)
            return;

        if (_shown != (newState.User, newState.Target, newState.Erp))
        {
            _shown = (newState.User, newState.Target, newState.Erp);
            _menu.SetTarget(newState.User, newState.Target, newState.Erp);
        }

        _menu.SetConsent(newState.Consent, newState.ConsentUntil, newState.Open, newState.CanStop); // Technovoid
    }
}
