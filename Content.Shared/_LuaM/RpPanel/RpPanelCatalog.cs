using Content.Shared._LuaM.RpPanel.Requirements;
using Content.Shared.Humanoid;
using Robust.Shared.Audio;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._LuaM.RpPanel;

public sealed class RpCategory
{
    public required string ID { get; init; }
    public required string Name { get; init; }
    public required SpriteSpecifier Icon { get; init; }
    public int Order { get; init; }
    public bool Hidden { get; init; }
}

public sealed class RpInteraction
{
    public required string ID { get; init; }
    public required string Name { get; init; }
    public required RpCategory Category { get; init; }
    public required string TargetSet { get; init; }
    public required string SelfSet { get; init; }
    public required SpriteSpecifier Icon { get; init; }
    public RpInteractionKind Kind { get; init; }
    public SoundSpecifier? Sound { get; init; }
    public float Range { get; init; }
    public float MoanChance { get; init; }
    public bool Erp { get; init; }
    public bool Quick { get; init; }
    public Sex? QuickSex { get; init; }
    public bool Climax { get; init; }
    public List<string>? Strip { get; init; }
    public bool Custom { get; init; }
    public bool ForTarget { get; init; }
    public bool ForSelf { get; init; }
    public bool Hidden { get; init; }
    public int Order { get; init; }
    public List<RpRequirement>? UserRequirements { get; init; }
    public List<RpRequirement>? TargetRequirements { get; init; }
    public RpStateRule? UserRule { get; init; }
    public RpStateRule? TargetRule { get; init; }

    public bool IsFor(bool self)
    {
        return self ? ForSelf : ForTarget;
    }

    public string GetSet(bool self)
    {
        return self ? SelfSet : TargetSet;
    }

    public bool FitsScene(RpScene scene)
    {
        return (UserRule == null || UserRule.Fits(scene.User))
               && (TargetRule == null || TargetRule.Fits(scene.Target));
    }

    public string DescribeUnmet(RpScene scene)
    {
        var parts = new List<string>();
        if (UserRule != null && !UserRule.Fits(scene.User))
            parts.Add(Loc.GetString("rp-state-need-user", ("states", UserRule.Describe(scene.User))));

        if (TargetRule != null && !TargetRule.Fits(scene.Target))
            parts.Add(Loc.GetString("rp-state-need-target", ("states", TargetRule.Describe(scene.Target))));

        return string.Join("; ", parts);
    }
}

[Serializable, NetSerializable]
public sealed record RpCategoryPatch
{
    public string? Name { get; init; }
    public string? Icon { get; init; }
    public int? Order { get; init; }
    public bool Hidden { get; init; }
}

[Serializable, NetSerializable]
public sealed record RpInteractionPatch
{
    public string? Copy { get; init; }
    public string? Name { get; init; }
    public string? Category { get; init; }
    public string? Icon { get; init; }
    public string? Sound { get; init; }
    public RpInteractionKind? Kind { get; init; }
    public bool? Erp { get; init; }
    public float? Range { get; init; }
    public float? Moan { get; init; }
    public bool? Quick { get; init; }
    public RpPhraseSex? QuickSex { get; init; }
    public RpPhraseSex? UserSex { get; init; }
    public RpPhraseSex? TargetSex { get; init; }
    public string? UserState { get; init; }
    public string? TargetState { get; init; }
    public int? Order { get; init; }
    public bool Hidden { get; init; }
}

[Serializable, NetSerializable]
public sealed record RpCatalogPatch
{
    public Dictionary<string, RpCategoryPatch> Categories { get; init; } = new();
    public Dictionary<string, RpInteractionPatch> Interactions { get; init; } = new();
    public HashSet<string> Sets { get; init; } = new();
}

[Serializable, NetSerializable]
public sealed class RpCatalogEvent(RpCatalogPatch patch) : EntityEventArgs
{
    public readonly RpCatalogPatch Patch = patch;
}
