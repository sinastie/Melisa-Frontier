using Content.Shared.Movement.Systems;

namespace Content.Shared._Technovoid.Diseases;

public sealed partial class AilmentSpeedSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidAilmentComponent, RefreshMovementSpeedModifiersEvent>(OnRefresh);
    }

    private void OnRefresh(Entity<TechnovoidAilmentComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        args.ModifySpeed(ent.Comp.Speed, ent.Comp.Speed);
    }
}
