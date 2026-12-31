using Content.Shared.Movement.Systems;

namespace Content.Shared._Technovoid.Medical.Limbs;

public sealed partial class LimbTourniquetSlowSystem : EntitySystem
{
    [Dependency] private MovementSpeedModifierSystem _movement = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<LimbTourniquetSlowComponent, RefreshMovementSpeedModifiersEvent>(OnRefresh);
        SubscribeLocalEvent<LimbTourniquetSlowComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<LimbTourniquetSlowComponent, AfterAutoHandleStateEvent>(OnState);
    }

    public void SetSpeed(EntityUid uid, float speed)
    {
        if (speed >= 1f)
        {
            RemComp<LimbTourniquetSlowComponent>(uid);
            return;
        }

        var slow = EnsureComp<LimbTourniquetSlowComponent>(uid);
        slow.Speed = speed;
        Dirty(uid, slow);
        _movement.RefreshMovementSpeedModifiers(uid);
    }

    private void OnRefresh(Entity<LimbTourniquetSlowComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.ModifySpeed(ent.Comp.Speed);
    }

    private void OnShutdown(Entity<LimbTourniquetSlowComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _movement.RefreshMovementSpeedModifiers(ent);
    }

    private void OnState(Entity<LimbTourniquetSlowComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        _movement.RefreshMovementSpeedModifiers(ent);
    }
}
