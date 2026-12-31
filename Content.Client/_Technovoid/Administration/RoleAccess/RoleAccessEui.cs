using Content.Client.Eui;
using Content.Shared._Technovoid.Administration.RoleAccess;
using Content.Shared.Eui;
using JetBrains.Annotations;

namespace Content.Client._Technovoid.Administration.RoleAccess;

[UsedImplicitly]
public sealed class RoleAccessEui : BaseEui
{
    private readonly RoleAccessWindow _window = new();

    public RoleAccessEui()
    {
        _window.Sent += SendMessage;
        _window.OnClose += () => SendMessage(new CloseEuiMessage());
    }

    public override void Opened()
    {
        base.Opened();
        _window.OpenCentered();
    }

    public override void Closed()
    {
        base.Closed();
        _window.Close();
    }

    public override void HandleState(EuiStateBase state)
    {
        base.HandleState(state);
        if (state is RoleAccessEuiState access)
            _window.Update(access.People);
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (msg is AccessDoneMessage done)
            _window.Say(done.Text, done.Undo);
    }
}
