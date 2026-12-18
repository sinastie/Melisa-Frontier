using Content.Shared.Dataset;
using Content.Shared.Humanoid;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._LuaM.RpPanel;

public static class RpPhraseDatasets
{
    public const int MaxPhrases = 30;
    public const int MaxLength = RpCustomEmote.MaxMessageLength;

    public static readonly ProtoId<LocalizedDatasetPrototype> ClimaxFemale = "RpClimaxFemaleMessages";
    public static readonly ProtoId<LocalizedDatasetPrototype> ClimaxMale = "RpClimaxMaleMessages";

    public static bool IsEditable(IPrototypeManager prototype, string dataset)
    {
        if (dataset == ClimaxFemale.Id || dataset == ClimaxMale.Id)
            return true;

        foreach (var interaction in prototype.EnumeratePrototypes<RpInteractionPrototype>())
        {
            if (!interaction.Climax && (interaction.Messages?.Id == dataset || interaction.SelfMessages?.Id == dataset))
                return true;
        }

        return false;
    }
}

[Serializable, NetSerializable]
public enum RpPhraseSex : byte
{
    Any,
    Female,
    Male,
}

[Serializable, NetSerializable]
public sealed record RpPhrase(string Text, RpPhraseSex User = RpPhraseSex.Any, RpPhraseSex Target = RpPhraseSex.Any)
{
    public bool Fits(Sex? user, Sex? target)
    {
        return Matches(User, user) && Matches(Target, target);
    }

    private static bool Matches(RpPhraseSex need, Sex? sex)
    {
        return need switch
        {
            RpPhraseSex.Female => sex == Sex.Female,
            RpPhraseSex.Male => sex == Sex.Male,
            _ => true,
        };
    }
}

[Serializable, NetSerializable]
public sealed class RpPhraseRequestEvent : EntityEventArgs;

[Serializable, NetSerializable]
public sealed class RpPhraseSaveEvent(string dataset, List<RpPhrase>? phrases) : EntityEventArgs
{
    public readonly string Dataset = dataset;
    public readonly List<RpPhrase>? Phrases = phrases;
}

[Serializable, NetSerializable]
public sealed class RpPhraseStateEvent(Dictionary<string, List<RpPhrase>> phrases) : EntityEventArgs
{
    public readonly Dictionary<string, List<RpPhrase>> Phrases = phrases;
}
