using Robust.Shared.Audio;

namespace Content.Server._Technovoid.Economy;

[RegisterComponent]
public sealed partial class ChargeClampComponent : Component
{
    [DataField]
    public float Efficiency = 0.4f;

    [DataField]
    public float DrainPerStep = 400000f;

    [DataField]
    public TimeSpan StepTime = TimeSpan.FromSeconds(2);

    [DataField]
    public float ShockChance = 0.04f;

    [DataField]
    public int ShockDamage = 8;

    [DataField]
    public SoundSpecifier Sound = new SoundCollectionSpecifier("sparks");

    [ViewVariables]
    public float Remainder;
}
