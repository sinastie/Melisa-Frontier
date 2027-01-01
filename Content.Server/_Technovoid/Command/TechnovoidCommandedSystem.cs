using System.Linq;
using System.Numerics;
using Content.Server._Technovoid.NPC.Combat;
using Content.Server.NPC;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared._Technovoid.Command;
using Content.Shared.Bed.Sleep;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC;
using Content.Shared.NPC.Systems;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Zombies;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.Command;

public sealed partial class TechnovoidCommandedSystem : EntitySystem
{
    [Dependency] private TechnovoidAiSystem _ai = default!;
    [Dependency] private TechnovoidAiNavigationSystem _navigation = default!;
    [Dependency] private TechnovoidAiGunSystem _guns = default!;
    [Dependency] private TechnovoidAiArmsSystem _arms = default!;
    [Dependency] private TechnovoidAiMedicSystem _medic = default!;
    [Dependency] private TechnovoidAiRescueSystem _rescue = default!;
    [Dependency] private NPCSystem _npcs = default!;
    [Dependency] private NPCSteeringSystem _steering = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private SharedMeleeWeaponSystem _melee = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const float Step = 0.1f;
    private const float Arrive = 0.3f;
    private const float Close = 1.5f;
    private const float Touch = 0.7f;
    private const float Lunge = 3.5f;
    private const float Sight = 9f;
    private const float WardSight = 7f;
    private const float Revenge = 14f;
    private const float ShotRange = 7f;
    private const float Loyalty = 2f;
    private const int SightChecks = 6;
    private const int MaxBlocks = 2;
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(0.4);
    private static readonly TimeSpan Retry = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan Grudge = TimeSpan.FromSeconds(6);

