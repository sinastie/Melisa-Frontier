namespace Content.Server._Technovoid.Lighting;

[RegisterComponent, UnsavedComponent, AutoGenerateComponentPause]
public sealed partial class UnstableLightComponent : Component
{
    [ViewVariables]
    public UnstableLightStage Stage = UnstableLightStage.Lit;

    [ViewVariables(VVAccess.ReadWrite), AutoPausedField]
    public TimeSpan NextStage;

    [ViewVariables]
    public bool Fed;
}

public enum UnstableLightStage : byte
{
    Lit,
    Failing,
    Dark,
}
