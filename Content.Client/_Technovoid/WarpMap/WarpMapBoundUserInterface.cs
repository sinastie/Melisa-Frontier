using Content.Shared._Technovoid.WarpMap;
using Robust.Client.UserInterface;

namespace Content.Client._Technovoid.WarpMap;

public sealed class WarpMapBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private WarpMapWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<WarpMapWindow>();
        _window.OnPlanetNeeded += planet => SendMessage(new WarpMapPlanetRequestMessage(planet));
        _window.OnBack += () => SendMessage(new WarpMapBackMessage());
        _window.OnWarp += target =>
        {
            if (target.Entity is { } entity)
                SendMessage(new WarpMapEntityMessage(entity));
            else
                SendMessage(new WarpMapPointMessage(target.Map, target.Position));
        };
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        switch (message)
        {
            case WarpMapWorldsMessage worlds:
                _window?.SetWorlds(worlds);
                break;
            case WarpMapPeopleMessage people:
                _window?.SetPeople(people);
                break;
            case WarpMapPlanetMessage planet:
                _window?.SetPlanet(planet);
                break;
        }
    }
}
