namespace Content.Server._Technovoid.NPC.Combat;

[RegisterComponent, Access(typeof(TechnovoidAiArmsSystem))]
public sealed partial class TechnovoidServiceWeaponComponent : Component
{
    [ViewVariables]
    public EntityUid Bearer;

    [ViewVariables]
    public float? Modifier;

    [ViewVariables]
    public int Fired;
}
