using System.Linq;
using Content.Server._LuaM.RpPanel;
using Content.Server.Administration.Logs;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Popups;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Bed.Sleep;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.Diseases;

public sealed partial class DiseaseSystem : EntitySystem
{
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private IAdminLogManager _log = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private RpPanelSystem _panel = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

    private const int MaxDiseases = 2;
    private const float MutationChance = 0.02f;
    private const float HealDecay = 0.0005f;
    private const float HardMinutes = 40f;
    private static readonly TimeSpan Step = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan SlowStep = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan RestTime = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan CourseGap = TimeSpan.FromMinutes(10);

    private readonly List<Entity<TechnovoidDiseaseCarrierComponent>> _sick = new();
    private TimeSpan _nextStep;
    private TimeSpan _nextSlow;
    private TimeSpan? _nextArise;

    public bool AdultEnabled => _cfg.GetCVar(DiseaseCVars.Adult);

    public override void Initialize()
    {
        base.Initialize();
        InitializeSpread();
        InitializeSpeech();
        InitializeEmbrace();
        LoadBook();
        SubscribeLocalEvent<TechnovoidDiseaseCarrierComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<TechnovoidDiseaseCarrierComponent, MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        CheckBook();
        var now = _timing.CurTime;
        if (now < _nextStep)
            return;

        _nextStep = now + Step;
        if (!_cfg.GetCVar(DiseaseCVars.Enabled))
            return;

        _sick.Clear();
        var query = EntityQueryEnumerator<TechnovoidDiseaseCarrierComponent, MobStateComponent>();
        while (query.MoveNext(out var uid, out var carrier, out var mob))
        {
            if (carrier.Diseases.Count > 0 && mob.CurrentState != MobState.Dead)
                _sick.Add((uid, carrier));
        }

        foreach (var ent in _sick)
        {
            if (!TerminatingOrDeleted(ent) && !Paused(ent))
                Advance(ent, now, (float) Step.TotalSeconds);
        }

        if (now < _nextSlow)
            return;

        _nextSlow = now + SlowStep;
        CheckWounds(now);
        FadeSmears(now);
        Arise(now);
    }

    public bool CanCatch(Entity<TechnovoidDiseaseCarrierComponent?> ent, TechnovoidDiseasePrototype proto, int strain, DiseaseKind kind, bool force = false)
    {
        return WhyNot(ent, proto, strain, kind, force) == null;
    }

    public LocId? WhyNot(Entity<TechnovoidDiseaseCarrierComponent?> ent, TechnovoidDiseasePrototype proto, int strain, DiseaseKind kind, bool force)
    {
        if (!_cfg.GetCVar(DiseaseCVars.Enabled))
            return "technovoid-refusal-off";

        if (!Resolve(ent, ref ent.Comp, false) || ent.Comp.Dormant)
            return "technovoid-refusal-body";

        if (WhyForbidden(ent, proto) is { } closed)
            return closed;

        if (force)
            return null;

        if (ent.Comp.Machine && kind != DiseaseKind.Static)
            return "technovoid-refusal-machine";

        if (ent.Comp.Diseases.Any(disease => disease.Proto.ID == proto.ID))
            return "technovoid-refusal-same";

        if (ent.Comp.Diseases.Count >= MaxDiseases)
            return "technovoid-refusal-two";

        if (_timing.CurTime < ent.Comp.RestUntil)
            return "technovoid-refusal-rest";

        if (ent.Comp.Immune.Contains((proto.ID, strain)))
            return "technovoid-refusal-immune";

        if (TryComp<MobStateComponent>(ent, out var mob) && mob.CurrentState == MobState.Dead)
            return "technovoid-refusal-dead";

        return null;
    }

    public bool AllowsAdult(EntityUid uid)
    {
        return AdultEnabled && _panel.AllowsAdultDisease(uid);
    }

    private bool Allows(EntityUid uid, TechnovoidDiseasePrototype proto)
    {
        return WhyForbidden(uid, proto) == null;
    }

    private LocId? WhyForbidden(EntityUid uid, TechnovoidDiseasePrototype proto)
    {
        if (!proto.Adult && !proto.Dark)
            return null;

        if (!AdultEnabled)
            return "technovoid-refusal-adult-off";

        if (proto.Dark && !_cfg.GetCVar(DiseaseCVars.Dark))
            return "technovoid-refusal-dark-off";

        return _panel.WhyNoDisease(uid, proto.Dark);
    }

