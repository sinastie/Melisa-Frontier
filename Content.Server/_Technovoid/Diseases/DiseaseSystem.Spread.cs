using System.Linq;
using Content.Server.Body.Components;
using Content.Server.Nutrition.Components;
using Content.Shared._Goobstation.EatToGrow;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Clothing.Components;
using Content.Shared.Examine;
using Content.Shared.Forensics;
using Content.Shared.Hands;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Nutrition.Components;
using Content.Shared.Popups;
using Content.Shared.Radiation.Events;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Technovoid.Diseases;

public sealed partial class DiseaseSystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedInternalsSystem _internals = default!;
    [Dependency] private SharedRottingSystem _rotting = default!;

    private static readonly ProtoId<TechnovoidDiseasePrototype> FoodPoisoning = "TechnovoidDiseaseFoodPoisoning";
    private static readonly ProtoId<TechnovoidDiseasePrototype> Sepsis = "TechnovoidDiseaseSepsis";
    private static readonly ProtoId<TechnovoidDiseasePrototype> CellFailure = "TechnovoidDiseaseCells";
    private static readonly ProtoId<ReagentPrototype>[] Cleaners = ["SpaceCleaner", "SoapReagent", "Ethanol", "TechnovoidMycolysin"];

    private const float BreathRange = 1.6f;
    private const float VoiceRange = 4f;
    private const float BreathChance = 0.06f;
    private const float CoughChance = 0.35f;
    private const float VoiceChance = 0.12f;
    private const float TouchChance = 0.15f;
    private const float SmearChance = 0.4f;
    private const float ThingChance = 0.15f;
    private const float FoodChance = 0.45f;
    private const float RottenChance = 0.6f;
    private const float NeedleChance = 0.6f;
    private const float SepsisChance = 0.08f;
    private const float IntimacyChance = 0.35f;
    private const float ShieldFactor = 0.14f;
    private const float MaskFactor = 0.2f;
    private const float GloveFactor = 0.1f;
    private const float RadsForCells = 80f;
    private static readonly TimeSpan BreathStep = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan SmearTime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan WoundTime = TimeSpan.FromMinutes(4);

    private readonly HashSet<Entity<TechnovoidDiseaseCarrierComponent>> _near = new();

    private void InitializeSpread()
    {
        SubscribeLocalEvent<TechnovoidDiseaseCarrierComponent, InteractHandEvent>(OnTouched);
        SubscribeLocalEvent<TechnovoidDiseaseCarrierComponent, DidEquipHandEvent>(OnPicked);
        SubscribeLocalEvent<TechnovoidDiseaseCarrierComponent, AfterEatingEvent>(OnEaten);
        SubscribeLocalEvent<TechnovoidDiseaseCarrierComponent, TransferDnaEvent>(OnNeedle);
        SubscribeLocalEvent<TechnovoidDiseaseCarrierComponent, OnIrradiatedEvent>(OnIrradiated);
        SubscribeLocalEvent<TechnovoidDiseaseCarrierComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<TechnovoidDiseaseBiterComponent, MeleeHitEvent>(OnBite);
        SubscribeLocalEvent<TechnovoidDiseaseSmearComponent, ReactionEntityEvent>(OnSmearWashed);
        SubscribeLocalEvent<TechnovoidIntimacyShieldComponent, UseInHandEvent>(OnShieldUsed);
    }

    public void SpreadIntimacy(EntityUid user, EntityUid target, DiseaseWay way)
    {
        if (user == target
            || !TryComp<TechnovoidDiseaseCarrierComponent>(user, out var one)
            || !TryComp<TechnovoidDiseaseCarrierComponent>(target, out var two))
        {
            return;
        }

        var now = _timing.CurTime;
        var chance = IntimacyChance;
        if (way == DiseaseWay.Intimacy && (now < one.ShieldedUntil || now < two.ShieldedUntil))
            chance *= ShieldFactor;

        Pass((user, one), target, way, chance);
        Pass((target, two), user, way, chance);
    }

    public bool IsKeen(EntityUid uid)
    {
        return TryComp<TechnovoidDiseaseCarrierComponent>(uid, out var carrier)
               && carrier.Diseases.Any(disease => disease.Symptoms.Any(symptom => symptom is KeenSymptom && disease.Stage != DiseaseStage.Hidden && symptom.IsActive(disease.Stage)));
    }

    public float GetGuard(EntityUid uid, DiseaseWay way)
    {
        var factor = 1f;
        if (_inventory.TryGetSlotEntity(uid, "outerClothing", out var outer) && TryComp<TechnovoidDiseaseGuardComponent>(outer, out var guard))
            factor *= guard.Factor;

        switch (way)
        {
            case DiseaseWay.Air:
                if (_internals.AreInternalsWorking(uid))
                    return 0f;
                if (_inventory.TryGetSlotEntity(uid, "mask", out var mask) && TryComp<IngestionBlockerComponent>(mask, out var blocker) && blocker.Enabled)
                    factor *= MaskFactor;
                break;
            case DiseaseWay.Touch:
            case DiseaseWay.Things:
                if (HasGloves(uid))
                    factor *= GloveFactor;
                break;
            case DiseaseWay.Ship:
                if (HasGloves(uid) && _inventory.TryGetSlotEntity(uid, "shoes", out _))
                    factor *= GloveFactor;
                break;
        }

        return factor;
    }

    public void SpreadCloud(EntityUid at, DiseaseSample sample, float range, bool pierce, DiseaseStage stage, bool sealedOff, List<EntityUid> caught)
    {
        _near.Clear();
        _lookup.GetEntitiesInRange(Transform(at).Coordinates, range, _near);
        foreach (var other in _near.ToArray())
        {
            if (!pierce && (!_interaction.InRangeUnobstructed(at, other.Owner, range) || !_random.Prob(GetGuard(other, DiseaseWay.Air))))
                continue;

            if (TryInfect(other, sample, pierce) is not { } disease)
                continue;

            disease.Sealed = sealedOff;
            SetStage(other, disease, stage);
            caught.Add(other);
        }
    }

    public void Smear(EntityUid item, DiseaseSample sample, TimeSpan? time = null)
    {
        var smear = EnsureComp<TechnovoidDiseaseSmearComponent>(item);
        smear.Until = _timing.CurTime + (time ?? SmearTime);
        if (smear.Samples.Count < 4 && smear.Samples.All(found => found.Disease != sample.Disease))
            smear.Samples.Add(sample);
    }

    public void Clean(EntityUid item)
    {
        RemComp<TechnovoidDiseaseSmearComponent>(item);
    }

    public void Drink(EntityUid uid, EntityUid cup)
    {
        CatchFrom(uid, cup, DiseaseWay.Food, FoodChance);
        if (!TryComp<TechnovoidDiseaseCarrierComponent>(uid, out var carrier))
            return;

        foreach (var disease in carrier.Diseases)
        {
            if (Spreads(disease, DiseaseWay.Food) || Spreads(disease, DiseaseWay.Kiss))
                Smear(cup, ToSample(disease));
        }
    }

    private bool HasGloves(EntityUid uid)
    {
        return _inventory.TryGetSlotEntity(uid, "gloves", out _);
    }

    private static bool Spreads(ActiveDisease disease, DiseaseWay way)
    {
        return !disease.Sealed && disease.Stage != DiseaseStage.Hidden && disease.Proto.Ways.Contains(way);
    }

    private static float Reach(ActiveDisease disease)
    {
        return disease.Proto.Chance * (disease.Stage switch
        {
            DiseaseStage.Onset => 0.5f,
            DiseaseStage.Decline when !disease.Proto.Stay => 0.4f,
            _ => 1f,
        });
    }

    private void Pass(Entity<TechnovoidDiseaseCarrierComponent> from, EntityUid to, DiseaseWay way, float chance)
    {
        foreach (var disease in from.Comp.Diseases.ToArray())
        {
            if (Spreads(disease, way) && _random.Prob(Math.Clamp(chance * Reach(disease) * GetGuard(to, way), 0f, 1f)))
                TryInfect(to, ToSample(disease), source: from.Owner);
        }
    }

    private void Exhale(EntityUid from, ActiveDisease disease, float range, float chance)
    {
        if (!Spreads(disease, DiseaseWay.Air))
            return;

        var sample = ToSample(disease);
        _near.Clear();
        _lookup.GetEntitiesInRange(Transform(from).Coordinates, range, _near);
        foreach (var other in _near.ToArray())
        {
            if (other.Owner == from
                || !_random.Prob(Math.Clamp(chance * Reach(disease) * GetGuard(other, DiseaseWay.Air), 0f, 1f))
                || !_interaction.InRangeUnobstructed(from, other.Owner, range))
            {
                continue;
            }

            TryInfect(other, sample, source: from);
        }
    }

    private void Breathe(EntityUid uid, ActiveDisease disease, TimeSpan now)
    {
        if (disease.Proto.ByVoice || now < disease.NextBreath)
            return;

        disease.NextBreath = now + BreathStep;
        Exhale(uid, disease, BreathRange, BreathChance);
    }

    private void CatchFrom(EntityUid uid, EntityUid item, DiseaseWay way, float chance)
    {
        if (!TryComp<TechnovoidDiseaseSmearComponent>(item, out var smear) || _timing.CurTime > smear.Until)
            return;

        foreach (var sample in smear.Samples)
        {
            if (_random.Prob(Math.Clamp(chance * GetGuard(uid, way), 0f, 1f)))
                TryInfect(uid, sample, source: item);
        }
    }

    private void CheckWounds(TimeSpan now)
    {
        _sick.Clear();
        var query = EntityQueryEnumerator<TechnovoidDiseaseCarrierComponent, BloodstreamComponent>();
        while (query.MoveNext(out var uid, out var carrier, out var blood))
        {
            if (blood.BleedAmount < 0.5f)
                carrier.OpenWoundSince = now;
            else if (now - carrier.OpenWoundSince >= WoundTime && _random.Prob(SepsisChance))
                _sick.Add((uid, carrier));
        }

        foreach (var ent in _sick)
            TryInfect(ent, Sepsis);
    }

    private void FadeSmears(TimeSpan now)
    {
        var query = EntityQueryEnumerator<TechnovoidDiseaseSmearComponent>();
        while (query.MoveNext(out var uid, out var smear))
        {
            if (now > smear.Until)
                RemCompDeferred(uid, smear);
        }
    }

    private void OnTouched(Entity<TechnovoidDiseaseCarrierComponent> ent, ref InteractHandEvent args)
    {
        if (args.User == ent.Owner || !TryComp<TechnovoidDiseaseCarrierComponent>(args.User, out var user))
            return;

        Release(ent, "freed");
        Pass(ent, args.User, DiseaseWay.Touch, TouchChance);
        if (!HasGloves(args.User))
            Pass((args.User, user), ent, DiseaseWay.Touch, TouchChance);
    }

    private void OnPicked(Entity<TechnovoidDiseaseCarrierComponent> ent, ref DidEquipHandEvent args)
    {
        var item = args.Equipped;
        CatchFrom(ent, item, DiseaseWay.Things, ThingChance);
        if (HasGloves(ent) || !HasComp<ItemComponent>(item))
            return;

        foreach (var disease in ent.Comp.Diseases)
        {
            if (Spreads(disease, DiseaseWay.Things) && _random.Prob(SmearChance))
                Smear(item, ToSample(disease));
        }
    }

    private void OnEaten(Entity<TechnovoidDiseaseCarrierComponent> ent, ref AfterEatingEvent args)
    {
        CatchFrom(ent, args.Food, DiseaseWay.Food, FoodChance);
        if (_rotting.IsRotten(args.Food) && _random.Prob(RottenChance))
            TryInfect(ent, FoodPoisoning);
    }

    private void OnNeedle(Entity<TechnovoidDiseaseCarrierComponent> ent, ref TransferDnaEvent args)
    {
        if (args.Donor != ent.Owner)
            return;

        CatchFrom(ent, args.Recipient, DiseaseWay.Blood, NeedleChance);
        foreach (var disease in ent.Comp.Diseases)
        {
            if (!disease.Sealed && disease.Kind is not DiseaseKind.Cells and not DiseaseKind.Static && !disease.Proto.Adult)
                Smear(args.Recipient, ToSample(disease));
        }
    }

    private void OnIrradiated(Entity<TechnovoidDiseaseCarrierComponent> ent, ref OnIrradiatedEvent args)
    {
        var now = _timing.CurTime;
        if (now - ent.Comp.LastRads > RestTime)
            ent.Comp.Rads = 0f;

        ent.Comp.LastRads = now;
        ent.Comp.Rads += args.TotalRads;
        if (ent.Comp.Rads < RadsForCells)
            return;

        ent.Comp.Rads = 0f;
        if (_random.Prob(0.3f))
            TryInfect(ent, CellFailure);
    }

    private void OnExamined(Entity<TechnovoidDiseaseCarrierComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        foreach (var disease in ent.Comp.Diseases)
        {
            if (disease.Proto.Quiet || disease.Stage < DiseaseStage.Growth || disease.Proto.Dark || disease.Proto.Adult && !AllowsAdult(args.Examiner))
                continue;

            if (disease.Proto.Texts is { } texts)
            {
                if (texts.TryGetValue("sign", out var own))
                    args.PushMarkup(own);
            }
            else if (Loc.TryGetString($"technovoid-disease-{disease.Proto.Key}-sign", out var sign))
            {
                args.PushMarkup(sign);
            }
        }
    }

    private void OnBite(Entity<TechnovoidDiseaseBiterComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit || !TryGet(ent.Comp.Disease, out var proto))
            return;

        foreach (var target in args.HitEntities)
        {
            if (_random.Prob(ent.Comp.Chance))
                TryInfect(target, MakeSample(proto), source: ent.Owner);
        }
    }

    private void OnSmearWashed(Entity<TechnovoidDiseaseSmearComponent> ent, ref ReactionEntityEvent args)
    {
        if (args.Method == ReactionMethod.Touch && Cleaners.Contains(args.Reagent.ID))
            RemCompDeferred(ent, ent.Comp);
    }

    private void OnShieldUsed(Entity<TechnovoidIntimacyShieldComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (!AllowsAdult(args.User))
        {
            _popup.PopupEntity(Loc.GetString("technovoid-shield-closed"), args.User, args.User);
            return;
        }

        args.Handled = true;
        Shield(args.User, ent.Comp.Time);
        _popup.PopupEntity(Loc.GetString("technovoid-shield-used"), args.User, args.User, PopupType.Small);
        QueueDel(ent);
    }
}
