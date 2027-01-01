namespace Content.Shared._LuaM.RpPanel;

[RegisterComponent]
public sealed partial class RpPanelOwnerComponent : Component
{
    public static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(2);

    public EntityUid? Target;

    public TimeSpan LastInteraction;

    public RpSpotAction? SpotAction;

    public RpErpMood? LastMood;

    public TimeSpan LastErp;

    public readonly List<string> Recent = new();

    public readonly HashSet<EntityUid> Stopped = new(); // Technovoid
}

public sealed record RpSpotAction(EntityUid Spot, string Interaction, bool Private, int Dominance, RpErpMood Mood, TimeSpan Until);
