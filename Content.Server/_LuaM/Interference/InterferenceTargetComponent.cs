namespace Content.Server._LuaM.Interference;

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
