using System.Numerics;
using Content.Server.Hands.Systems;
using Content.Shared.Damage;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.NPC.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.NPC.Combat;

public sealed partial class TechnovoidAiRescueSystem : EntitySystem
{
    [Dependency] private TechnovoidAiNavigationSystem _navigation = default!;
    [Dependency] private TechnovoidAiPerceptionSystem _perception = default!;
    [Dependency] private TechnovoidAiCoverSystem _cover = default!;
    [Dependency] private TechnovoidAiMedicSystem _medic = default!;
    [Dependency] private TechnovoidAiArmsSystem _arms = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const float Reach = 1.2f;
    private const float Hold = 1.5f;
    private const float Arrive = 0.5f;
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(0.5);

    private readonly HashSet<Entity<TechnovoidAiMedicComponent>> _mates = new();
    private readonly HashSet<EntityUid> _claimed = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidAiRescueComponent, DamageChangedEvent>(OnDamaged);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<TechnovoidAiRescueComponent, TechnovoidAiComponent, TechnovoidAiMedicComponent>();
        while (query.MoveNext(out var uid, out var rescue, out var ai, out _))
        {
            if (now < rescue.NextCheck)
                continue;

            rescue.NextCheck = now + CheckInterval;
            if (ai.Commanded)
                continue;

            if (rescue.Phase == TechnovoidAiRescuePhase.None)
                Seek((uid, rescue), ai);
            else
                Proceed((uid, rescue), ai);
        }
    }

    public bool Busy(EntityUid uid)
    {
        return TryComp<TechnovoidAiRescueComponent>(uid, out var rescue) && rescue.Phase != TechnovoidAiRescuePhase.None;
    }

    public void Cancel(EntityUid uid)
    {
        if (TryComp<TechnovoidAiRescueComponent>(uid, out var rescue) && rescue.Phase != TechnovoidAiRescuePhase.None)
            End((uid, rescue));
    }

    private void OnDamaged(Entity<TechnovoidAiRescueComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageIncreased && args.Origin is { } origin && origin != ent.Owner && ent.Comp.Phase == TechnovoidAiRescuePhase.Tending)
            End(ent);
    }

    private void Seek(Entity<TechnovoidAiRescueComponent> ent, TechnovoidAiComponent ai)
    {
        var now = _timing.CurTime;
        if (now < ent.Comp.NextRescue || _medic.Busy(ent) || _arms.Reloading(ent) != null || !Fit(ent) ||
            Transform(ent).GridUid is not { } grid)
            return;

        _mates.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, ent.Comp.Range, _mates);
        _mates.RemoveWhere(mate => mate.Owner == ent.Owner || Transform(mate).GridUid != grid || !Needs(mate) ||
            !_factions.IsEntityFriendly(ent.Owner, mate.Owner) || !_medic.CanHelp(ent, mate));
        if (_mates.Count == 0)
            return;

        _claimed.Clear();
        var rescuers = EntityQueryEnumerator<TechnovoidAiRescueComponent>();
        while (rescuers.MoveNext(out var other))
        {
            if (other.Patient is { } taken)
                _claimed.Add(taken);
        }

        EntityUid? nearest = null;
        var closest = float.MaxValue;
        var here = _navigation.LocalPosition(grid, ent);
        foreach (var mate in _mates)
        {
            var distance = Vector2.DistanceSquared(here, _navigation.LocalPosition(grid, mate));
            if (distance >= closest || _claimed.Contains(mate))
                continue;

            closest = distance;
            nearest = mate;
        }

        if (nearest is not { } patient)
            return;

        ent.Comp.Patient = patient;
        ent.Comp.Phase = TechnovoidAiRescuePhase.Approaching;
        ent.Comp.Until = now + ent.Comp.Patience;
        _medic.Halt(ent);
        Approach(ent, ai, grid, patient);
    }

    private void Proceed(Entity<TechnovoidAiRescueComponent> ent, TechnovoidAiComponent ai)
    {
        if (ent.Comp.Patient is not { } patient || _timing.CurTime >= ent.Comp.Until || !Fit(ent) ||
            Transform(ent).GridUid is not { } grid || TerminatingOrDeleted(patient) || Transform(patient).GridUid != grid ||
            !_medic.Busy(ent) && (!Needs(patient) || !_medic.CanHelp(ent, patient)))
        {
            End(ent);
            return;
        }

        switch (ent.Comp.Phase)
        {
            case TechnovoidAiRescuePhase.Approaching:
                Approach(ent, ai, grid, patient);
                break;
            case TechnovoidAiRescuePhase.Dragging:
                if (_timing.CurTime < ent.Comp.DragUntil && Pulls(ent, patient) &&
                    _navigation.GetState(ent) == TechnovoidAiNavigationState.Moving)
                    break;

                Release(ent, patient);
                Tend(ent, patient);
                break;
            case TechnovoidAiRescuePhase.Tending:
                if (!Near(ent, grid, patient, Hold))
                    Approach(ent, ai, grid, patient);
                else
                    Tend(ent, patient);
                break;
        }
    }

    private void Approach(Entity<TechnovoidAiRescueComponent> ent, TechnovoidAiComponent ai, EntityUid grid, EntityUid patient)
    {
        ent.Comp.Phase = TechnovoidAiRescuePhase.Approaching;
        if (Near(ent, grid, patient))
        {
            if (!Drag(ent, ai, grid, patient))
                Tend(ent, patient);
            return;
        }

        if (_navigation.GetState(ent) == TechnovoidAiNavigationState.Blocked)
        {
            End(ent);
            return;
        }

        ai.Sprint = true;
        _navigation.SetGoal(ent, grid, _navigation.LocalPosition(grid, patient), Arrive);
    }

    private bool Drag(Entity<TechnovoidAiRescueComponent> ent, TechnovoidAiComponent ai, EntityUid grid, EntityUid patient)
    {
        if (!_mobs.IsCritical(patient) || !TryComp<MapGridComponent>(grid, out var gridComp) ||
            _perception.FindVisibleHostile((ent, ai), ent.Comp.SightRange, null) is not { } enemy ||
            _cover.FindCover((ent, ai), (grid, gridComp), enemy) is not { } spot)
            return false;

        _navigation.Stop(ent);
        _arms.Lower(ent);
        if (!_hands.TryGetEmptyHand(ent, out _) || !_pulling.TryStartPull(ent, patient))
            return false;

        ent.Comp.Phase = TechnovoidAiRescuePhase.Dragging;
        ent.Comp.DragUntil = _timing.CurTime + ent.Comp.DragTime;
        ai.Sprint = true;
        _navigation.SetGoal(ent, grid, spot, Arrive);
        return true;
    }

    private void Tend(Entity<TechnovoidAiRescueComponent> ent, EntityUid patient)
    {
        ent.Comp.Phase = TechnovoidAiRescuePhase.Tending;
        _navigation.Stop(ent);
        if (!_medic.Busy(ent))
            _medic.Help(ent, patient);
    }

    private void End(Entity<TechnovoidAiRescueComponent> ent)
    {
        if (ent.Comp.Patient is { } patient)
            Release(ent, patient);

        ent.Comp.Patient = null;
        ent.Comp.Phase = TechnovoidAiRescuePhase.None;
        ent.Comp.NextRescue = _timing.CurTime + ent.Comp.Cooldown;
        _navigation.Stop(ent);
        _medic.Stop(ent);
    }

    private void Release(EntityUid uid, EntityUid patient)
    {
        if (Pulls(uid, patient) && TryComp<PullableComponent>(patient, out var pullable))
            _pulling.TryStopPull(patient, pullable);
    }

    private bool Pulls(EntityUid uid, EntityUid patient)
    {
        return TryComp<PullerComponent>(uid, out var puller) && puller.Pulling == patient;
    }

    private bool Near(EntityUid uid, EntityUid grid, EntityUid patient, float reach = Reach)
    {
        return Vector2.DistanceSquared(_navigation.LocalPosition(grid, uid), _navigation.LocalPosition(grid, patient)) <= reach * reach;
    }

    private bool Fit(Entity<TechnovoidAiRescueComponent> ent)
    {
        return _medic.Able(ent) && _medic.Share(ent) < ent.Comp.SelfDamage && !_medic.Threatened(ent, ent.Comp.Danger);
    }

    private bool Needs(EntityUid uid)
    {
        if (_containers.IsEntityInContainer(uid))
            return false;

        return _mobs.IsCritical(uid) || _medic.Able(uid) && !_medic.Busy(uid) && !Busy(uid) && _medic.Hurt(uid) && !_medic.CanHelp(uid, uid);
    }
}
