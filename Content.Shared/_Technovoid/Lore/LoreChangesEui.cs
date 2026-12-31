using Content.Shared._Technovoid.Names;
using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Lore;

[Serializable, NetSerializable]
public enum LoreChangeKind : byte
{
    Faction,
    Place,
    World,
    Term,
}

[Serializable, NetSerializable]
public sealed class LoreChange
{
    public const int MaxNameLength = 120;
    public const int MaxNoteLength = 300;
    public const int MaxChanges = 400;

    public int Id;
    public LoreChangeKind Kind;
    public string From = string.Empty;
    public string To = string.Empty;
    public string Note = string.Empty;
    public bool Done;
    public string Author = string.Empty;
    public DateTime Updated;
}

[Serializable, NetSerializable]
public sealed class LoreChangesEuiState : EuiStateBase
{
    public List<LoreChange> Changes = new();
    public bool CanEdit;
    public bool OpenNames;
    public List<GameNameInfo>? Names;
    public string Error = string.Empty;
}

[Serializable, NetSerializable]
public sealed class LoreChangesSaveMessage : EuiMessageBase
{
    public int Id;
    public LoreChangeKind Kind;
    public string From = string.Empty;
    public string To = string.Empty;
    public string Note = string.Empty;
}

[Serializable, NetSerializable]
public sealed class LoreChangesDoneMessage : EuiMessageBase
{
    public int Id;
    public bool Done;
}

[Serializable, NetSerializable]
public sealed class LoreChangesDeleteMessage : EuiMessageBase
{
    public int Id;
}
