using System.Linq;
using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Server.EUI;
using Content.Server._Technovoid.Names;
using Content.Shared._Technovoid.Lore;
using Content.Shared._Technovoid.Names;
using Content.Shared.Administration;
using Content.Shared.Eui;

namespace Content.Server._Technovoid.Lore;

public sealed partial class LoreChangesEui : BaseEui
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IEntityManager _entities = default!;

    private readonly LoreChangesSystem _changes;
    private readonly GameNameSystem _names;
    private readonly bool _openNames;
    private string _error = string.Empty;

    public LoreChangesEui(bool openNames = false)
    {
        IoCManager.InjectDependencies(this);
        _changes = _entities.System<LoreChangesSystem>();
        _names = _entities.System<GameNameSystem>();
        _openNames = openNames;
    }

    public override void Opened()
    {
        base.Opened();
        _admin.OnPermsChanged += OnPermsChanged;
        _changes.AddViewer(this);
        StateDirty();
    }

    public override void Closed()
    {
        base.Closed();
        _admin.OnPermsChanged -= OnPermsChanged;
        _changes.RemoveViewer(this);
    }

    public override EuiStateBase GetNewState()
    {
        var canEdit = CanEdit();
        var state = new LoreChangesEuiState
        {
            Changes = canEdit ? _changes.Changes.ToList() : _changes.GetPlayerChanges(),
            CanEdit = canEdit,
            OpenNames = _openNames,
            Names = CanRename() ? _names.GetNames().ToList() : null,
            Error = _error,
        };

        _error = string.Empty;
        return state;
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);

        if (IsShutDown)
            return;

        if (msg is GameNameSaveMessage name)
        {
            if (CanRename())
                Rename(name);

            return;
        }

        if (!CanEdit())
            return;

        switch (msg)
        {
            case LoreChangesSaveMessage save:
                Save(save);
                break;
            case LoreChangesDoneMessage done:
                _changes.SetDone(done.Id, done.Done, Player.Name);
                break;
            case LoreChangesDeleteMessage delete:
                _changes.Delete(delete.Id);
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

    private bool CanRename()
    {
        return _admin.HasAdminFlag(Player, AdminFlags.Host);
    }

    private void Rename(GameNameSaveMessage message)
    {
        var name = Clean(message.Name).Replace("[", string.Empty).Replace("]", string.Empty);
        if (name.Length <= GameNameChange.MaxLength && _names.Rename(message.Kind, message.Id, name, Player.Name))
            return;

        _error = "game-names-error-invalid";
        StateDirty();
    }

    private void Save(LoreChangesSaveMessage save)
    {
        var from = Clean(save.From);
        var to = Clean(save.To);
        var note = Clean(save.Note);

        if (!Enum.IsDefined(save.Kind) || from.Length == 0 || from.Length > LoreChange.MaxNameLength ||
            to.Length > LoreChange.MaxNameLength || note.Length > LoreChange.MaxNoteLength)
        {
            _error = "lore-changes-error-invalid";
            StateDirty();
            return;
        }

        if (_changes.Save(save.Id, save.Kind, from, to, note, Player.Name) != null)
            return;

        _error = "lore-changes-error-full";
        StateDirty();
    }

    private static string Clean(string text)
    {
        return text.Replace('\u2014', '-').Replace('\u2013', '-').Trim();
    }
}
