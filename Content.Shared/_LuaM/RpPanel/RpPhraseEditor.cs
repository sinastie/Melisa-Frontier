using Content.Shared.Dataset;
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
public sealed class RpPhraseRequestEvent : EntityEventArgs;

[Serializable, NetSerializable]
public sealed class RpPhraseSaveEvent(string dataset, List<string>? phrases) : EntityEventArgs
{
    public readonly string Dataset = dataset;
    public readonly List<string>? Phrases = phrases;
}

[Serializable, NetSerializable]
public sealed class RpPhraseStateEvent(Dictionary<string, List<string>> phrases) : EntityEventArgs
{
    public readonly Dictionary<string, List<string>> Phrases = phrases;
}
