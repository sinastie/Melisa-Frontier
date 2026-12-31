using Content.Shared._Technovoid.Lore;
using Content.Shared._LuaM.Roadmap;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Sections;

public static class PlayerSections
{
    public const string ChangesDone = "changes-done";
    public const string ChangesQueue = "changes-queue";

    public static string Of(LoreBlockKind kind) => string.Concat("lore-", kind.ToString());

    public static string Of(LoreChangeKind kind) => string.Concat("changes-", kind.ToString());

    public static string Of(RoadmapStage stage) => string.Concat("roadmap-", stage.ToString());

    public static string OfGuide(string id) => string.Concat("guide-", id);
}

[Serializable, NetSerializable]
public sealed class PlayerSectionsEvent(List<string> hidden) : EntityEventArgs
{
    public readonly List<string> Hidden = hidden;
}

[Serializable, NetSerializable]
public sealed class PlayerSectionSetEvent(string key, bool shown) : EntityEventArgs
{
    public readonly string Key = key;
    public readonly bool Shown = shown;
}
