using Content.Shared._Technovoid.HoverDome;
using Robust.Client.UserInterface;

namespace Content.Client._Technovoid.HoverDome;

public sealed class HoverDomeBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private HoverDomeWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindowCenteredRight<HoverDomeWindow>();
        _window.OnChanged += settings => SendMessage(new HoverDomeSettingsMessage(settings));
        _window.OnMap += () => SendMessage(new HoverDomeMapMessage());
        _window.OnFold += () => SendMessage(new HoverDomeFoldMessage());
        Refresh();
    }

    public void Refresh()
    {
        if (EntMan.TryGetComponent(Owner, out HoverDomeComponent? dome))
            _window?.Load(dome);
    }
}
