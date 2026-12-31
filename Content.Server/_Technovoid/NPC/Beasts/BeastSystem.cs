using System.Numerics;
using Content.Server._Technovoid.NPC.Combat;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle.Components;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Gravity;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.NPC;
using Content.Shared.NPC.Systems;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Zombies;
using Robust.Shared.Containers;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.NPC.Beasts;

public sealed partial class BeastSystem : EntitySystem
{
    [Dependency] private TechnovoidAiSystem _ai = default!;
    [Dependency] private TechnovoidAiNavigationSystem _navigation = default!;
    [Dependency] private TechnovoidAiPerceptionSystem _perception = default!;
    [Dependency] private TechnovoidAiCoverSystem _cover = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private SharedMeleeWeaponSystem _melee = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const float Arrive = 0.5f;
    private const float Reach = 1.15f;
    private const float Sniffing = 4f;
    private const int SniffCount = 2;
    private const float MissChance = 0.25f;
    private static readonly TimeSpan CalmDecision = TimeSpan.FromSeconds(0.9);
    private static readonly TimeSpan HuntDecision = TimeSpan.FromSeconds(0.35);
    private static readonly TimeSpan CallInterval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan FleeCooldown = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan UnfitYield = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan BlockedYield = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan Smarting = TimeSpan.FromSeconds(3);

    private readonly Dictionary<string, BeastMindPrototype?> _minds = new();
    private readonly List<Entity<BeastComponent>> _hunting = new();
    private readonly HashSet<Entity<BeastComponent>> _mates = new();

