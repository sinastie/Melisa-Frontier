namespace Content.Shared._LuaM.RpPanel;

public enum RpErpLevel : byte
{
    Low,
    Mid,
    High,
}

public enum RpErpRole : byte
{
    Sub,
    Eq,
    Dom,
}

public readonly record struct RpErpFeel(int Dominance, RpErpMood Mood, RpErpLevel Level)
{
    private const int RoleEdge = 35;

    public RpErpRole Role => GetRole(Dominance);

    public static RpErpFeel Create(int dominance, RpErpMood mood, float arousal)
    {
        var level = RpArousalComponent.GetLevel(arousal);
        return new RpErpFeel(dominance, mood == RpErpMood.Auto ? GetMood(dominance, level) : mood, level);
    }

    public float GetChemistry(RpErpFeel other)
    {
        var moods = 1.25f - 0.2f * Math.Abs((int) Mood - (int) other.Mood);
        if (Role == RpErpRole.Eq || other.Role == RpErpRole.Eq)
            return moods;

        return moods * (Role == other.Role ? 0.85f : 1.2f);
    }

    private static RpErpMood GetMood(int dominance, RpErpLevel level)
    {
        return (RpErpMood) ((int) level + (GetRole(dominance) == RpErpRole.Dom ? 1 : 0));
    }

    private static RpErpRole GetRole(int dominance)
    {
        return dominance switch
        {
            <= -RoleEdge => RpErpRole.Sub,
            >= RoleEdge => RpErpRole.Dom,
            _ => RpErpRole.Eq,
        };
    }
}
