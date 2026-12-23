using Content.Shared._LuaM.CCVar;
using Content.Shared._LuaM.RpPanel;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;

namespace Content.Client._LuaM.RpPanel;

public sealed partial class RpWheelBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [Dependency] private IConfigurationManager _cfg = default!;

    [ViewVariables]
    private RpWheelMenu? _menu;

    protected override void Open()
    {
        base.Open();

        _menu = this.CreateDisposableControl<RpWheelMenu>();
        _menu.OnClose += Close;
        _menu.OnCarry += () => SendMessage(new RpWheelCarryMessage());
        _menu.OnStopConsent += () => SendMessage(new RpPanelStopConsentMessage());
        _menu.OnAction += (id, spot) =>
        {
            var mood = (RpErpMood) _cfg.GetCVar(LuaMCVars.RpErpMood);
            SendMessage(new RpPanelSendMessage(id, false, _cfg.GetCVar(LuaMCVars.RpErpDominance),
                Enum.IsDefined(mood) ? mood : RpErpMood.Passionate, EntMan.GetNetEntity(spot)));
        };

        var wheel = EntMan.System<RpWheelSystem>();
        _menu.Spot = wheel.Spot;
        _menu.OpenAt(wheel.ClickPosition);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (_menu == null || state is not RpPanelBuiState newState)
            return;

        _menu.SetTarget(EntMan.GetEntity(newState.User), EntMan.GetEntity(newState.Target), newState.Erp);
        _menu.SetConsent(newState.Consent, newState.ConsentUntil);
    }
}