    private readonly List<(EntityUid Uid, float Distance)> _candidates = new();
    private float _elapsed;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesBefore.Add(typeof(TechnovoidAiNavigationSystem));
        UpdatesBefore.Add(typeof(NPCSteeringSystem));
        UpdatesBefore.Add(typeof(NPCCombatSystem));
        SubscribeLocalEvent<TechnovoidCommandedComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<TechnovoidCommandedComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<TechnovoidCommandedComponent, MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<TechnovoidCommandedComponent, PlayerAttachedEvent>(OnAttached);
        SubscribeLocalEvent<TechnovoidCommandedComponent, EntityZombifiedEvent>(OnZombified);
        SubscribeLocalEvent<TechnovoidCommandWardComponent, DamageChangedEvent>(OnWardDamaged);
    }

    public bool Commandable(EntityUid uid)
    {
        return HasComp<HTNComponent>(uid) && HasComp<MobStateComponent>(uid) && !TerminatingOrDeleted(uid) && _mobs.IsAlive(uid) &&
            !HasComp<ActorComponent>(uid) && !(TryComp<MindContainerComponent>(uid, out var mind) && mind.HasMind);
    }

    public TechnovoidCommandedComponent? Take(EntityUid uid)
    {
        if (!Commandable(uid))
            return null;

        if (TryComp<TechnovoidCommandedComponent>(uid, out var known))
            return known;

        _npcs.WakeNPC(uid);
        _rescue.Cancel(uid);
        _medic.Stop(uid);
        var commanded = AddComp<TechnovoidCommandedComponent>(uid);
        commanded.Post = Transform(uid).Coordinates;
        commanded.NextThink = _timing.CurTime + Interval * _random.NextDouble();
        if (!TryComp<TechnovoidAiComponent>(uid, out var ai))
        {
            ai = AddComp<TechnovoidAiComponent>(uid);
            ai.Wild = true;
            ai.CanOpenDoors = TryComp<HTNComponent>(uid, out var htn) &&
                htn.Blackboard.TryGetValue<bool>(NPCBlackboard.NavInteract, out var interact, EntityManager) && interact;
            commanded.Borrowed = true;
        }

        _ai.Command(uid, ai);
        return commanded;
    }

    public void Free(EntityUid uid)
    {
        RemComp<TechnovoidCommandedComponent>(uid);
    }

    public void Give(Entity<TechnovoidCommandedComponent> ent, CommandedTask task, bool queue)
    {
        var tasks = ent.Comp.Queue;
        if (queue && tasks.Count > 0 && tasks[^1].Step.Order != CommandOrder.Hold)
        {
            tasks.Add(task);
            return;
        }

        tasks.Clear();
        tasks.Add(task);
        ent.Comp.Foes.Clear();
        ent.Comp.HitBy = null;
        _rescue.Cancel(ent);
        _medic.Stop(ent);
        Drop(ent);
        Renew(ent);
    }

    public void Alert(EntityUid uid)
    {
        EnsureComp<TechnovoidCommandWardComponent>(uid);
    }

    private void OnShutdown(Entity<TechnovoidCommandedComponent> ent, ref ComponentShutdown args)
    {
        Reconcile(ent);
        if (TerminatingOrDeleted(ent))
            return;

        Drop(ent);
        Halt(ent);
        if (!TryComp<TechnovoidAiComponent>(ent, out var ai))
            return;

        if (ent.Comp.Borrowed)
            RemComp(ent, ai);
        else
            _ai.Dismiss(ent, ai);
    }

    private void OnMobState(Entity<TechnovoidCommandedComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
            RemCompDeferred<TechnovoidCommandedComponent>(ent);
    }

    private void OnAttached(Entity<TechnovoidCommandedComponent> ent, ref PlayerAttachedEvent args)
    {
        RemCompDeferred<TechnovoidCommandedComponent>(ent);
    }

    private void OnZombified(Entity<TechnovoidCommandedComponent> ent, ref EntityZombifiedEvent args)
    {
        RemCompDeferred<TechnovoidCommandedComponent>(ent);
    }

    private void OnDamaged(Entity<TechnovoidCommandedComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || args.Origin is not { } origin || !Guilty(ent, origin))
            return;

        ent.Comp.HitBy = origin;
        ent.Comp.HitAt = _timing.CurTime;
        if (ent.Comp.Queue.Count == 0)
            return;

        var step = ent.Comp.Queue[0].Step;
        step.HitBy = origin;
        step.HitAt = _timing.CurTime;
    }

    private void OnWardDamaged(Entity<TechnovoidCommandWardComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || args.Origin is not { } origin || !Guilty(ent, origin, HasComp<ActorComponent>(origin)))
            return;

        ent.Comp.HitBy = origin;
        ent.Comp.HitAt = _timing.CurTime;
    }

    private bool Guilty(EntityUid victim, EntityUid origin, bool strict = false)
    {
        return origin != victim && !TerminatingOrDeleted(origin) && _mobs.IsAlive(origin) && !HasComp<TechnovoidCommanderComponent>(origin) &&
            (strict || !_factions.IsEntityFriendly(victim, origin) || _factions.GetHostiles(origin).Contains(victim));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _elapsed += frameTime;
        if (_elapsed < Step)
            return;
        _elapsed %= Step;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<TechnovoidCommandedComponent, TechnovoidAiComponent>();
        while (query.MoveNext(out var uid, out var commanded, out var ai))
        {
            var ent = new Entity<TechnovoidCommandedComponent>(uid, commanded);
            if (!Able(uid))
            {
                Drop(ent);
                continue;
            }

            if (_medic.Busy(uid))
                continue;

            Strike(ent, ai);
            if (now < commanded.NextThink)
                continue;

            commanded.NextThink = now + Interval;
            Think(ent, ai);
        }
    }

    private bool Able(EntityUid uid)
    {
        return HasComp<ActiveNPCComponent>(uid) && !HasComp<ActorComponent>(uid) && _mobs.IsAlive(uid) && !HasComp<SleepingComponent>(uid) &&
            !HasComp<StunnedComponent>(uid) && !HasComp<KnockedDownComponent>(uid) && !_containers.IsEntityInContainer(uid);
    }

    private void Think(Entity<TechnovoidCommandedComponent> ent, TechnovoidAiComponent ai)
    {
        var task = ent.Comp.Queue.FirstOrDefault();
        var order = task?.Step.Order;
        if (task?.Step.Target is { } wanted && !(order == CommandOrder.Attack ? Standing(ent, wanted) : Present(ent, wanted)) ||
            order == CommandOrder.Versus && Rival(ent) == null)
        {
            Finish(ent);
            return;
        }

        if (Pick(ent, task, order) is { } foe)
        {
            Fight(ent, ai, foe, order == CommandOrder.Hold);
            return;
        }

        Drop(ent);
        Walk(ent, ai, task);
    }

    private EntityUid? Pick(Entity<TechnovoidCommandedComponent> ent, CommandedTask? task, CommandOrder? order)
    {
        if (order == CommandOrder.Attack)
            return task?.Step.Target;

        if (order == CommandOrder.Versus)
            return Rival(ent);

        if (order == CommandOrder.Go)
            return null;

        var fire = ent.Comp.Fire;
        EntityUid? foe = null;
        if (order == CommandOrder.Guard && task != null)
        {
            var ward = task.Step.Target;
            var at = ward is { } guarded ? _transform.GetMapCoordinates(guarded) : _transform.ToMapCoordinates(task.Step.Points[0]);
            if (fire == CommandFire.Free)
                foe = Spot(ent, at, WardSight, ward);
            if (foe == null && fire != CommandFire.None && ward is { } beaten && TryComp<TechnovoidCommandWardComponent>(beaten, out var record))
                foe = Avenge(ent, record.HitBy, record.HitAt);
        }
        else if (order == CommandOrder.Storm || fire == CommandFire.Free && order != CommandOrder.Follow)
        {
            foe = Spot(ent, _transform.GetMapCoordinates(ent), Sight, null);
        }

        if (foe != null || fire == CommandFire.None)
            return foe;

        return Avenge(ent, ent.Comp.HitBy, ent.Comp.HitAt) ?? (task == null ? null : Avenge(ent, task.Step.HitBy, task.Step.HitAt));
    }

    private EntityUid? Avenge(EntityUid uid, EntityUid? offender, TimeSpan at)
    {
        return offender is { } foe && foe != uid && _timing.CurTime < at + Grudge && Standing(uid, foe) && Distance(uid, foe) <= Revenge
            ? foe
            : null;
    }

    private EntityUid? Rival(Entity<TechnovoidCommandedComponent> ent)
    {
        EntityUid? nearest = null;
        var closest = float.MaxValue;
        foreach (var foe in ent.Comp.Foes)
        {
            if (!Standing(ent, foe))
                continue;

            var distance = Distance(ent, foe) - (foe == ent.Comp.Foe ? Loyalty : 0f);
            if (distance >= closest)
                continue;

            closest = distance;
            nearest = foe;
        }

        return nearest;
    }

    private EntityUid? Spot(Entity<TechnovoidCommandedComponent> ent, MapCoordinates at, float range, EntityUid? ward)
    {
        var from = _transform.GetMapCoordinates(ent);
        if (from.MapId != at.MapId)
            return null;

        var reach = Vector2.Distance(from.Position, at.Position) + range;
        if (reach > Revenge + range)
            return null;

        var peaceful = ward is { } guarded && HasComp<ActorComponent>(guarded);
        _candidates.Clear();
        foreach (var target in _factions.GetNearbyHostiles(ent.Owner, reach))
        {
            if (target == ent.Owner || target == ward || TerminatingOrDeleted(target) || !_mobs.IsAlive(target) ||
                HasComp<TechnovoidCommanderComponent>(target) || peaceful && HasComp<ActorComponent>(target) ||
                _containers.IsEntityInContainer(target))
                continue;

            var position = _transform.GetMapCoordinates(target);
            if (position.MapId != at.MapId || Vector2.Distance(position.Position, at.Position) > range)
                continue;

            _candidates.Add((target, Vector2.Distance(position.Position, from.Position) - (target == ent.Comp.Foe ? Loyalty : 0f)));
        }

        _candidates.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
        for (var i = 0; i < Math.Min(_candidates.Count, SightChecks); i++)
        {
            if (_examine.InRangeUnOccluded(ent.Owner, _candidates[i].Uid, reach))
                return _candidates[i].Uid;
        }

        return null;
    }

    private bool Standing(EntityUid uid, EntityUid target)
    {
        return Present(uid, target) && _mobs.IsAlive(target);
    }

    private bool Present(EntityUid uid, EntityUid target)
    {
        return !TerminatingOrDeleted(target) && !_mobs.IsDead(target) && Transform(target).MapID == Transform(uid).MapID;
    }

    private float Distance(EntityUid uid, EntityUid target)
    {
        return Vector2.Distance(_transform.GetWorldPosition(uid), _transform.GetWorldPosition(target));
    }

    private void Fight(Entity<TechnovoidCommandedComponent> ent, TechnovoidAiComponent ai, EntityUid foe, bool stand)
    {
        var uid = ent.Owner;
        if (ent.Comp.Foe != foe)
            Reconcile(ent);

        ent.Comp.Foe = foe;
        ent.Comp.Stand = stand;
        ent.Comp.Melee = false;
        Resent(ent, uid, foe);
        if (HasComp<HTNComponent>(foe) && !HasComp<TechnovoidCommandedComponent>(foe) && _factions.IsEntityFriendly(foe, uid))
            Resent(ent, foe, uid);

        var distance = Distance(uid, foe);
        var steady = false;
        var reach = Close;
        if (_guns.Armed(uid))
        {
            RemComp<NPCRangedCombatComponent>(uid);
            steady = _guns.Engage(uid, foe, distance) && !_guns.Blocked(uid) || _arms.Reloading(uid) != null;
        }
        else if (Shoots(uid))
        {
            var ranged = EnsureComp<NPCRangedCombatComponent>(uid);
            if (ranged.Target != foe)
            {
                ranged.Target = foe;
                ranged.TargetInLOS = false;
            }

            ranged.Status = CombatStatus.Normal;
            steady = distance <= ShotRange && ranged.TargetInLOS;
        }
        else
        {
            _guns.Disengage(uid);
            RemComp<NPCRangedCombatComponent>(uid);
            ent.Comp.Melee = true;
            reach = Touch;
            if (HasComp<CombatModeComponent>(uid))
                _combat.SetInCombatMode(uid, true);
            if (!stand && Leads(uid, foe, distance))
                return;
        }

        if (stand || steady)
            Halt(ent);
        else
            Move(ent, ai, new EntityCoordinates(foe, Vector2.Zero), reach);
    }

    private bool Shoots(EntityUid uid)
    {
        return _gun.TryGetGun(uid, out var gun, out _) && (_guns.Rounds(gun) > 0 || _guns.Recharges(gun));
    }

    private bool Leads(EntityUid uid, EntityUid foe, float distance)
    {
        return distance <= Lunge && Transform(uid).GridUid is { } grid && Transform(foe).GridUid == grid && TryComp<MapGridComponent>(grid, out var comp) &&
            _navigation.IsClear((grid, comp), _navigation.LocalPosition(grid, uid), _navigation.LocalPosition(grid, foe));
    }

    private void Strike(Entity<TechnovoidCommandedComponent> ent, TechnovoidAiComponent ai)
    {
        if (!ent.Comp.Melee || ent.Comp.Foe is not { } foe || !Standing(ent, foe))
            return;

        var uid = ent.Owner;
        var distance = Distance(uid, foe);
        if (!ent.Comp.Stand && Leads(uid, foe, distance) && Transform(uid).GridUid is { } grid)
        {
            var toward = _navigation.LocalPosition(grid, foe) - _navigation.LocalPosition(grid, uid);
            Unsteer(ent);
            ai.Sprint = ent.Comp.Pace == CommandPace.Run;
            _navigation.Lead(uid, grid, distance <= Touch ? Vector2.Zero : Vector2.Normalize(toward));
        }

        if (_melee.TryGetWeapon(uid, out var weaponUid, out var weapon) && distance <= weapon.Range && weapon.NextAttack <= _timing.CurTime)
            _melee.AttemptLightAttack(uid, weaponUid, weapon, foe);
    }

    private void Walk(Entity<TechnovoidCommandedComponent> ent, TechnovoidAiComponent ai, CommandedTask? task)
    {
        if (task == null)
        {
            Return(ent, ai);
            return;
        }

        switch (task.Step.Order)
        {
            case CommandOrder.Go or CommandOrder.Storm when task.Spot is { } spot:
                if (Reached(ent, ai, spot))
                    Finish(ent);
                break;
            case CommandOrder.Patrol when task.Legs.Count > 0:
                if (!Reached(ent, ai, task.Legs[task.Leg % task.Legs.Count]))
                    break;

                task.Leg = (task.Leg + 1) % task.Legs.Count;
                Renew(ent);
                break;
            case CommandOrder.Guard or CommandOrder.Follow when task.Step.Target is { } target:
                var (beside, reach) = Beside(ent, ai, target, task.Offset);
                Move(ent, ai, beside, reach);
                break;
            case CommandOrder.Guard when task.Spot is { } post:
                Move(ent, ai, post, Arrive);
                break;
            default:
                Halt(ent);
                break;
        }
    }

    private void Return(Entity<TechnovoidCommandedComponent> ent, TechnovoidAiComponent ai)
    {
        if (!ent.Comp.Post.IsValid(EntityManager))
            ent.Comp.Post = Transform(ent).Coordinates;

        if (_transform.InRange(Transform(ent).Coordinates, ent.Comp.Post, 1f))
            Halt(ent);
        else
            Move(ent, ai, ent.Comp.Post, Arrive);
    }

    private bool Reached(Entity<TechnovoidCommandedComponent> ent, TechnovoidAiComponent ai, EntityCoordinates spot)
    {
        if (!spot.IsValid(EntityManager))
            return true;

        return Move(ent, ai, spot, Arrive) switch
        {
            TechnovoidAiNavigationState.Arrived => true,
            TechnovoidAiNavigationState.Blocked => ent.Comp.Blocks >= MaxBlocks || _transform.InRange(Transform(ent).Coordinates, spot, Close),
            _ => false,
        };
    }

    private (EntityCoordinates Spot, float Reach) Beside(EntityUid uid, TechnovoidAiComponent ai, EntityUid target, Vector2 offset)
    {
        if (Transform(target).GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var comp))
            return (new EntityCoordinates(target, offset), Arrive);

        var center = _navigation.LocalPosition(grid, target);
        return _navigation.GetFreeSpot((uid, ai), grid, comp, center + offset) is { } spot && _navigation.IsClear((grid, comp), center, spot)
            ? (new EntityCoordinates(grid, spot), Arrive)
            : (new EntityCoordinates(grid, _navigation.CellCenter((grid, comp), center)), Close);
    }

    private TechnovoidAiNavigationState Move(Entity<TechnovoidCommandedComponent> ent, TechnovoidAiComponent ai, EntityCoordinates to, float reach)
    {
        var uid = ent.Owner;
        var now = _timing.CurTime;
        if (now < ent.Comp.RetryAt)
            return TechnovoidAiNavigationState.Blocked;

        ai.Sprint = ent.Comp.Pace == CommandPace.Run;
        var grid = Transform(uid).GridUid;
        var goal = _transform.GetGrid(to);
        TechnovoidAiNavigationState state;
        if (grid is { } floor && goal == floor)
        {
            Unsteer(ent);
            state = _navigation.GetState(uid);
            if (state != TechnovoidAiNavigationState.Blocked)
            {
                _navigation.SetGoal(uid, floor, _transform.WithEntityId(to, floor).Position, reach);
                return _navigation.GetState(uid);
            }
        }
        else
        {
            _navigation.Stop(uid);
            var steering = _steering.Register(uid, to);
            steering.Range = reach;
            steering.DirectMove = grid == null || goal == null;
            ent.Comp.Steered = true;
            if (steering.Status != SteeringStatus.NoPath)
                return steering.Status == SteeringStatus.InRange ? TechnovoidAiNavigationState.Arrived : TechnovoidAiNavigationState.Moving;
        }

        Halt(ent);
        ent.Comp.Blocks++;
        ent.Comp.RetryAt = now + Retry;
        return TechnovoidAiNavigationState.Blocked;
    }

    private void Halt(Entity<TechnovoidCommandedComponent> ent)
    {
        _navigation.Stop(ent);
        Unsteer(ent);
    }

    private void Unsteer(Entity<TechnovoidCommandedComponent> ent)
    {
        if (!ent.Comp.Steered)
            return;

        ent.Comp.Steered = false;
        _steering.Unregister(ent);
    }

    private void Renew(Entity<TechnovoidCommandedComponent> ent)
    {
        ent.Comp.Blocks = 0;
        ent.Comp.RetryAt = TimeSpan.Zero;
        ent.Comp.NextThink = _timing.CurTime;
        Halt(ent);
    }

    private void Finish(Entity<TechnovoidCommandedComponent> ent)
    {
        ent.Comp.Queue.RemoveAt(0);
        if (ent.Comp.Queue.Count == 0)
        {
            ent.Comp.Post = Transform(ent).Coordinates;
            ent.Comp.Foes.Clear();
        }

        Drop(ent);
        Renew(ent);
    }

    private void Drop(Entity<TechnovoidCommandedComponent> ent)
    {
        if (ent.Comp.Foe == null)
            return;

        ent.Comp.Foe = null;
        ent.Comp.Melee = false;
        _guns.Disengage(ent);
        RemComp<NPCRangedCombatComponent>(ent);
        if (HasComp<CombatModeComponent>(ent))
            _combat.SetInCombatMode(ent, false);
        Reconcile(ent);
        Halt(ent);
    }

    private void Resent(Entity<TechnovoidCommandedComponent> ent, EntityUid from, EntityUid to)
    {
        if (_factions.GetHostiles(from).Contains(to))
            return;

        _factions.AggroEntity(from, to);
        ent.Comp.Grudges.Add((from, to));
    }

    private void Reconcile(Entity<TechnovoidCommandedComponent> ent)
    {
        foreach (var (from, to) in ent.Comp.Grudges)
        {
            if (!TerminatingOrDeleted(from))
                _factions.DeAggroEntity(from, to);
        }

        ent.Comp.Grudges.Clear();
    }
}
