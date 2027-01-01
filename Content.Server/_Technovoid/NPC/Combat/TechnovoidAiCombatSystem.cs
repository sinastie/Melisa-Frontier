using System.Numerics;
using Content.Server.NPC.Components;
using Content.Server.NPC.Systems;
using Content.Shared.Bed.Sleep;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Systems;
using Content.Shared.Stunnable;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.NPC.Combat;

public sealed partial class TechnovoidAiCombatSystem : EntitySystem
{
    [Dependency] private TechnovoidAiSystem _ai = default!;
    [Dependency] private TechnovoidAiNavigationSystem _navigation = default!;
    [Dependency] private TechnovoidAiPerceptionSystem _perception = default!;
    [Dependency] private TechnovoidAiGunSystem _guns = default!;
    [Dependency] private TechnovoidAiArmsSystem _arms = default!;
    [Dependency] private TechnovoidAiCoverSystem _cover = default!;
    [Dependency] private TechnovoidAiMedicSystem _medic = default!;
    [Dependency] private TechnovoidAiRescueSystem _rescue = default!;
    [Dependency] private NPCRetaliationSystem _retaliation = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const float Arrive = 0.5f;
    private const float Close = 1.5f;
    private const float FlankMargin = 0.3f;
    private const int FlankChecks = 24;
    private const float RoamMin = 4f;
    private const float RoamMax = 12f;
    private static readonly TimeSpan AlarmInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan UnfitYield = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan BlockedYield = TimeSpan.FromSeconds(8);
    private static readonly int[] FlankTurns = { 90, -90, 45, -45, 135, -135, 0, 180 };

