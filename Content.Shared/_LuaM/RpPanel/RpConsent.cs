using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared._LuaM.RpPanel;

[Serializable, NetSerializable]
public enum RpConsentStatus : byte
{
    None,
    Waiting,
    Refused,
    Granted,
}

[Serializable, NetSerializable]
public sealed class RpConsentEuiState(NetEntity user, string name, string interaction, TimeSpan until, bool waiting) : EuiStateBase
{
    public readonly NetEntity User = user;
    public readonly string Name = name;
    public readonly string Interaction = interaction;
    public readonly TimeSpan Until = until;
    public readonly bool Waiting = waiting;
}

[Serializable, NetSerializable]
public sealed class RpConsentAcceptMessage : EuiMessageBase;

[Serializable, NetSerializable]
public sealed class RpConsentStopMessage : EuiMessageBase;
