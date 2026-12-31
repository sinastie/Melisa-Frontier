namespace Content.Server._Technovoid.Interference;

[RegisterComponent, UnsavedComponent, AutoGenerateComponentPause]
public sealed partial class InterferenceTargetComponent : Component
{
    [ViewVariables]
    public bool Covered;

    [ViewVariables]
    public float DrainPerSecond;

    [ViewVariables(VVAccess.ReadWrite), AutoPausedField]
    public TimeSpan NextAllowed;
}
