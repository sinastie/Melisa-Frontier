using Content.Shared._Mono.ShipRepair;

namespace Content.Shared._LuaM.Breach;

public sealed partial class BreachRepairSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<LuaMBreachComponent, ShipRepairReinstateQueryEvent>(OnReinstate);
    }

    private void OnReinstate(Entity<LuaMBreachComponent> ent, ref ShipRepairReinstateQueryEvent args)
    {
        if (!ent.Comp.Open)
            return;

        args.Handled = true;
        args.Repairable = true;
    }
}