    public override void Initialize()
    {
        base.Initialize();
        UpdatesBefore.Add(typeof(TechnovoidAiNavigationSystem));
        SubscribeLocalEvent<ActiveNPCComponent, ComponentInit>(OnAwake);
        SubscribeLocalEvent<BeastComponent, TechnovoidAiThinkEvent>(OnThink);
        SubscribeLocalEvent<BeastComponent, TechnovoidAiReleasedEvent>(OnReleased);
        SubscribeLocalEvent<BeastComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<BeastComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<BeastMindPrototype>() || args.WasModified<EntityPrototype>())
            _minds.Clear();
    }

    private void OnAwake(Entity<ActiveNPCComponent> ent, ref ComponentInit args)
    {
        if (HasComp<BeastComponent>(ent)
            || HasComp<ZombieComponent>(ent)
            || !HasComp<MeleeWeaponComponent>(ent)
            || !HasComp<CombatModeComponent>(ent)
            || !TryComp<HTNComponent>(ent, out var htn)
            || MetaData(ent).EntityPrototype is not { } prototype
            || FindMind(prototype.ID, htn.RootTask.Task) is not { } mind)
            return;

        var ai = EnsureComp<TechnovoidAiComponent>(ent);
        ai.Wild = true;
        ai.DecisionInterval = CalmDecision;
        ai.CanOpenDoors = htn.Blackboard.TryGetValue<bool>(NPCBlackboard.NavInteract, out var interact, EntityManager) && interact;
        _htn.SetHTNEnabled((ent, htn), true);
        var beast = EnsureComp<BeastComponent>(ent);
        beast.Mind = mind;
        beast.Side = _random.Prob(0.5f) ? 1f : -1f;
    }

    private BeastMindPrototype? FindMind(string id, string task)
    {
        if (_minds.TryGetValue(id, out var known))
            return known;

        var kinds = new HashSet<string> { id };
        foreach (var (parent, _) in _prototypes.EnumerateAllParents<EntityPrototype>(id))
        {
            kinds.Add(parent);
        }

        BeastMindPrototype? found = null;
        foreach (var mind in _prototypes.EnumeratePrototypes<BeastMindPrototype>())
        {
            if (found != null && found.Priority >= mind.Priority || !mind.Tasks.Contains(task))
                continue;

            if (mind.Kinds.Count == 0 || mind.Kinds.Exists(kind => kinds.Contains(kind)))
                found = mind;
        }

        if (found is { Enabled: false })
            found = null;

        _minds[id] = found;
        return found;
    }

    private void OnShutdown(Entity<BeastComponent> ent, ref ComponentShutdown args)
    {
        Forget(ent);
    }

    private void OnReleased(Entity<BeastComponent> ent, ref TechnovoidAiReleasedEvent args)
    {
        Forget(ent);
        if (TryComp<TechnovoidAiComponent>(ent, out var ai))
            ai.DecisionInterval = CalmDecision;
        if (!TerminatingOrDeleted(ent))
            _combat.SetInCombatMode(ent, false);
    }

    private void Forget(Entity<BeastComponent> ent)
    {
        ent.Comp.Phase = BeastPhase.Calm;
        _hunting.RemoveAll(other => other.Owner == ent.Owner);
    }

    private void OnDamaged(Entity<BeastComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || args.Origin is not { } origin || origin == ent.Owner || TerminatingOrDeleted(origin)
            || !_mobs.IsAlive(ent) || !_mobs.IsAlive(origin) || _factions.IsEntityFriendly(ent.Owner, origin)
            || Transform(origin).MapID != Transform(ent).MapID)
            return;

        ent.Comp.HurtAt = _timing.CurTime;
        Rouse(ent, origin);
        Call(ent, origin);
    }

    private void Call(Entity<BeastComponent> ent, EntityUid prey)
    {
        var now = _timing.CurTime;
        if (now < ent.Comp.NextCall)
            return;

        ent.Comp.NextCall = now + CallInterval;
        _mates.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, ent.Comp.Mind.Pack, _mates);
        foreach (var mate in _mates)
        {
            if (mate.Owner != ent.Owner && mate.Comp.Mind == ent.Comp.Mind && _mobs.IsAlive(mate)
                && _factions.IsEntityFriendly(mate.Owner, ent.Owner) && !_factions.IsEntityFriendly(mate.Owner, prey))
                Rouse(mate, prey);
        }
    }

    private void Rouse(Entity<BeastComponent> ent, EntityUid prey)
    {
        var now = _timing.CurTime;
        if (Transform(ent).GridUid is not { } grid || ent.Comp.Prey != prey && now < ent.Comp.RememberUntil)
            return;

        ent.Comp.Prey = prey;
        ent.Comp.LastSeen = _navigation.LocalPosition(grid, prey);
        ent.Comp.LastSeenGrid = grid;
        ent.Comp.RememberUntil = now + ent.Comp.Mind.Memory;
        ent.Comp.Sniffs = 0;
    }

    private void OnThink(Entity<BeastComponent> ent, ref TechnovoidAiThinkEvent args)
    {
        if (!TryComp<TechnovoidAiComponent>(ent, out var ai) || HasComp<SleepingComponent>(ent)
            || HasComp<StunnedComponent>(ent) || HasComp<KnockedDownComponent>(ent))
            return;

        var now = _timing.CurTime;
        if (!ai.Controlled && now < ai.YieldUntil)
            return;

        if (Transform(ent).GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var gridComp) || !IsFree(ent))
        {
            _ai.Yield(ent, ai, UnfitYield);
            return;
        }

        var actor = (ent.Owner, ai);
        var grid = new Entity<MapGridComponent>(gridUid, gridComp);
        var mind = ent.Comp.Mind;
        if (_perception.FindVisibleHostile(actor, mind.Sight, ent.Comp.Prey, mind.Ruthless) is { } prey)
        {
            if (Transform(prey).GridUid != gridUid)
            {
                _ai.Yield(ent, ai, UnfitYield);
                return;
            }

            ent.Comp.Prey = prey;
            ent.Comp.LastSeen = _navigation.LocalPosition(grid, prey);
            ent.Comp.LastSeenGrid = grid;
            ent.Comp.SeenAt = now;
            ent.Comp.RememberUntil = now + mind.Memory;
            ent.Comp.Sniffs = 0;
            Call(ent, prey);
        }
        else if (now >= ent.Comp.RememberUntil || ent.Comp.LastSeenGrid != gridUid || ent.Comp.Prey is not { } lost
                 || TerminatingOrDeleted(lost) || _mobs.IsDead(lost))
        {
            ent.Comp.Prey = null;
            _ai.Yield(ent, ai, TimeSpan.Zero);
            return;
        }

        if (!ai.Controlled)
        {
            _ai.TakeControl(ent, ai);
            _combat.SetInCombatMode(ent, true);
            ai.DecisionInterval = HuntDecision;
            _hunting.Add(ent);
        }

        if (!Decide(ent, actor, grid))
            _ai.Yield(ent, ai, BlockedYield);
    }

    private bool IsFree(EntityUid uid)
    {
        return !_containers.IsEntityInContainer(uid)
            && (!TryComp<BuckleComponent>(uid, out var buckle) || !buckle.Buckled)
            && (!TryComp<PullableComponent>(uid, out var pull) || !pull.BeingPulled);
    }

    private bool Decide(Entity<BeastComponent> ent, Entity<TechnovoidAiComponent> actor, Entity<MapGridComponent> grid)
    {
        var beast = ent.Comp;
        var now = _timing.CurTime;
        var seen = beast.SeenAt == now;
        var here = _navigation.LocalPosition(grid, ent);
        if (beast.Phase == BeastPhase.Flee)
        {
            var state = _navigation.GetState(ent);
            if (now < beast.PhaseUntil && (state == TechnovoidAiNavigationState.Moving || state == TechnovoidAiNavigationState.Arrived && !seen))
                return true;

            Enter(beast, BeastPhase.Prowl, 0.4f, 1.2f);
        }

        if (seen && TryFlee(ent, actor, grid))
            return true;

        if (!seen)
            return Track(ent, actor, grid, here);

        var distance = Vector2.Distance(here, beast.LastSeen);
        if (beast.Phase is BeastPhase.Calm or BeastPhase.Track)
        {
            if (beast.Mind.Stalks && distance > beast.Mind.Near && now - beast.HurtAt > Smarting && !IsWatching(beast.Prey!.Value, ent))
                Enter(beast, BeastPhase.Stalk, 5f, 9f);
            else
                Enter(beast, BeastPhase.Prowl, 0f, 0.7f);
        }

        if (_navigation.IsClear(grid, here, beast.LastSeen))
            return true;

        if (_navigation.GetState(ent) == TechnovoidAiNavigationState.Blocked)
        {
            _navigation.Stop(ent);
            return false;
        }

        actor.Comp.Sprint = beast.Phase != BeastPhase.Stalk;
        _navigation.SetGoal(ent, grid, _navigation.CellCenter(grid, beast.LastSeen), Reach);
        return true;
    }

    private bool TryFlee(Entity<BeastComponent> ent, Entity<TechnovoidAiComponent> actor, Entity<MapGridComponent> grid)
    {
        var beast = ent.Comp;
        var now = _timing.CurTime;
        if (beast.Mind.FleeAt <= 0f || now < beast.NextFlee || beast.Prey is not { } prey
            || !TryComp<DamageableComponent>(ent, out var damage)
            || !_thresholds.TryGetIncapPercentage(ent, damage.TotalDamage, out var share)
            || share.Value.Float() < beast.Mind.FleeAt)
            return false;

        beast.NextFlee = now + FleeCooldown;
        if (_cover.FindCover(actor, grid, prey) is not { } spot)
            return false;

        beast.Phase = BeastPhase.Flee;
        beast.PhaseUntil = now + beast.Mind.FleeTime;
        beast.RememberUntil = beast.PhaseUntil + beast.Mind.Memory;
        actor.Comp.Sprint = true;
        _navigation.SetGoal(ent, grid, spot, Arrive);
        return true;
    }

    private bool Track(Entity<BeastComponent> ent, Entity<TechnovoidAiComponent> actor, Entity<MapGridComponent> grid, Vector2 here)
    {
        var beast = ent.Comp;
        if (beast.Phase != BeastPhase.Track)
        {
            beast.Phase = BeastPhase.Track;
            _navigation.Stop(ent);
        }

        var state = _navigation.GetState(ent);
        if (state == TechnovoidAiNavigationState.Moving)
            return true;

        if (state == TechnovoidAiNavigationState.Blocked)
        {
            _navigation.Stop(ent);
            return false;
        }

        if (beast.Sniffs == 0 && Vector2.DistanceSquared(here, beast.LastSeen) > 2.6f)
        {
            actor.Comp.Sprint = true;
            _navigation.SetGoal(ent, grid, _navigation.CellCenter(grid, beast.LastSeen), 0.8f);
            return true;
        }

        if (beast.Sniffs++ >= SniffCount)
        {
            beast.RememberUntil = TimeSpan.Zero;
            return true;
        }

        actor.Comp.Sprint = false;
        var point = here + _random.NextVector2(1.5f, Sniffing);
        if (_navigation.GetFreeSpot(actor, grid, grid.Comp, point) is { } spot && _navigation.IsClear(grid, here, spot))
            _navigation.SetGoal(ent, grid, spot, Arrive);
        return true;
    }

    private void Enter(BeastComponent beast, BeastPhase phase, float min, float max)
    {
        beast.Phase = phase;
        beast.PhaseUntil = _timing.CurTime + TimeSpan.FromSeconds(_random.NextFloat(min, max));
    }

    private bool IsWatching(EntityUid prey, EntityUid beast)
    {
        var toward = _transform.GetWorldPosition(beast) - _transform.GetWorldPosition(prey);
        return toward.LengthSquared() > 0.01f
            && Vector2.Dot(_transform.GetWorldRotation(prey).ToWorldVec(), Vector2.Normalize(toward)) > 0.45f;
    }
}
