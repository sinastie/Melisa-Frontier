namespace Content.Server._LuaM.Lighting;

[RegisterComponent]
public sealed partial class UnstableLampComponent : Component
{
    [DataField]
    public bool Alive;
}
