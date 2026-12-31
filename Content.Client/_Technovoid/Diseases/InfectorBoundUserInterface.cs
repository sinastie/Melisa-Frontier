using Content.Shared._Technovoid.Diseases;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._Technovoid.Diseases;

[UsedImplicitly]
public sealed class InfectorBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private InfectorWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<InfectorWindow>();
        _window.OnSet += settings => SendMessage(new InfectorSetMessage(settings));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is InfectorState infector)
            _window?.Load(infector);
    }
}
