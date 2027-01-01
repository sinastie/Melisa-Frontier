using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC;
using Content.Shared.Zombies;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.NPC.Combat;

public sealed partial class TechnovoidAiSystem : EntitySystem
{
    [Dependency] private NPCSystem _npcs = default!;
    [Dependency] private NPCSteeringSystem _steering = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private TechnovoidAiNavigationSystem _navigation = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private IGameTiming _timing = default!;

    public const int DecisionBudget = 16;
    private const float Step = 0.05f;

    private readonly List<(EntityUid Uid, TechnovoidAiComponent Ai)> _actors = new();
    private int _cursor;
    private float _elapsed;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesBefore.Add(typeof(NPCSystem));
        UpdatesBefore.Add(typeof(NPCSteeringSystem));
        UpdatesBefore.Add(typeof(NPCCombatSystem));
        SubscribeLocalEvent<TechnovoidAiComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<TechnovoidAiComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<TechnovoidAiComponent, EntityZombifiedEvent>(OnZombified);
    }

    private void OnStartup(Entity<TechnovoidAiComponent> ent, ref ComponentStartup args)
    {
        ent.Comp.NextDecision = _timing.CurTime + ent.Comp.DecisionInterval * Stagger(ent);
        _actors.Add((ent.Owner, ent.Comp));
    }

    private void OnShutdown(Entity<TechnovoidAiComponent> ent, ref ComponentShutdown args)
    {
        _navigation.Stop(ent);
        if (TerminatingOrDeleted(ent))
            return;

        Release(ent, ent.Comp);
        if (TryComp<HTNComponent>(ent, out var htn))
            _htn.SetHTNEnabled((ent, htn), true);
    }

    private void OnZombified(Entity<TechnovoidAiComponent> ent, ref EntityZombifiedEvent args)
    {
        RemComp<TechnovoidAiComponent>(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _elapsed += frameTime;
        if (_elapsed < Step)
            return;
        _elapsed %= Step;

        var now = _timing.CurTime;
        for (var i = _actors.Count - 1; i >= 0; i--)
        {
            var (uid, ai) = _actors[i];
            if (ai.Deleted || TerminatingOrDeleted(uid))
            {
                _actors.RemoveAt(i);
                if (i < _cursor)
                    _cursor--;
                continue;
            }

            if (ai.Commanded)
                continue;

            var awake = Awake(uid);
            if (awake && !ai.Controlled && !ai.Wild && now >= ai.YieldUntil)
                TakeControl(uid, ai);
            else if (!awake && ai.Controlled && ai.Wild)
                Yield(uid, ai, TimeSpan.Zero);
            else if (!awake && ai.Controlled)
                Release(uid, ai);
        }

        var budget = DecisionBudget;
        var count = _actors.Count;
        for (var visited = 0; visited < count && budget > 0; visited++)
        {
            if (_cursor >= _actors.Count)
                _cursor = 0;
            var (uid, ai) = _actors[_cursor++];
            if (ai.Commanded || ai.NextDecision > now || ai.Deleted || TerminatingOrDeleted(uid) || !Awake(uid) || Paused(uid) || !_mobs.IsAlive(uid))
                continue;

            ai.NextDecision = now + ai.DecisionInterval;
            ai.Decisions++;
            budget--;
            var ev = new TechnovoidAiThinkEvent();
            RaiseLocalEvent(uid, ref ev);
        }
    }

    public void TakeControl(EntityUid uid, TechnovoidAiComponent ai)
    {
        ai.Controlled = true;
        ai.YieldUntil = TimeSpan.Zero;
        if (TryComp<HTNComponent>(uid, out var htn))
        {
            _htn.SetHTNEnabled((uid, htn), false);
            htn.PlanningJob = null;
        }

        RemComp<NPCMeleeCombatComponent>(uid);
        RemComp<NPCRangedCombatComponent>(uid);
        _steering.Unregister(uid);
    }

    public void Yield(EntityUid uid, TechnovoidAiComponent ai, TimeSpan duration)
    {
        ai.YieldUntil = _timing.CurTime + duration;
        if (!ai.Controlled)
            return;

        Release(uid, ai);
        if (TryComp<HTNComponent>(uid, out var htn))
            _htn.SetHTNEnabled((uid, htn), true);
    }

    public void Command(EntityUid uid, TechnovoidAiComponent ai)
    {
        if (ai.Controlled)
            Release(uid, ai);

        ai.Commanded = true;
        TakeControl(uid, ai);
    }

    public void Dismiss(EntityUid uid, TechnovoidAiComponent ai)
    {
        ai.Commanded = false;
        Yield(uid, ai, TimeSpan.Zero);
    }

    private void Release(EntityUid uid, TechnovoidAiComponent ai)
    {
        ai.Controlled = false;
        _navigation.Stop(uid);
        var ev = new TechnovoidAiReleasedEvent();
        RaiseLocalEvent(uid, ref ev);
    }

    private bool Awake(EntityUid uid)
    {
        return _npcs.Enabled && HasComp<ActiveNPCComponent>(uid) && !HasComp<ActorComponent>(uid);
    }

    private static float Stagger(EntityUid uid)
    {
        return ((uint) uid.Id * 37 % 101) / 101f;
    }
}
