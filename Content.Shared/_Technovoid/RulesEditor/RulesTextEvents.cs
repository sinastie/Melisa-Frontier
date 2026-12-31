using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.RulesEditor;

[Serializable, NetSerializable]
public sealed class RulesTextsEvent(Dictionary<string, string> texts) : EntityEventArgs
{
    public readonly Dictionary<string, string> Texts = texts;
}

[Serializable, NetSerializable]
public sealed class RulesTextSaveEvent(string id, string? text) : EntityEventArgs
{
    public const int MaxLength = 20000;

    public readonly string Id = id;
    public readonly string? Text = text;
}
