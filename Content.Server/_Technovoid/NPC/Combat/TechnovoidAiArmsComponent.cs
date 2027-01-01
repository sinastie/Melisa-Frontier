using Robust.Shared.Prototypes;

namespace Content.Server._Technovoid.NPC.Combat;

[RegisterComponent, Access(typeof(TechnovoidAiArmsSystem))]
public sealed partial class TechnovoidAiArmsComponent : Component
{
    [DataField]
    public List<EntProtoId> Guns = new();

    [DataField]
    public EntProtoId? Magazine;

    [DataField]
    public float? Damage;

    [DataField]
    public float Tempo = 2f;

    [DataField]
    public int Burst = 3;

    [DataField]
    public Angle Spread = Angle.FromDegrees(4);

    [DataField]
    public TimeSpan Reload = TimeSpan.FromSeconds(2.5);

    [ViewVariables]
    public EntityUid? Gun;

    [ViewVariables]
    public TimeSpan? ReloadedAt;

    [ViewVariables]
    public TimeSpan NextCheck;
}
