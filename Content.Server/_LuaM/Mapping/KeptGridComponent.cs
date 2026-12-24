namespace Content.Server._LuaM.Mapping;

[RegisterComponent]
public sealed partial class KeptGridComponent : Component
{
    [DataField]
    public string Key = string.Empty;

    [DataField]
    public EntityUid? Marker;

    [DataField]
    public int Tiles;

    [ViewVariables]
    public TimeSpan? Due;

    [ViewVariables]
    public bool Frozen;
}
