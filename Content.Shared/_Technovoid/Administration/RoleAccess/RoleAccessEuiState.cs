using Content.Shared.Eui;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Administration.RoleAccess;

[Serializable, NetSerializable]
public enum AccessRole : byte
{
    Player,
    Mapper,
    Moderator,
    Admin,
    Host,
    Custom,
}

[Serializable, NetSerializable]
public enum AccessPlace : byte
{
    Offline,
    Lobby,
    Round,
    Ghost,
    Lab,
}

[Serializable, NetSerializable]
public enum AccessLock : byte
{
    None,
    Founder,
    Self,
}

[Serializable, NetSerializable]
public sealed class AccessPerson
{
    public NetUserId Id;
    public string Name = string.Empty;
    public AccessPlace Place;
    public string? Job;
    public DateTime First;
    public DateTime Seen;
    public TimeSpan Played;
    public AccessRole Role;
    public string? Rank;
    public bool Paused;
    public AccessLock Lock;
}

[Serializable, NetSerializable]
public sealed class RoleAccessEuiState(List<AccessPerson> people) : EuiStateBase
{
    public readonly List<AccessPerson> People = people;
}

[Serializable, NetSerializable]
public sealed class AccessGrantMessage(NetUserId id, AccessRole role) : EuiMessageBase
{
    public readonly NetUserId Id = id;
    public readonly AccessRole Role = role;
}

[Serializable, NetSerializable]
public sealed class AccessPauseMessage(NetUserId id, bool paused) : EuiMessageBase
{
    public readonly NetUserId Id = id;
    public readonly bool Paused = paused;
}

[Serializable, NetSerializable]
public sealed class AccessUndoMessage : EuiMessageBase;

[Serializable, NetSerializable]
public sealed class AccessDetailsMessage : EuiMessageBase;

[Serializable, NetSerializable]
public sealed class AccessDoneMessage(string text, bool undo) : EuiMessageBase
{
    public readonly string Text = text;
    public readonly bool Undo = undo;
}
