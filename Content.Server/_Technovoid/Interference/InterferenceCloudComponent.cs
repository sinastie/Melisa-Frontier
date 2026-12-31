using System.Numerics;

namespace Content.Server._Technovoid.Interference;

[RegisterComponent, UnsavedComponent, AutoGenerateComponentPause]
public sealed partial class InterferenceCloudComponent : Component
{
    [ViewVariables]
    public InterferenceStage Stage = InterferenceStage.Approaching;

    [ViewVariables(VVAccess.ReadWrite), AutoPausedField]
    public TimeSpan NextStage;

    [ViewVariables]
    public EntityUid Ship;

    [ViewVariables]
    public Vector2 Core;

    [ViewVariables]
    public Vector2 Drift;

    [ViewVariables]
    public float Opacity;
}

public enum InterferenceStage : byte
{
    Approaching,
    Clinging,
    Leaving,
}
