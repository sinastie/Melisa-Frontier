using Content.Shared._Technovoid.Consent; // Technovoid
using Robust.Shared.Serialization;

namespace Content.Shared._LuaM.RpPanel;

[Serializable, NetSerializable]
public enum RpPanelKey : byte
{
    Key,
    Wheel,
}

[Serializable, NetSerializable]
public enum RpErpMood : byte
{
    Tender = 0,
    Playful = 1,
    Passionate = 2,
    Rough = 3,
    Auto = 4,
}

[Serializable, NetSerializable]
public sealed class RpPanelBuiState(
    NetEntity user,
    NetEntity target,
    bool erp,
    RpConsentStatus consent,
    TimeSpan consentUntil,
    ConsentGroup open, // Technovoid
    bool canStop) : BoundUserInterfaceState // Technovoid
{
    public NetEntity User { get; } = user;
    public NetEntity Target { get; } = target;
    public bool Erp { get; } = erp;
    public RpConsentStatus Consent { get; } = consent;
    public TimeSpan ConsentUntil { get; } = consentUntil;
    public ConsentGroup Open { get; } = open; // Technovoid
    public bool CanStop { get; } = canStop; // Technovoid
}

[Serializable, NetSerializable]
public sealed class RpPanelSendMessage(
    string interaction,
    bool privateMode,
    int dominance = 0,
    RpErpMood mood = RpErpMood.Passionate,
    NetEntity? spot = null) : BoundUserInterfaceMessage
{
    public readonly string Interaction = interaction;
    public readonly bool PrivateMode = privateMode;
    public readonly int Dominance = Math.Clamp(dominance, -100, 100);
    public readonly RpErpMood Mood = mood;
    public readonly NetEntity? Spot = spot;
}

[Serializable, NetSerializable]
public sealed class RpPanelSetArousalMessage(float value) : BoundUserInterfaceMessage
{
    public readonly float Value = value;
}

[Serializable, NetSerializable]
public sealed class RpPanelStopConsentMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class RpPanelCustomEmoteMessage(RpCustomEmote emote, bool privateMode) : BoundUserInterfaceMessage
{
    public readonly RpCustomEmote Emote = emote;
    public readonly bool PrivateMode = privateMode;
}

[Serializable, NetSerializable]
public sealed class RpWheelCarryMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class RpWheelRequestEvent(NetEntity target) : EntityEventArgs
{
    public readonly NetEntity Target = target;
}

[ByRefEvent]
public readonly record struct RpPanelOpenEvent(EntityUid Target);
