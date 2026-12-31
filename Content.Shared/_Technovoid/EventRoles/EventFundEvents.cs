using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.EventRoles;

[Serializable, NetSerializable]
public sealed class EventFundRequestEvent : EntityEventArgs;

[Serializable, NetSerializable]
public sealed class EventFundLimitEvent(EventUplink kind, int amount) : EntityEventArgs
{
    public readonly EventUplink Kind = kind;
    public readonly int Amount = amount;
}

[Serializable, NetSerializable]
public sealed class EventFundRefillEvent(NetUserId user) : EntityEventArgs
{
    public readonly NetUserId User = user;
}

[Serializable, NetSerializable]
public sealed class EventFundStateEvent(Dictionary<EventUplink, int> limits, List<EventFundSpending> spent) : EntityEventArgs
{
    public readonly Dictionary<EventUplink, int> Limits = limits;
    public readonly List<EventFundSpending> Spent = spent;
}

[Serializable, NetSerializable]
public readonly record struct EventFundSpending(NetUserId User, string Name, int Spent, int Left);
