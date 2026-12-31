using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Names;

[Serializable, NetSerializable]
public enum GameNameKind : byte
{
    Job,
    Department,
    Antag,
    Faction,
    Station,
    Planet,
    Star,
    Sector,
    Ship,
    Channel,
}

[Serializable, NetSerializable]
public sealed class GameNameChange
{
    public const int MaxLength = 64;

    public GameNameKind Kind;
    public string Id = string.Empty;
    public string Name = string.Empty;
}

[Serializable, NetSerializable]
public sealed class GameNameInfo
{
    public GameNameKind Kind;
    public string Id = string.Empty;
    public string Original = string.Empty;
    public string Current = string.Empty;
}

[Serializable, NetSerializable]
public sealed class GameNamesEvent(List<GameNameChange> changes) : EntityEventArgs
{
    public readonly List<GameNameChange> Changes = changes;
}

[Serializable, NetSerializable]
public sealed class GameNameSaveMessage : EuiMessageBase
{
    public GameNameKind Kind;
    public string Id = string.Empty;
    public string Name = string.Empty;
}
