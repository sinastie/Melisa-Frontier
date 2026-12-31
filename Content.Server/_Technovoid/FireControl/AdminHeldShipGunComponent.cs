namespace Content.Server._Technovoid.FireControl;

[RegisterComponent, Access(typeof(AdminShipGunSystem))]
public sealed partial class AdminHeldShipGunComponent : Component
{
    [DataField]
    public bool AutoShoot;

    [DataField]
    public bool RequiresGrid;
}
