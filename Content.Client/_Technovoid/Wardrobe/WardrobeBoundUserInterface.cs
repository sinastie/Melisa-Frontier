using Content.Shared._Technovoid.Wardrobe;
using Robust.Client.UserInterface;

namespace Content.Client._Technovoid.Wardrobe;

public sealed class WardrobeBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private WardrobeWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<WardrobeWindow>();
        _window.OnOutfit += (items, wear) => SendMessage(new WardrobeOutfitMessage(items, wear));
        _window.OnTake += (item, count) => SendMessage(new WardrobeTakeMessage(item, count));
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is WardrobeResultMessage result)
            _window?.Tell(result);
    }
}
