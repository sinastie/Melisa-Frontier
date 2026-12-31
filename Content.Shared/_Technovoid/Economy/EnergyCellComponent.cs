namespace Content.Shared._Technovoid.Economy;

[RegisterComponent]
[Access(typeof(EnergyCellSystem))]
public sealed partial class EnergyCellComponent : Component
{
    [DataField]
    public bool DragOnly;
}
