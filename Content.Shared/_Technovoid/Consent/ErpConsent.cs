using System.Linq;
using Content.Shared._LuaM.CCVar;
using Content.Shared._LuaM.RpPanel;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Consent;

public enum ConsentMode : byte
{
    None,
    Partial,
    Full,
}

[Flags]
[Serializable, NetSerializable]
public enum ConsentGroup : byte
{
    None = 0,
    Kisses = 1 << 0,
    Caresses = 1 << 1,
    Undressing = 1 << 2,
    Dominance = 1 << 3,
    Toys = 1 << 4,
    Intimacy = 1 << 5,
    Fluids = 1 << 6,
    All = Kisses | Caresses | Undressing | Dominance | Toys | Intimacy | Fluids,
    Full = 1 << 7,
}

public static class ErpConsent
{
    public static readonly ConsentGroup[] Groups =
    [
        ConsentGroup.Kisses,
        ConsentGroup.Caresses,
        ConsentGroup.Undressing,
        ConsentGroup.Dominance,
        ConsentGroup.Toys,
        ConsentGroup.Intimacy,
        ConsentGroup.Fluids,
    ];

    private static readonly Dictionary<ProtoId<RpInteractionCategoryPrototype>, ConsentGroup> Categories = new()
    {
        ["Face"] = ConsentGroup.Kisses,
        ["Head"] = ConsentGroup.Kisses,
        ["Ears"] = ConsentGroup.Kisses,
        ["Neck"] = ConsentGroup.Kisses,
        ["Shoulders"] = ConsentGroup.Kisses,
        ["Back"] = ConsentGroup.Kisses,
        ["Torso"] = ConsentGroup.Kisses,
        ["Hands"] = ConsentGroup.Kisses,
        ["Tail"] = ConsentGroup.Kisses,
        ["Wings"] = ConsentGroup.Kisses,
        ["Caresses"] = ConsentGroup.Caresses,
        ["Foreplay"] = ConsentGroup.Caresses,
        ["Undressing"] = ConsentGroup.Undressing,
        ["Dominance"] = ConsentGroup.Dominance,
        ["Spanks"] = ConsentGroup.Dominance,
        ["TechnovoidToys"] = ConsentGroup.Toys,
        ["Intimacy"] = ConsentGroup.Intimacy,
        ["Situation"] = ConsentGroup.Intimacy,
    };

    public static ConsentGroup GetNeed(RpInteraction interaction)
    {
        if (interaction.Climax)
            return ConsentGroup.Intimacy | ConsentGroup.Fluids;

        return Categories.TryGetValue(interaction.Category.ID, out var need) ? need : ConsentGroup.All;
    }

    public static ConsentGroup GetOpen(int saved)
    {
        var groups = (ConsentGroup) saved;
        return (groups & ConsentGroup.Full) != 0 ? ConsentGroup.All : groups & ConsentGroup.All;
    }

    public static bool Covers(ConsentGroup open, ConsentGroup need)
    {
        return (open & need) == need;
    }

    public static string GetName(ConsentGroup group)
    {
        return Loc.GetString($"technovoid-consent-group-{group.ToString().ToLowerInvariant()}");
    }

    public static string Describe(ConsentGroup groups)
    {
        return string.Join(", ", Groups.Where(group => (groups & group) != 0).Select(group => GetName(group).ToLower()));
    }

    public static ConsentMode GetMode(IConfigurationManager cfg)
    {
        if (!cfg.GetCVar(LuaMCVars.RpErpEnabled))
            return ConsentMode.None;

        return (cfg.GetCVar(ConsentCVars.Groups) & (int) ConsentGroup.Full) != 0 ? ConsentMode.Full : ConsentMode.Partial;
    }

    public static void Choose(IConfigurationManager cfg, ConsentMode mode)
    {
        var groups = (ConsentGroup) cfg.GetCVar(ConsentCVars.Groups) & ConsentGroup.All;
        cfg.SetCVar(ConsentCVars.Groups, (int) (mode == ConsentMode.Full ? groups | ConsentGroup.Full : groups));
        cfg.SetCVar(LuaMCVars.RpErpEnabled, mode != ConsentMode.None);
        cfg.SaveToFile();
    }

    public static void Allow(IConfigurationManager cfg, ConsentGroup group, bool allowed)
    {
        var groups = (ConsentGroup) cfg.GetCVar(ConsentCVars.Groups);
        cfg.SetCVar(ConsentCVars.Groups, (int) (allowed ? groups | group : groups & ~group));
        cfg.SaveToFile();
    }
}
