using System.Linq;
using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Server.EUI;
using Content.Shared._Technovoid.Lore;
using Content.Shared.Administration;
using Content.Shared.Eui;

namespace Content.Server._Technovoid.Lore;

public sealed partial class LoreEditorEui : BaseEui
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IEntityManager _entities = default!;

    private readonly LoreSystem _lore;
    private LoreBlockKind? _initialFilter;
    private int _saved;
    private string _error = string.Empty;

    public LoreEditorEui(LoreBlockKind? initialFilter = null)
    {
        IoCManager.InjectDependencies(this);
        _lore = _entities.System<LoreSystem>();
        _initialFilter = initialFilter;
    }

    public override void Opened()
    {
        base.Opened();
        _admin.OnPermsChanged += OnPermsChanged;
        _lore.AddEditor(this);
        StateDirty();
    }

    public override void Closed()
    {
        base.Closed();
        _admin.OnPermsChanged -= OnPermsChanged;
        _lore.RemoveEditor(this);
    }

    public override EuiStateBase GetNewState()
    {
        var canEdit = CanEdit();
        var state = new LoreEditorEuiState
        {
            Blocks = canEdit ? _lore.Blocks.ToList() : _lore.GetPlayerBlocks(),
            CanEdit = canEdit,
            InitialFilter = _initialFilter,
            Saved = _saved,
            Error = _error,
        };

        _initialFilter = null;
        _saved = 0;
        _error = string.Empty;
        return state;
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);

        if (IsShutDown || !CanEdit())
            return;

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

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (args.Player == Player)
            StateDirty();
    }

    private bool CanEdit()
    {
        return _admin.HasAdminFlag(Player, AdminFlags.Admin);
    }

    private void Save(LoreEditorSaveMessage save)
    {
        var title = save.Title.Trim();
        var text = save.Text.TrimEnd();
        var playerText = save.PlayerText.TrimEnd();

        if (!Enum.IsDefined(save.Kind) || title.Length == 0 || title.Length > LoreBlock.MaxTitleLength ||
            text.Length > LoreBlock.MaxTextLength || playerText.Length > LoreBlock.MaxTextLength)
        {
            _error = "lore-editor-error-invalid";
            StateDirty();
            return;
        }

        var block = _lore.Save(save.Id, save.Kind, title, text, playerText, save.Hidden, Player.Name);
        if (block == null)
        {
            _error = "lore-editor-error-full";
            StateDirty();
            return;
        }

        _saved = block.Id;
    }
}
