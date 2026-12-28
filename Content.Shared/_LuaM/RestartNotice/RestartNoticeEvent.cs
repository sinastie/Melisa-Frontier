using Robust.Shared.Serialization;

namespace Content.Shared._LuaM.RestartNotice;

[Serializable, NetSerializable]
public sealed class RestartNoticeEvent(TimeSpan? left) : EntityEventArgs
{
    public readonly TimeSpan? Left = left;
}
