namespace Content.Server._LuaM.FireControl;

[RegisterComponent, Access(typeof(AdminShipGunSystem))]
public sealed partial class AdminHeldShipGunComponent : Component
{
    [DataField]
    public bool AutoShoot;

    [DataField]
    public bool RequiresGrid;
}
