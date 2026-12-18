using System.Linq;
using Content.Server.Administration.Managers;
using Content.Server.EUI;
using Content.Shared._LuaM.Lore;
using Content.Shared.Administration;
using Content.Shared.Eui;

namespace Content.Server._LuaM.Lore;

public sealed partial class LoreEditorEui : BaseEui
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IEntityManager _entities = default!;

    private readonly LoreSystem _lore;
    private int _saved;
    private string _error = string.Empty;

    public LoreEditorEui()
    {
        IoCManager.InjectDependencies(this);
        _lore = _entities.System<LoreSystem>();
    }

    public override void Opened()
    {
        base.Opened();
        _lore.AddEditor(this);
        StateDirty();
    }

    public override void Closed()
    {
        base.Closed();
        _lore.RemoveEditor(this);
    }

    public override EuiStateBase GetNewState()
    {
        var state = new LoreEditorEuiState
        {
            Blocks = _lore.Blocks.ToList(),
            Saved = _saved,
            Error = _error,
        };

        _saved = 0;
        _error = string.Empty;
        return state;
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);

        if (IsShutDown)
            return;

        if (!_admin.HasAdminFlag(Player, AdminFlags.Host))
        {
            Close();
            return;
        }

        switch (msg)
        {
            case LoreEditorSaveMessage save:
                Save(save);
                break;
            case LoreEditorDeleteMessage delete:
                _lore.Delete(delete.Id);
                break;
        }
    }

    private void Save(LoreEditorSaveMessage save)
    {
        var title = save.Title.Trim();
        var text = save.Text.TrimEnd();

        if (!Enum.IsDefined(save.Kind) || title.Length == 0 || title.Length > LoreBlock.MaxTitleLength ||
            text.Length > LoreBlock.MaxTextLength)
        {
            _error = "lore-editor-error-invalid";
            StateDirty();
            return;
        }

        var block = _lore.Save(save.Id, save.Kind, title, text, Player.Name);
        if (block == null)
        {
            _error = "lore-editor-error-full";
            StateDirty();
            return;
        }

        _saved = block.Id;
    }
}
