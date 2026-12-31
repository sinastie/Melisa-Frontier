namespace Content.Server._Technovoid.Economy;

[RegisterComponent]
public sealed partial class LeftoverChargeComponent : Component
{
    [DataField]
    public float Min = 0.15f;

    [DataField]
    public float Max = 0.75f;
}

[RegisterComponent, UnsavedComponent]
public sealed partial class ClampedChargeComponent : Component
{
    [ViewVariables]
    public float Taken;
}

[RegisterComponent]
public sealed partial class ChargeTraceComponent : Component;
