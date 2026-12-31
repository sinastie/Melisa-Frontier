using System.Linq;
using Content.Server._Technovoid.Medical.Limbs;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Hands.Systems;
using Content.Server.Medical;
using Content.Server.Medical.Components;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Server.Popups;
using Content.Server.Stack;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._Technovoid.Medical.Limbs;
using Content.Shared.Bed.Sleep;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Medical;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC;
using Content.Shared.NPC.Systems;
using Content.Shared.Stacks;
using Content.Shared.Stunnable;
using Content.Shared.Zombies;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.NPC.Combat;

public sealed partial class TechnovoidAiMedicSystem : EntitySystem
{
    [Dependency] private TechnovoidAiNavigationSystem _navigation = default!;
    [Dependency] private TechnovoidAiGunSystem _guns = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private NPCSteeringSystem _steering = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private HealingSystem _healing = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private StackSystem _stacks = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const string PouchId = "technovoid-medic-pouch";
    private const float StopBleedingWorth = 100f;
    private const float TourniquetWorth = 1000f;
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan DoseInterval = TimeSpan.FromSeconds(1);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnovoidAiMedicComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<TechnovoidAiMedicComponent, MobStateChangedEvent>(OnMobState);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<TechnovoidAiMedicComponent, DamageableComponent>();
        while (query.MoveNext(out var uid, out var medic, out var damage))
        {
            if (now < medic.NextCheck)
                continue;

            medic.NextCheck = now + CheckInterval;
            Absorb((uid, medic), damage);
            Check((uid, medic), damage);
        }
    }

    public bool Busy(EntityUid uid)
    {
        return TryComp<TechnovoidAiMedicComponent>(uid, out var medic) && medic.Item != null;
    }

    private void OnDamaged(Entity<TechnovoidAiMedicComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || args.Origin is not { } origin || origin == ent.Owner)
            return;

        ent.Comp.LastThreat = _timing.CurTime;
        ent.Comp.LastHit = _timing.CurTime;
        Finish(ent);
    }

    private void OnMobState(Entity<TechnovoidAiMedicComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;

        Finish(ent);
        ent.Comp.Remedy = null;
        var left = ent.Comp.Supplies.Where(supply => supply.Value > 0).ToList();
        ent.Comp.Supplies.Clear();
        if (left.Count == 0 || TerminatingOrDeleted(ent) || !_random.Prob(ent.Comp.LootChance))
            return;

        var (id, count) = _random.Pick(left);
        var loot = Spawn(id, Transform(ent).Coordinates);
        if (HasComp<StackComponent>(loot))
            _stacks.SetCount(loot, count);
    }

    private void Check(Entity<TechnovoidAiMedicComponent> ent, DamageableComponent damage)
    {
        if (!Able(ent))
        {
            Finish(ent);
            return;
        }

        var now = _timing.CurTime;
        if (ent.Comp.Item != null)
        {
            if (Threatened(ent, ent.Comp.Caution))
            {
                ent.Comp.LastThreat = now;
                if (ent.Comp.DressingUntil == TimeSpan.MaxValue)
                    ent.Comp.DressingUntil = now + ent.Comp.DressingTime;
            }

            if (now < ent.Comp.DressingUntil && _doAfter.IsRunning(ent.Comp.DoAfter) && Worth(ent, ent.Comp.Kind, damage) > 0f &&
                !Threatened(ent, ent.Comp.Danger))
                return;

            Finish(ent);
            return;
        }

        var share = Share(ent, damage);
        var bleeding = Bleeding(ent);
        if (share < ent.Comp.TreatDamage && !bleeding)
        {
            Loosen(ent);
            return;
        }

        if (now < ent.Comp.NextTreat)
            return;

        if (Threatened(ent, ent.Comp.Caution))
        {
            ent.Comp.LastThreat = now;
            if (share >= ent.Comp.InjectDamage && now >= ent.Comp.NextInject && Inject(ent, damage))
                return;

            if (share < ent.Comp.FightDamage || now < ent.Comp.NextDressing || now < ent.Comp.LastHit + ent.Comp.Lull ||
                Fleeing(ent) || Threatened(ent, ent.Comp.Danger))
                return;

            ent.Comp.NextDressing = now + ent.Comp.DressingCooldown;
            ent.Comp.DressingUntil = now + ent.Comp.DressingTime;
            Treat(ent, damage);
            return;
        }

        if (now < ent.Comp.LastThreat + ent.Comp.Calm || Fleeing(ent))
            return;

        ent.Comp.DressingUntil = TimeSpan.MaxValue;
        if (!Treat(ent, damage) && share >= ent.Comp.InjectDamage && now >= ent.Comp.NextInject)
            Inject(ent, damage);
    }

    private bool Able(EntityUid uid)
    {
        return HasComp<ActiveNPCComponent>(uid) && !HasComp<ActorComponent>(uid) && _mobs.IsAlive(uid) &&
            !HasComp<SleepingComponent>(uid) && !HasComp<StunnedComponent>(uid) && !HasComp<KnockedDownComponent>(uid) &&
            !HasComp<ZombieComponent>(uid) && !_containers.IsEntityInContainer(uid);
    }

    private bool Threatened(EntityUid uid, float range)
    {
        foreach (var hostile in _factions.GetNearbyHostiles(uid, range))
        {
            if (hostile != uid && !TerminatingOrDeleted(hostile) && _mobs.IsAlive(hostile) &&
                _examine.InRangeUnOccluded(uid, hostile, range))
                return true;
        }

        return false;
    }

    private bool Fleeing(EntityUid uid)
    {
        return TryComp<TechnovoidAiCombatComponent>(uid, out var combat) && combat.Phase == TechnovoidAiCombatPhase.Retreating &&
            _navigation.GetState(uid) == TechnovoidAiNavigationState.Moving;
    }

    private float Share(EntityUid uid, DamageableComponent damage)
    {
        return _thresholds.TryGetIncapPercentage(uid, damage.TotalDamage, out var share) ? share.Value.Float() : 0f;
    }

    private bool Bleeding(Entity<TechnovoidAiMedicComponent> ent)
    {
        return TryComp<BloodstreamComponent>(ent, out var blood) && blood.BleedAmount >= ent.Comp.Bleeding ||
            TryComp<LimbBleedingComponent>(ent, out var limbs) && limbs.Wounds.Values.Any(wound => wound.Held > limbs.MinBleed);
    }

    private TargetBodyPart? WorstLimb(Entity<TechnovoidAiMedicComponent> ent)
    {
        if (!TryComp<LimbBleedingComponent>(ent, out var limbs))
            return null;

        TargetBodyPart? worst = null;
        var most = ent.Comp.HeavyBleeding;
        foreach (var (part, wound) in limbs.Wounds)
        {
            if (wound.Bleed < most || LimbBleedingSystem.GetLimb(part) is not { } limb || limbs.Tourniquets.ContainsKey(limb))
                continue;

            most = wound.Bleed;
            worst = limb;
        }

        return worst;
    }

    private float Worth(Entity<TechnovoidAiMedicComponent> ent, EntProtoId id, DamageableComponent damage)
    {
        var prototype = _prototypes.Index(id);
        if (prototype.HasComp<LimbTourniquetComponent>(_factory))
            return WorstLimb(ent) != null ? TourniquetWorth : 0f;

        if (!prototype.TryGetComponent(out HealingComponent? healing, _factory) ||
            healing.DamageContainers is { } allowed && damage.DamageContainerID is { } container && !allowed.Contains(container))
            return 0f;

        var worth = healing.BloodlossModifier < 0f && Bleeding(ent) ? StopBleedingWorth : 0f;
        foreach (var (type, amount) in healing.Damage.DamageDict)
        {
            if (damage.Damage.DamageDict.TryGetValue(type, out var dealt))
                worth += MathF.Min(dealt.Float(), -amount.Float());
        }

        return worth;
    }

    private bool Treat(Entity<TechnovoidAiMedicComponent> ent, DamageableComponent damage)
    {
        EntProtoId? best = null;
        var most = 0f;
        var free = _hands.TryGetEmptyHand(ent, out _);
        foreach (var (id, count) in ent.Comp.Supplies)
        {
            if (count <= 0 || !free && _prototypes.Index(id).HasComp<LimbTourniquetComponent>(_factory))
                continue;

            var worth = Worth(ent, id, damage);
            if (worth <= most)
                continue;

            most = worth;
            best = id;
        }

        if (best is not { } kind)
            return false;

        ent.Comp.NextTreat = _timing.CurTime + ent.Comp.TreatCooldown;
        var item = Spawn(kind, Transform(ent).Coordinates);
        if (HasComp<StackComponent>(item))
            _stacks.SetCount(item, ent.Comp.Supplies[kind]);

        ent.Comp.Supplies[kind] -= Count(item);
        ent.Comp.Item = item;
        ent.Comp.Kind = kind;
        if (!free || !_hands.TryPickupAnyHand(ent, item, checkActionBlocker: false, animate: false))
            _containers.Insert(item, _containers.EnsureContainer<ContainerSlot>(ent, PouchId));

        Halt(ent);
        if (!Apply(ent, item))
        {
            Finish(ent);
            return false;
        }

        Announce(ent, item);
        return true;
    }

    private bool Apply(Entity<TechnovoidAiMedicComponent> ent, EntityUid item)
    {
        DoAfterArgs args;
        if (TryComp<LimbTourniquetComponent>(item, out var tourniquet))
        {
            if (WorstLimb(ent) is not { } limb)
                return false;

            args = new DoAfterArgs(EntityManager, ent, tourniquet.SelfDelay, new LimbTourniquetDoAfterEvent(limb), item, ent, item);
        }
        else if (TryComp<HealingComponent>(item, out var healing))
        {
            _audio.PlayPvs(healing.HealingBeginSound, ent);
            args = new DoAfterArgs(EntityManager, ent, healing.Delay * _healing.GetScaledHealingPenalty(ent, healing),
                new HealingDoAfterEvent(), ent, ent, item);
        }
        else
        {
            return false;
        }

        args.BreakOnMove = true;
        args.BreakOnWeightlessMove = false;
        args.MovementThreshold = 1f;
        return _doAfter.TryStartDoAfter(args, out ent.Comp.DoAfter);
    }

    private bool Inject(Entity<TechnovoidAiMedicComponent> ent, DamageableComponent damage)
    {
        EntProtoId? best = null;
        var most = 0f;
        foreach (var (id, count) in ent.Comp.Supplies)
        {
            if (count <= 0 || GetRemedy(id) is not { } remedy)
                continue;

            var worth = MathF.Min(Wounds(remedy, damage), remedy.Amount * remedy.Doses);
            if (worth <= most)
                continue;

            most = worth;
            best = id;
        }

        if (best is not { } kind || GetRemedy(kind) is not { } chosen)
            return false;

        var now = _timing.CurTime;
        ent.Comp.Supplies[kind]--;
        ent.Comp.NextInject = now + ent.Comp.InjectCooldown;
        ent.Comp.Remedy = kind;
        ent.Comp.Doses = chosen.Doses;
        ent.Comp.NextDose = now;
        var item = Spawn(kind, Transform(ent).Coordinates);
        _audio.PlayPvs(chosen.Sound, ent);
        Announce(ent, item);
        QueueDel(item);
        return true;
    }

    private void Absorb(Entity<TechnovoidAiMedicComponent> ent, DamageableComponent damage)
    {
        var now = _timing.CurTime;
        if (ent.Comp.Remedy is not { } id || now < ent.Comp.NextDose)
            return;

        ent.Comp.NextDose = now + DoseInterval;
        var remedy = GetRemedy(id);
        if (remedy == null || ent.Comp.Doses-- <= 0)
        {
            ent.Comp.Remedy = null;
            return;
        }

        if (HasComp<BloodstreamComponent>(ent))
            _bloodstream.TryModifyBleedAmount(ent, remedy.Bleeding);

        var wounds = Wounds(remedy, damage);
        if (wounds <= 0f)
            return;

        var share = MathF.Min(1f, remedy.Amount / wounds);
        var relief = new DamageSpecifier();
        foreach (var type in remedy.Heals)
        {
            if (damage.Damage.DamageDict.TryGetValue(type, out var dealt) && dealt > 0)
                relief.DamageDict[type] = -dealt * share;
        }

        _damageable.TryChangeDamage(ent, relief, true, false, damage, canSever: false);
    }

    private TechnovoidAiRemedyComponent? GetRemedy(EntProtoId id)
    {
        return _prototypes.Index(id).TryGetComponent(out TechnovoidAiRemedyComponent? remedy, _factory) ? remedy : null;
    }

    private float Wounds(TechnovoidAiRemedyComponent remedy, DamageableComponent damage)
    {
        var total = 0f;
        foreach (var type in remedy.Heals)
        {
            if (damage.Damage.DamageDict.TryGetValue(type, out var dealt))
                total += dealt.Float();
        }

        return total;
    }

    private void Announce(EntityUid uid, EntityUid item)
    {
        _popup.PopupEntity(Loc.GetString("technovoid-ai-medic-treat", ("user", Identity.Entity(uid, EntityManager)), ("item", item)), uid);
    }

    private void Loosen(Entity<TechnovoidAiMedicComponent> ent)
    {
        if (!TryComp<LimbBleedingComponent>(ent, out var limbs))
            return;

        foreach (var worn in limbs.Tourniquets.Values)
        {
            var item = worn.Item;
            if (TerminatingOrDeleted(item) || MetaData(item).EntityPrototype is not { } prototype)
                continue;

            EntProtoId id = prototype.ID;
            ent.Comp.Supplies[id] = ent.Comp.Supplies.GetValueOrDefault(id) + 1;
            _containers.TryRemoveFromContainer(item, true);
            QueueDel(item);
            return;
        }
    }

    private void Finish(Entity<TechnovoidAiMedicComponent> ent)
    {
        if (ent.Comp.Item is not { } item)
            return;

        ent.Comp.Item = null;
        if (_doAfter.IsRunning(ent.Comp.DoAfter))
            _doAfter.Cancel(ent.Comp.DoAfter);

        ent.Comp.DoAfter = null;
        if (!TerminatingOrDeleted(item) && !EntityManager.IsQueuedForDeletion(item) && Transform(item).ParentUid == ent.Owner && !Worn(ent, item))
        {
            ent.Comp.Supplies[ent.Comp.Kind] += Count(item);
            QueueDel(item);
        }

        Resume(ent);
    }

    private bool Worn(EntityUid uid, EntityUid item)
    {
        return TryComp<LimbBleedingComponent>(uid, out var limbs) && limbs.Tourniquets.Values.Any(worn => worn.Item == item);
    }

    private int Count(EntityUid item)
    {
        return TryComp<StackComponent>(item, out var stack) ? stack.Count : 1;
    }

    private void Halt(Entity<TechnovoidAiMedicComponent> ent)
    {
        _guns.Disengage(ent);
        _navigation.Stop(ent);
        if (TryComp<TechnovoidAiComponent>(ent, out var ai) && ai.Controlled || !TryComp<HTNComponent>(ent, out var htn))
            return;

        ent.Comp.Halted = true;
        _htn.SetHTNEnabled((ent, htn), false);
        htn.PlanningJob = null;
        RemComp<NPCMeleeCombatComponent>(ent);
        RemComp<NPCRangedCombatComponent>(ent);
        _steering.Unregister(ent);
    }

    private void Resume(Entity<TechnovoidAiMedicComponent> ent)
    {
        if (!ent.Comp.Halted)
            return;

        ent.Comp.Halted = false;
        if ((!TryComp<TechnovoidAiComponent>(ent, out var ai) || !ai.Controlled) && TryComp<HTNComponent>(ent, out var htn))
            _htn.SetHTNEnabled((ent, htn), true);
    }
}
