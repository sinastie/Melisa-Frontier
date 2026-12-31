using Content.Client.Eui;
using Content.Shared._Technovoid.Lore;
using Content.Shared._Technovoid.Names;
using Content.Shared.Eui;

namespace Content.Client._Technovoid.Lore;

public sealed class LoreChangesEui : BaseEui
{
    private readonly LoreChangesWindow _window;

    public LoreChangesEui()
    {
        _window = new LoreChangesWindow();
        _window.OnClose += () => SendMessage(new CloseEuiMessage());
        _window.OnSave += (id, kind, from, to, note) => SendMessage(new LoreChangesSaveMessage
        {
            Id = id,
            Kind = kind,
            From = from,
            To = to,
            Note = note,
        });
        _window.OnDone += (id, done) => SendMessage(new LoreChangesDoneMessage { Id = id, Done = done });
        _window.OnRename += (kind, id, name) => SendMessage(new GameNameSaveMessage { Kind = kind, Id = id, Name = name });
        _window.OnDelete += id => SendMessage(new LoreChangesDeleteMessage { Id = id });
    }

    public override void Opened()
    {
        _window.OpenCentered();
    }

    public override void Closed()
    {
        _window.Close();
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is LoreChangesEuiState changes)
            _window.UpdateState(changes);
    }
}
