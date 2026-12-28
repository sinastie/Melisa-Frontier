using Robust.Shared.Network;

namespace Content.Shared._LuaM.RpPanel;

[RegisterComponent]
public sealed partial class RpPanelOwnerComponent : Component
{
    public static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan ConsentAnswerTime = TimeSpan.FromSeconds(30);

    public EntityUid? Target;

    public TimeSpan LastInteraction;

    public RpSpotAction? SpotAction;

    public RpErpMood? LastMood;

    public TimeSpan LastErp;

    public readonly List<string> Recent = new();

    public readonly Dictionary<EntityUid, NetUserId> Consents = new();

    public readonly Dictionary<EntityUid, TimeSpan> Refusals = new();
}

public sealed record RpSpotAction(EntityUid Spot, string Interaction, bool Private, int Dominance, RpErpMood Mood, TimeSpan Until);
