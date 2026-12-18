using Content.Client.Eui;
using Content.Shared._LuaM.Lore;
using Content.Shared.Eui;

namespace Content.Client._LuaM.Lore;

public sealed class LoreEditorEui : BaseEui
{
    private readonly LoreEditorWindow _window;

    public LoreEditorEui()
    {
        _window = new LoreEditorWindow();
        _window.OnClose += () => SendMessage(new CloseEuiMessage());
        _window.OnSave += (id, kind, title, text) => SendMessage(new LoreEditorSaveMessage
        {
            Id = id,
            Kind = kind,
            Title = title,
            Text = text,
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
