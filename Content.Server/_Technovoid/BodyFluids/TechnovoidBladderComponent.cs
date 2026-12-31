namespace Content.Server._Technovoid.BodyFluids;

[RegisterComponent]
public sealed partial class TechnovoidBladderComponent : Component
{
    public const float Capacity = 100f;
    public const float Urge = 70f;
    public const float Least = 10f;

    [DataField]
    public float Fill;

    [DataField]
    public float FillPerSecond = 0.035f;

    [DataField]
    public float Volume = 30f;

    [DataField]
    public TimeSpan Duration = TimeSpan.FromSeconds(4);
}