    public DiseaseSample MakeSample(TechnovoidDiseasePrototype proto)
    {
        if (proto.Rolls <= 0)
            return new DiseaseSample(proto.ID, proto.Strain, proto.Kind, proto.Symptoms);

        var pool = proto.Symptoms.ToList();
        _random.Shuffle(pool);
        var picked = pool.Take(proto.Rolls).ToList();
        var kind = _random.Pick(new[] { DiseaseKind.Virus, DiseaseKind.Bacteria, DiseaseKind.Fungus });
        return new DiseaseSample(proto.ID, _random.Next(1000, 9999), kind, picked);
    }

    public bool TryInfect(EntityUid uid, ProtoId<TechnovoidDiseasePrototype> id, bool force = false)
    {
        return TryGet(id, out var proto) && TryInfect(uid, MakeSample(proto), force) != null;
    }

    public ActiveDisease? TryInfect(EntityUid uid, DiseaseSample sample, bool force = false, EntityUid? source = null)
    {
        if (!TryGet(sample.Disease, out var proto)
            || !TryComp<TechnovoidDiseaseCarrierComponent>(uid, out var carrier)
            || !CanCatch((uid, carrier), proto, sample.Strain, sample.Kind, force))
        {
            return null;
        }

        if (carrier.Diseases.FirstOrDefault(found => found.Proto.ID == proto.ID) is { } old)
            Remove((uid, carrier), old, false, false);

        var strain = sample.Strain;
        if (source != null && !proto.Beneficial && _random.Prob(MutationChance))
            strain = _random.Next(1000, 9999);

        var disease = new ActiveDisease(proto, strain, sample.Kind, proto.Rolls > 0 ? sample.Symptoms : proto.Symptoms);
        if (proto.Bond && source is { } partner)
            Bond(uid, disease, partner);

        carrier.Diseases.Add(disease);
        Stain((uid, carrier));
        EnsureComp<TechnovoidAilmentComponent>(uid);
        _log.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(uid):player} caught {proto.ID} strain {strain} from {(source is { } from ? ToPrettyString(from).ToString() : "nature")}");
        return disease;
    }

    public void SetStage(EntityUid uid, ActiveDisease disease, DiseaseStage stage)
    {
        var proto = disease.Proto;
        var span = MathF.Max(1f, proto.All - proto.Hide);
        disease.Minutes = stage switch
        {
            DiseaseStage.Hidden => 0f,
            DiseaseStage.Onset => proto.Hide,
            DiseaseStage.Growth => proto.Hide + span * 0.2f,
            DiseaseStage.Peak => proto.Hide + span * 0.5f,
            _ => proto.Hide + span * 0.85f,
        };
        disease.Age = MathF.Max(disease.Age, disease.Minutes);
        if (TryComp<TechnovoidDiseaseCarrierComponent>(uid, out var carrier))
            Settle((uid, carrier), disease, _timing.CurTime);
    }

    public int Cure(EntityUid uid, bool immune = false)
    {
        if (!TryComp<TechnovoidDiseaseCarrierComponent>(uid, out var carrier))
            return 0;

        var count = carrier.Diseases.Count;
        foreach (var disease in carrier.Diseases.ToArray())
            Remove((uid, carrier), disease, immune, false);

        return count;
    }

    public void Treat(EntityUid uid, DiseaseKind kind, float power, ProtoId<TechnovoidDiseasePrototype>? only = null)
    {
        if (!TryComp<TechnovoidDiseaseCarrierComponent>(uid, out var carrier))
            return;

        var now = _timing.CurTime;
        foreach (var disease in carrier.Diseases.ToArray())
        {
            if (disease.Kind != kind || now < disease.CourseRest || only is { } id && disease.Proto.ID != id.Id)
                continue;

            disease.Healed += power;
            if (disease.Healed < 1f)
                continue;

            disease.Healed = 0f;
            disease.Courses++;
            if (disease.Courses < disease.Proto.Courses)
            {
                disease.CourseRest = now + CourseGap;
                disease.Minutes = disease.Proto.Hide * 0.5f;
                Settle((uid, carrier), disease, now);
                Tell(uid, "technovoid-disease-course");
                continue;
            }

            Remove((uid, carrier), disease, true, true);
        }
    }

    public void Boost(EntityUid uid, TimeSpan time)
    {
        if (TryComp<TechnovoidDiseaseCarrierComponent>(uid, out var carrier))
            carrier.BoostUntil = _timing.CurTime + time;
    }

    public bool Vaccinate(EntityUid uid, string id, int strain)
    {
        if (!TryComp<TechnovoidDiseaseCarrierComponent>(uid, out var carrier))
            return false;

        var fresh = carrier.Immune.Add((id, strain));
        foreach (var disease in carrier.Diseases.ToArray())
        {
            if (disease.Proto.ID == id && disease.Strain == strain && disease.Stage <= DiseaseStage.Onset)
            {
                Remove((uid, carrier), disease, true, true);
                fresh = true;
            }
        }

        return fresh;
    }

    public void Shield(EntityUid uid, TimeSpan time)
    {
        if (TryComp<TechnovoidDiseaseCarrierComponent>(uid, out var carrier))
            carrier.ShieldedUntil = _timing.CurTime + time;
    }

    public List<DiseaseSample> TakeSamples(EntityUid uid)
    {
        return TryComp<TechnovoidDiseaseCarrierComponent>(uid, out var carrier)
            ? carrier.Diseases.Select(ToSample).ToList()
            : new List<DiseaseSample>();
    }

    public List<DiseaseReadout>? GetReadout(EntityUid uid)
    {
        if (!TryComp<TechnovoidDiseaseCarrierComponent>(uid, out var carrier) || carrier.Diseases.Count == 0)
            return null;

        if (carrier.Diseases.Any(disease => disease.Proto.Garbled && disease.Stage >= DiseaseStage.Growth))
        {
            var wrong = new List<DiseaseReadout>();
            for (var i = _random.Next(0, 4); i > 0; i--)
                wrong.Add(new DiseaseReadout((DiseaseKind) _random.Next(0, 5), (DiseaseStage) _random.Next(1, 5)));

            return wrong;
        }

        return carrier.Diseases
            .Where(disease => !disease.Proto.Quiet && disease.Stage != DiseaseStage.Hidden)
            .Select(disease => new DiseaseReadout(disease.Kind, disease.Stage))
            .ToList();
    }

    public bool Has(EntityUid uid, ProtoId<TechnovoidDiseasePrototype> id)
    {
        return TryComp<TechnovoidDiseaseCarrierComponent>(uid, out var carrier)
               && carrier.Diseases.Any(disease => disease.Proto.ID == id.Id);
    }

    public bool IsCarrier(EntityUid uid)
    {
        return HasComp<TechnovoidDiseaseCarrierComponent>(uid);
    }

    private static DiseaseSample ToSample(ActiveDisease disease)
    {
        return new DiseaseSample(disease.Proto.ID, disease.Strain, disease.Kind, new List<DiseaseSymptom>(disease.Symptoms));
    }

    private void Advance(Entity<TechnovoidDiseaseCarrierComponent> ent, TimeSpan now, float seconds)
    {
        var asleep = HasComp<SleepingComponent>(ent);
        foreach (var disease in ent.Comp.Diseases.ToArray())
        {
            if (!ent.Comp.Diseases.Contains(disease))
                continue;

            var proto = disease.Proto;
            if (!Allows(ent, proto))
            {
                if (!AdultEnabled || HasComp<ActorComponent>(ent))
                    Remove(ent, disease, false, false);

                continue;
            }

            var pace = 1f;
            if (!proto.Stay)
            {
                if (now < ent.Comp.BoostUntil)
                    pace *= 3f;
                if (asleep)
                    pace *= proto.SleepHeals ? 3f : 1.5f;
            }

            disease.Minutes += pace * seconds / 60f;
            disease.Age += seconds / 60f;
            disease.Healed = MathF.Max(0f, disease.Healed - HealDecay * seconds);
            Settle(ent, disease, now);
            if (!ent.Comp.Diseases.Contains(disease) || disease.Stage == DiseaseStage.Hidden)
                continue;

            Feel(ent, disease, now);
            Mutate(ent, disease);
            Breathe(ent, disease, now);
            RunSymptoms(ent, disease, now);
        }

        Refresh(ent);
        HoldEmbrace(ent, now);
    }

    private void Settle(Entity<TechnovoidDiseaseCarrierComponent> ent, ActiveDisease disease, TimeSpan now)
    {
        var proto = disease.Proto;
        var stage = DiseaseStage.Hidden;
        if (disease.Minutes >= proto.Hide)
        {
            var part = (disease.Minutes - proto.Hide) / MathF.Max(1f, proto.All - proto.Hide);
            if (part >= 1f && proto.Cycle)
            {
                disease.Minutes = proto.Hide * 0.5f;
                part = -1f;
            }
            else if (part >= 1f && !proto.Stay)
            {
                Remove(ent, disease, true, true);
                return;
            }

            stage = part switch
            {
                < 0f => DiseaseStage.Hidden,
                < 0.2f => DiseaseStage.Onset,
                < 0.5f => DiseaseStage.Growth,
                < 0.85f => DiseaseStage.Peak,
                _ => DiseaseStage.Decline,
            };
        }

        if (stage == disease.Stage)
            return;

        disease.Stage = stage;
        disease.NextFeel = now;
        Refresh(ent);
    }

    private void Feel(EntityUid uid, ActiveDisease disease, TimeSpan now)
    {
        if (now < disease.NextFeel)
            return;

        disease.NextFeel = now + TimeSpan.FromSeconds(_random.NextFloat(110f, 220f));
        var part = disease.Stage switch
        {
            DiseaseStage.Onset => 1,
            DiseaseStage.Growth => 2,
            DiseaseStage.Peak => 3,
            _ => disease.Proto.Stay && !disease.Proto.Cycle ? 3 : 0,
        };
        if (part > 0 && !disease.Proto.Quiet)
            _popup.PopupEntity(disease.Proto.Line(part.ToString()), uid, uid, part == 3 ? PopupType.MediumCaution : PopupType.Small);
    }

    private void Mutate(Entity<TechnovoidDiseaseCarrierComponent> ent, ActiveDisease disease)
    {
        if (disease.Proto is not { Mutagen: { } mutagen, MutatesInto: { } next } || !HasReagent(ent, mutagen) || !_random.Prob(0.01f))
            return;

        Remove(ent, disease, false, false);
        TryInfect(ent, next, true);
    }

    private void Remove(Entity<TechnovoidDiseaseCarrierComponent> ent, ActiveDisease disease, bool immune, bool tell)
    {
        if (!ent.Comp.Diseases.Remove(disease))
            return;

        if (ent.Comp.Embrace?.Disease == disease)
            Release(ent, null);

        if (immune)
        {
            ent.Comp.Immune.Add((disease.Proto.ID, disease.Strain));
            ent.Comp.RestUntil = _timing.CurTime + RestTime;
        }

        if (tell)
            Tell(ent, "technovoid-disease-gone");

        if (disease.Proto.Bond && disease.Partner is { } partner && TryComp<TechnovoidDiseaseCarrierComponent>(partner, out var other))
        {
            disease.Partner = null;
            foreach (var pair in other.Diseases.Where(found => found.Proto.ID == disease.Proto.ID && found.Partner == ent.Owner).ToArray())
                Remove((partner, other), pair, immune, tell);
        }

        Stain(ent);
        Refresh(ent);
        if (ent.Comp.Diseases.Count == 0)
            RemComp<TechnovoidAilmentComponent>(ent);
    }

    private void Refresh(Entity<TechnovoidDiseaseCarrierComponent> ent)
    {
        if (!TryComp<TechnovoidAilmentComponent>(ent, out var ailment))
            return;

        var speed = 1f;
        var visions = new Dictionary<DiseaseVision, float>();
        var granted = new HashSet<string>();
        foreach (var disease in ent.Comp.Diseases)
        {
            foreach (var symptom in disease.Symptoms)
            {
                if (disease.Stage == DiseaseStage.Hidden || !symptom.IsActive(disease.Stage))
                    continue;

                var relieved = symptom.Relief is { } relief && HasReagent(ent, relief);
                switch (symptom)
                {
                    case SpeedSymptom pace when !relieved:
                        speed *= MathHelper.Lerp(1f, pace.Speed, disease.Force);
                        break;
                    case VisionSymptom vision:
                        var power = MathF.Round(vision.Power * disease.Force * (relieved ? 0.5f : 1f) * 20f) / 20f;
                        visions[vision.Vision] = MathF.Max(visions.GetValueOrDefault(vision.Vision), power);
                        break;
                    case GrantSymptom grant when !relieved:
                        Grant(ent, grant, granted);
                        break;
                }
            }
        }

        foreach (var name in ent.Comp.Granted.Where(name => !granted.Contains(name)).ToArray())
        {
            ent.Comp.Granted.Remove(name);
            RemComp(ent, Factory.GetRegistration(name).Type);
        }

        var slow = !MathHelper.CloseTo(ailment.Speed, speed);
        if (!slow && ailment.Visions.Count == visions.Count && ailment.Visions.All(pair => visions.TryGetValue(pair.Key, out var power) && MathHelper.CloseTo(power, pair.Value)))
            return;

        ailment.Speed = speed;
        ailment.Visions = visions;
        Dirty(ent, ailment);
        if (slow)
            _speed.RefreshMovementSpeedModifiers(ent);
    }

    private void Grant(Entity<TechnovoidDiseaseCarrierComponent> ent, GrantSymptom grant, HashSet<string> granted)
    {
        foreach (var (name, entry) in grant.Components)
        {
            granted.Add(name);
            if (ent.Comp.Granted.Contains(name) || HasComp(ent, Factory.GetRegistration(name).Type))
                continue;

            EntityManager.AddComponents(ent, new ComponentRegistry { { name, entry } });
            ent.Comp.Granted.Add(name);
        }
    }

    private bool HasReagent(EntityUid uid, ProtoId<ReagentPrototype> reagent)
    {
        return TryComp<BloodstreamComponent>(uid, out var blood)
               && _solutions.ResolveSolution(uid, blood.ChemicalSolutionName, ref blood.ChemicalSolution, out var solution)
               && solution.GetTotalPrototypeQuantity(reagent.Id) > 0;
    }

    private void Tell(EntityUid uid, string key)
    {
        _popup.PopupEntity(Loc.GetString(key), uid, uid);
    }

    private void OnShutdown(Entity<TechnovoidDiseaseCarrierComponent> ent, ref ComponentShutdown args)
    {
        ent.Comp.Diseases.Clear();
    }

    private void OnMobState(Entity<TechnovoidDiseaseCarrierComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead && TryComp<TechnovoidAilmentComponent>(ent, out var ailment))
        {
            ailment.Visions = new Dictionary<DiseaseVision, float>();
            Dirty(ent, ailment);
        }
    }

    private void Arise(TimeSpan now)
    {
        var every = _cfg.GetCVar(DiseaseCVars.Every);
        if (every <= 0f)
        {
            _nextArise = null;
            return;
        }

        if (_nextArise is not { } next || next > now + TimeSpan.FromMinutes(every * 1.5f))
        {
            _nextArise = now + TimeSpan.FromMinutes(_random.NextFloat(every * 0.7f, every * 1.3f));
            return;
        }

        if (now < next)
            return;

        _nextArise = now + TimeSpan.FromMinutes(_random.NextFloat(every * 0.7f, every * 1.3f));
        var people = new List<EntityUid>();
        var query = EntityQueryEnumerator<TechnovoidDiseaseCarrierComponent, ActorComponent, MobStateComponent>();
        while (query.MoveNext(out var uid, out var carrier, out _, out var mob))
        {
            if (carrier.Diseases.Count == 0 && mob.CurrentState == MobState.Alive)
                people.Add(uid);
        }

        if (people.Count == 0)
            return;

        var person = _random.Pick(people);
        var sources = GetAll()
            .Where(proto => proto.Weight > 0f && CanCatch(person, proto, proto.Strain, proto.Kind))
            .ToList();
        var total = sources.Sum(proto => proto.Weight);
        var roll = _random.NextFloat(0f, MathF.Max(total, 0.001f));
        foreach (var proto in sources)
        {
            roll -= proto.Weight;
            if (roll > 0f)
                continue;

            TryInfect(person, MakeSample(proto));
            return;
        }
    }
}
