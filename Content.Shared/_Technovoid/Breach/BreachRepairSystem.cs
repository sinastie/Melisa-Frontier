using Content.Shared._Mono.ShipRepair;

namespace Content.Shared._Technovoid.Breach;

public sealed partial class BreachRepairSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<TechnovoidBreachComponent, ShipRepairReinstateQueryEvent>(OnReinstate);
    }

    private void OnReinstate(Entity<TechnovoidBreachComponent> ent, ref ShipRepairReinstateQueryEvent args)
    {
        if (!ent.Comp.Open)
            return;

        args.Handled = true;
        args.Repairable = true;
    }
}
