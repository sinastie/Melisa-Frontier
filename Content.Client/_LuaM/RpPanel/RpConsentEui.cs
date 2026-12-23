using Content.Client.Eui;
using Content.Shared._LuaM.RpPanel;
using Content.Shared.Eui;
using JetBrains.Annotations;
using Robust.Client.Graphics;

namespace Content.Client._LuaM.RpPanel;

[UsedImplicitly]
public sealed class RpConsentEui : BaseEui
{
    private readonly RpConsentWindow _window = new();

    public RpConsentEui()
    {
        _window.OnClose += OnWindowClosed;
        _window.OnAccept += () => SendMessage(new RpConsentAcceptMessage());
        _window.OnStop += () => SendMessage(new RpConsentStopMessage());
    }

    public override void HandleState(EuiStateBase state)
    {
        base.HandleState(state);

        if (state is RpConsentEuiState consent)
            _window.SetState(consent);
    }

    public override void Opened()
    {
        base.Opened();
        IoCManager.Resolve<IClyde>().RequestWindowAttention();
        _window.OpenCentered();
    }

    public override void Closed()
    {
        base.Closed();
        _window.OnClose -= OnWindowClosed;
        _window.Close();
    }

    private void OnWindowClosed()
    {
        SendMessage(new CloseEuiMessage());
    }
}
