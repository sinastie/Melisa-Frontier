using Content.Shared.ActionBlocker;
using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.Movement.Systems;

namespace Content.Shared._Technovoid.Crit;

public sealed partial class CritStruggleSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private BlindableSystem _blindable = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidCritComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<TechnovoidCritComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<TechnovoidCritComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<TechnovoidCritComponent, RefreshMovementSpeedModifiersEvent>(OnSpeed);
        SubscribeLocalEvent<TechnovoidCritComponent, CanSeeAttemptEvent>(OnSee);
    }

    public void SetFainted(Entity<TechnovoidCritComponent> ent, bool fainted)
    {
        ent.Comp.Fainted = fainted;
        Dirty(ent);
        Refresh(ent);
    }

    private void Refresh(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid))
            return;

        _blocker.UpdateCanMove(uid);
        _blindable.UpdateIsBlind(uid);
        _speed.RefreshMovementSpeedModifiers(uid);
    }

    private void OnStartup(Entity<TechnovoidCritComponent> ent, ref ComponentStartup args)
    {
        Refresh(ent);
    }

    private void OnShutdown(Entity<TechnovoidCritComponent> ent, ref ComponentShutdown args)
    {
        Refresh(ent);
    }

    private void OnState(Entity<TechnovoidCritComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Refresh(ent);
    }

    private void OnSpeed(Entity<TechnovoidCritComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.ModifySpeed(ent.Comp.CrawlSpeed, ent.Comp.CrawlSpeed);
    }

    private void OnSee(Entity<TechnovoidCritComponent> ent, ref CanSeeAttemptEvent args)
    {
        if (ent.Comp.Fainted && ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }
}
