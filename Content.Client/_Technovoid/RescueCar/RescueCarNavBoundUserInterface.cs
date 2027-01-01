using Content.Shared._Technovoid.RescueCar;
using Robust.Client.UserInterface;

namespace Content.Client._Technovoid.RescueCar;

public sealed class RescueCarNavBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private RescueCarNavWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindowCenteredRight<RescueCarNavWindow>();
        _window.Seat = Owner;
        _window.OnGoal += (grid, spot) => SendMessage(new RescueCarGoalMessage(grid, spot));
        _window.OnOrder += order => SendMessage(new RescueCarOrderMessage(order));
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is RescueCarNavMessage state)
            _window?.Load(state);
    }
}
