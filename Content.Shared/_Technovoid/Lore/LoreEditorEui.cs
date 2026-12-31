using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Lore;

[Serializable, NetSerializable]
public enum LoreBlockKind : byte
{
    World,
    Faction,
    Place,
    Character,
    Technology,
    Idea,
}

[Serializable, NetSerializable]
public sealed class LoreBlock
{
    public const int MaxTitleLength = 120;
    public const int MaxTextLength = 40000;
    public const int MaxBlocks = 400;
    public const int MaxTotalLength = 1000000;

    public int Id;
    public LoreBlockKind Kind;
    public string Title = string.Empty;
    public string Text = string.Empty;
    public string? PlayerText;
    public bool Hidden;
    public string Author = string.Empty;
    public DateTime Updated;
}

[Serializable, NetSerializable]
public sealed class LoreEditorEuiState : EuiStateBase
{
    public List<LoreBlock> Blocks = new();
    public bool CanEdit;
    public LoreBlockKind? InitialFilter;
    public int Saved;
    public string Error = string.Empty;
}

[Serializable, NetSerializable]
public sealed class LoreEditorSaveMessage : EuiMessageBase
{
    public int Id;
    public LoreBlockKind Kind;
    public string Title = string.Empty;
    public string Text = string.Empty;
    public string PlayerText = string.Empty;
    public bool Hidden;
}

[Serializable, NetSerializable]
public sealed class LoreEditorDeleteMessage : EuiMessageBase
{
    public int Id;
}
