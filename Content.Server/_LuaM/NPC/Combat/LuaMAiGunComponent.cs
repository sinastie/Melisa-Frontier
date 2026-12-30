namespace Content.Server._LuaM.NPC.Combat;

[RegisterComponent, Access(typeof(LuaMAiGunSystem))]
public sealed partial class LuaMAiGunComponent : Component
{
    [DataField]
    public float Range = 10f;

    [DataField]
    public float Near = 3f;

    [DataField]
    public TimeSpan Reaction = TimeSpan.FromSeconds(0.6);

    [DataField]
    public TimeSpan Glance = TimeSpan.FromSeconds(0.25);

    [DataField]
    public float Spread = 2f;

    [DataField]
    public float MissChance = 0.1f;

    [DataField]
    public float MissMin = 4f;

    [DataField]
    public float MissMax = 9f;

    [ViewVariables]
    public EntityUid? Target;

    [ViewVariables]
    public bool Clear;

    [ViewVariables]
    public TimeSpan ReadyAt;

    [ViewVariables]
    public TimeSpan NextGlance;
}