    private readonly HashSet<Entity<TechnovoidAiCombatComponent>> _pack = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidAiCombatComponent, TechnovoidAiThinkEvent>(OnThink);
        SubscribeLocalEvent<TechnovoidAiCombatComponent, TechnovoidAiReleasedEvent>(OnReleased);
        SubscribeLocalEvent<TechnovoidAiCombatComponent, DamageChangedEvent>(OnDamaged);
    }

    private void OnDamaged(Entity<TechnovoidAiCombatComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || args.Origin is not { } origin || origin == ent.Owner || TerminatingOrDeleted(origin) ||
            !_mobs.IsAlive(ent) || !_mobs.IsAlive(origin) || _factions.IsEntityFriendly(ent.Owner, origin))
            return;

        var from = _transform.GetMapCoordinates(origin);
        if (from.MapId != Transform(ent).MapID)
            return;

        Alarm(ent, origin, from.Position);
        var now = _timing.CurTime;
        if (now < ent.Comp.NextAlarm)
            return;

        ent.Comp.NextAlarm = now + AlarmInterval;
        _pack.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, ent.Comp.PackRange, _pack);
        foreach (var mate in _pack)
        {
            if (mate.Owner == ent.Owner || !_mobs.IsAlive(mate) || !_factions.IsEntityFriendly(mate.Owner, ent.Owner) ||
                _factions.IsEntityFriendly(mate.Owner, origin))
                continue;

            Alarm(mate, origin, from.Position);
            if (TryComp<NPCRetaliationComponent>(mate, out var grudge))
                _retaliation.TryRetaliate((mate, grudge), origin);
        }
    }

    private void Alarm(Entity<TechnovoidAiCombatComponent> ent, EntityUid origin, Vector2 from)
    {
        ent.Comp.HurtBy = origin;
        ent.Comp.HurtFrom = from;
        ent.Comp.HurtUntil = _timing.CurTime + ent.Comp.Alert;
    }

    private void OnReleased(Entity<TechnovoidAiCombatComponent> ent, ref TechnovoidAiReleasedEvent args)
    {
        _guns.Disengage(ent);
        ent.Comp.Phase = TechnovoidAiCombatPhase.Idle;
        ent.Comp.Flank = null;
        ent.Comp.RetreatUntil = TimeSpan.Zero;
    }

    private void OnThink(Entity<TechnovoidAiCombatComponent> ent, ref TechnovoidAiThinkEvent args)
    {
        if (!TryComp<TechnovoidAiComponent>(ent, out var ai) || HasComp<SleepingComponent>(ent) ||
            HasComp<StunnedComponent>(ent) || HasComp<KnockedDownComponent>(ent) || _medic.Busy(ent) || _rescue.Busy(ent))
            return;

        var actor = (ent.Owner, ai);
        if (Transform(ent).GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var gridComp) ||
            _containers.IsEntityInContainer(ent) || !_guns.Armed(ent))
        {
            _ai.Yield(ent, ai, UnfitYield);
            return;
        }

        if (ent.Comp.Phase is not (TechnovoidAiCombatPhase.Chasing or TechnovoidAiCombatPhase.Searching) &&
            _navigation.GetState(ent) == TechnovoidAiNavigationState.Blocked)
            _navigation.Stop(ent);

        var grid = new Entity<MapGridComponent>(gridUid, gridComp);
        if (_perception.FindVisibleHostile(actor, ent.Comp.SightRange, ent.Comp.Target) is { } target)
        {
            if (Transform(target).GridUid != gridUid)
            {
                _ai.Yield(ent, ai, UnfitYield);
                return;
            }

            if (!ai.Controlled)
            {
                if (!CanShoot(ent, target))
                    return;
                _ai.TakeControl(ent, ai);
            }

            ai.Sprint = true;
            Fight(ent, actor, grid, target);
            return;
        }

        if (!ai.Controlled || _timing.CurTime < ent.Comp.RetreatUntil || _arms.Reloading(ent) != null)
            return;

        if (Recall(ent, grid))
        {
            ai.Sprint = true;
            _guns.Disengage(ent);
            ent.Comp.Flank = null;
            ent.Comp.Phase = TechnovoidAiCombatPhase.Searching;
            if (!Move(ent, grid, ent.Comp.LastSeen, Arrive))
                _ai.Yield(ent, ai, BlockedYield);
            return;
        }

        if (ent.Comp.Phase != TechnovoidAiCombatPhase.Idle)
            Calm(ent);
        ai.Sprint = false;
        Roam(ent, actor, grid);
    }

    private bool CanShoot(EntityUid uid, EntityUid target)
    {
        var from = _transform.GetMapCoordinates(uid);
        var to = _transform.GetMapCoordinates(target);
        return Vector2.Distance(from.Position, to.Position) <= _guns.Range(uid) && _guns.Open(uid, from, target);
    }

    private void Fight(Entity<TechnovoidAiCombatComponent> ent, Entity<TechnovoidAiComponent> actor, Entity<MapGridComponent> grid, EntityUid target)
    {
        var now = _timing.CurTime;
        var here = _navigation.LocalPosition(grid, ent);
        var position = _navigation.LocalPosition(grid, target);
        var distance = Vector2.Distance(here, position);
        ent.Comp.Target = target;
        ent.Comp.LastSeen = position;
        ent.Comp.LastSeenGrid = grid;
        ent.Comp.RememberUntil = now + ent.Comp.Memory;

        var engaged = _guns.Engage(ent, target, distance);
        if (Retreat(ent, actor, grid, target))
            return;

        if (_arms.Reloading(ent) != null)
        {
            Hold(ent, actor, grid, position, distance);
            return;
        }

        if (!engaged)
        {
            Chase(ent, actor, grid, position);
            return;
        }

        if (_guns.Blocked(ent))
        {
            Flank(ent, actor, grid, target, here, position);
            return;
        }

        Hold(ent, actor, grid, position, distance);
    }

    private void Hold(Entity<TechnovoidAiCombatComponent> ent, Entity<TechnovoidAiComponent> actor, Entity<MapGridComponent> grid,
        Vector2 position, float distance)
    {
        ent.Comp.Flank = null;
        ent.Comp.Phase = TechnovoidAiCombatPhase.Attacking;
        if (distance < _guns.Near(ent) && _cover.FindStepAway(actor, grid, position) is { } back)
            Move(ent, grid, back, Arrive);
        else
            _navigation.Stop(ent);
    }

    private void Chase(Entity<TechnovoidAiCombatComponent> ent, Entity<TechnovoidAiComponent> actor, Entity<MapGridComponent> grid, Vector2 position)
    {
        ent.Comp.Flank = null;
        ent.Comp.Phase = TechnovoidAiCombatPhase.Chasing;
        if (!Move(ent, grid, position, Close))
            _ai.Yield(ent, actor.Comp, BlockedYield);
    }

    private bool Retreat(Entity<TechnovoidAiCombatComponent> ent, Entity<TechnovoidAiComponent> actor, Entity<MapGridComponent> grid, EntityUid enemy)
    {
        var now = _timing.CurTime;
        if (now < ent.Comp.RetreatUntil)
        {
            if (_navigation.GetState(ent) == TechnovoidAiNavigationState.Moving)
                return true;

            ent.Comp.RetreatUntil = TimeSpan.Zero;
            return false;
        }

        var until = now + ent.Comp.RetreatTime;
        if (now >= ent.Comp.NextRetreat && Wounded(ent))
        {
            ent.Comp.NextRetreat = now + ent.Comp.RetreatCooldown;
        }
        else if (_arms.Reloading(ent) is { } loaded && now >= ent.Comp.Ducked)
        {
            ent.Comp.Ducked = loaded;
            until = loaded;
        }
        else
        {
            return false;
        }

        if (_cover.FindCover(actor, grid, enemy) is not { } spot || !Move(ent, grid, spot, Arrive))
            return false;

        ent.Comp.Flank = null;
        ent.Comp.Phase = TechnovoidAiCombatPhase.Retreating;
        ent.Comp.RetreatUntil = until;
        ent.Comp.RememberUntil = ent.Comp.RetreatUntil + ent.Comp.Memory;
        return true;
    }

    private bool Wounded(Entity<TechnovoidAiCombatComponent> ent)
    {
        return TryComp<DamageableComponent>(ent, out var damage) &&
            _thresholds.TryGetIncapPercentage(ent, damage.TotalDamage, out var share) &&
            share.Value.Float() >= ent.Comp.RetreatDamage;
    }

    private bool Recall(Entity<TechnovoidAiCombatComponent> ent, EntityUid grid)
    {
        var now = _timing.CurTime;
        if (now >= ent.Comp.RememberUntil && now < ent.Comp.HurtUntil && ent.Comp.HurtBy is { } shooter)
        {
            ent.Comp.HurtBy = null;
            ent.Comp.Target = shooter;
            ent.Comp.LastSeen = _transform.ToCoordinates(grid, new MapCoordinates(ent.Comp.HurtFrom, Transform(ent).MapID)).Position;
            ent.Comp.LastSeenGrid = grid;
            ent.Comp.RememberUntil = ent.Comp.HurtUntil;
        }

        return now < ent.Comp.RememberUntil && ent.Comp.LastSeenGrid == grid && ent.Comp.Target is { } target &&
            !TerminatingOrDeleted(target) && _mobs.IsAlive(target);
    }

    private void Flank(Entity<TechnovoidAiCombatComponent> ent, Entity<TechnovoidAiComponent> actor, Entity<MapGridComponent> grid,
        EntityUid target, Vector2 here, Vector2 position)
    {
        var now = _timing.CurTime;
        if (ent.Comp.Flank is not { } spot || now >= ent.Comp.FlankUntil || Vector2.DistanceSquared(here, spot) <= Arrive * Arrive)
        {
            if (FindFiringSpot(ent, actor, grid, target, here, position) is not { } found)
            {
                Chase(ent, actor, grid, position);
                return;
            }

            spot = found;
            ent.Comp.Flank = spot;
            ent.Comp.FlankUntil = now + ent.Comp.FlankHold;
        }

        ent.Comp.Phase = TechnovoidAiCombatPhase.Chasing;
        if (!Move(ent, grid, spot, Arrive))
            ent.Comp.Flank = null;
    }

    private Vector2? FindFiringSpot(Entity<TechnovoidAiCombatComponent> ent, Entity<TechnovoidAiComponent> actor, Entity<MapGridComponent> grid,
        EntityUid target, Vector2 here, Vector2 position)
    {
        var range = _guns.Range(ent);
        var toward = position - here;
        var heading = toward.LengthSquared() > 0.01f ? toward.ToAngle() : Angle.Zero;
        var side = ent.Owner.Id % 2 == 0 ? 1 : -1;
        var checks = 0;
        foreach (var turn in FlankTurns)
        {
            var direction = (heading + Angle.FromDegrees(turn * side)).ToVec();
            for (var step = 1; step <= ent.Comp.FlankRange; step++)
            {
                if (_navigation.GetFreeSpot(actor, grid, grid.Comp, here + direction * step) is not { } spot)
                    break;

                if (Vector2.DistanceSquared(spot, here) < Arrive * Arrive || Vector2.DistanceSquared(spot, position) > range * range)
                    continue;

                if (++checks > FlankChecks)
                    return null;

                if (_guns.Open(ent, _transform.ToMapCoordinates(new EntityCoordinates(grid, spot)), target, FlankMargin))
                    return spot;
            }
        }

        return null;
    }

    private bool Move(EntityUid uid, EntityUid grid, Vector2 position, float reach)
    {
        if (_navigation.GetState(uid) == TechnovoidAiNavigationState.Blocked)
        {
            _navigation.Stop(uid);
            return false;
        }

        _navigation.SetGoal(uid, grid, position, reach);
        return true;
    }

    private void Calm(Entity<TechnovoidAiCombatComponent> ent)
    {
        _navigation.Stop(ent);
        _guns.Disengage(ent);
        ent.Comp.Phase = TechnovoidAiCombatPhase.Idle;
        ent.Comp.Target = null;
        ent.Comp.LastSeenGrid = null;
        ent.Comp.Flank = null;
    }

    private void Roam(Entity<TechnovoidAiCombatComponent> ent, Entity<TechnovoidAiComponent> actor, Entity<MapGridComponent> grid)
    {
        var now = _timing.CurTime;
        if (now < ent.Comp.NextRoam || _navigation.GetState(ent) == TechnovoidAiNavigationState.Moving)
            return;

        ent.Comp.NextRoam = now + TimeSpan.FromSeconds(_random.NextFloat(RoamMin, RoamMax));
        var point = _navigation.LocalPosition(grid, ent) + _random.NextVector2(ent.Comp.RoamRange);
        if (_navigation.GetFreeSpot(actor, grid, grid.Comp, point) is { } spot &&
            _examine.InRangeUnOccluded(_transform.GetMapCoordinates(ent), _transform.ToMapCoordinates(new EntityCoordinates(grid, spot)),
                ent.Comp.RoamRange + Close, null))
            _navigation.SetGoal(ent, grid, spot, Arrive);
    }
}
