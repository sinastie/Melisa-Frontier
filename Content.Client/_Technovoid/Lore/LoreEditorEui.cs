using Content.Client.Eui;
using Content.Shared._Technovoid.Lore;
using Content.Shared.Eui;

namespace Content.Client._Technovoid.Lore;

public sealed class LoreEditorEui : BaseEui
{
    private readonly LoreEditorWindow _window;

    public LoreEditorEui()
    {
        _window = new LoreEditorWindow();
        _window.OnClose += () => SendMessage(new CloseEuiMessage());
        _window.OnSave += (id, kind, title, text, playerText, hidden) => SendMessage(new LoreEditorSaveMessage
        {
            Id = id,
            Kind = kind,
            Title = title,
            Text = text,
            PlayerText = playerText,
            Hidden = hidden,
        });
        _window.OnDelete += id => SendMessage(new LoreEditorDeleteMessage { Id = id });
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
        if (state is LoreEditorEuiState lore)
            _window.UpdateState(lore);
    }
}
