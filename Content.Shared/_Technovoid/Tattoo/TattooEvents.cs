using Content.Shared.Eui;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Tattoo;

[Serializable, NetSerializable]
public enum TattooRefusal : byte
{
    None,
    Off,
    Green,
    Closed,
}

[Serializable, NetSerializable]
public sealed class TattooAskEvent : EntityEventArgs;

[Serializable, NetSerializable]
public sealed class TattooAnswerEvent(TattooRefusal refusal, float hours, DateTime? until) : EntityEventArgs
{
    public readonly TattooRefusal Refusal = refusal;
    public readonly float Hours = hours;
    public readonly DateTime? Until = until;
}

[Serializable, NetSerializable]
public enum TattooVerdict : byte
{
    Strip,
    Day,
    Week,
    Forever,
}

[Serializable, NetSerializable]
public sealed class TattooReviewState(string name, ProtoId<SpeciesPrototype> species, Sex sex, Color skin, string ink) : EuiStateBase
{
    public readonly string Name = name;
    public readonly ProtoId<SpeciesPrototype> Species = species;
    public readonly Sex Sex = sex;
    public readonly Color Skin = skin;
    public readonly string Ink = ink;
}

[Serializable, NetSerializable]
public sealed class TattooReviewMsg(TattooVerdict verdict) : EuiMessageBase
{
    public readonly TattooVerdict Verdict = verdict;
}
