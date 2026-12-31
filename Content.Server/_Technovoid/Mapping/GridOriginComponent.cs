namespace Content.Server._Technovoid.Mapping;

[RegisterComponent, UnsavedComponent]
public sealed partial class GridOriginComponent : Component
{
    [ViewVariables]
    public string Key = string.Empty;
}
