namespace Content.Server._Technovoid.Lighting;

[RegisterComponent]
public sealed partial class UnstableLampComponent : Component
{
    [DataField]
    public bool Alive;
}
