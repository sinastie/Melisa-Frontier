using System.Linq;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Popups;
using Content.Shared._Technovoid.Medical.Limbs;
using Content.Shared._Shitmed.Body.Events;
using Content.Shared._Shitmed.Medical.Surgery.Steps.Parts;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.Medical.Limbs;

public sealed partial class LimbBleedingSystem : EntitySystem
{
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _states = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedContainerSystem _containers = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BloodstreamComponent, LimbDamagedEvent>(OnLimbDamaged);
        SubscribeLocalEvent<BloodstreamComponent, BodyPartDroppedEvent>(OnPartDropped);
        SubscribeLocalEvent<LimbBleedingComponent, BodyPartAttachedEvent>(OnPartAttached);
        SubscribeLocalEvent<LimbBleedingComponent, BleedAmountChangedEvent>(OnBleedChanged);
        SubscribeLocalEvent<LimbBleedingComponent, RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<LimbBleedingComponent, ExaminedEvent>(OnExamined);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<LimbBleedingComponent>();
        while (query.MoveNext(out var uid, out var limbs))
        {
            if (_timing.CurTime < limbs.NextUpdate)
                continue;

            limbs.NextUpdate = _timing.CurTime + limbs.UpdateInterval;
            CheckDressings((uid, limbs));
        }
    }

    public static TargetBodyPart? GetLimb(TargetBodyPart part)
    {
        return part switch
        {
            TargetBodyPart.LeftArm or TargetBodyPart.LeftHand => TargetBodyPart.LeftArm,
            TargetBodyPart.RightArm or TargetBodyPart.RightHand => TargetBodyPart.RightArm,
            TargetBodyPart.LeftLeg or TargetBodyPart.LeftFoot => TargetBodyPart.LeftLeg,
            TargetBodyPart.RightLeg or TargetBodyPart.RightFoot => TargetBodyPart.RightLeg,
            _ => null,
        };
    }

    public bool HasPart(EntityUid uid, TargetBodyPart part)
    {
        var (type, symmetry) = _body.ConvertTargetBodyPart(part);
        return _body.GetBodyChildrenOfType(uid, type, symmetry: symmetry).Any();
    }

    public string GetName(EntityUid uid, TargetBodyPart part)
    {
        var name = Loc.GetString($"limb-part-{part}");
        return HasPart(uid, part) ? name : Loc.GetString("limb-stump", ("part", name));
    }

    public LimbBleedingComponent EnsureLimbs(Entity<BloodstreamComponent> ent)
    {
        if (!EnsureComp<LimbBleedingComponent>(ent, out var limbs))
            Settle(limbs, ent.Comp.BleedAmount);

        return limbs;
    }

    public bool HasWound(LimbBleedingComponent limbs, TargetBodyPart part)
    {
        return limbs.Wounds.TryGetValue(part, out var wound) && GetSize(wound, true) > limbs.MinBleed;
    }

    public bool Release(Entity<LimbBleedingComponent> ent, TargetBodyPart limb)
    {
        var flows = false;
        foreach (var (part, wound) in ent.Comp.Wounds)
        {
            if (GetLimb(part) != limb || wound.Held <= 0f)
                continue;

            if (!IsHealed(ent, part))
            {
                wound.Bleed += wound.Held;
                flows |= wound.Bleed > ent.Comp.MinBleed;
            }

            wound.Held = 0f;
        }

        Refresh(ent);
        return flows;
    }

    public void Refresh(Entity<LimbBleedingComponent> ent)
    {
        if (!TryComp<BloodstreamComponent>(ent, out var blood))
            return;

        var total = 0f;
        foreach (var (part, wound) in ent.Comp.Wounds)
        {
            if (GetLimb(part) is { } limb && ent.Comp.Tourniquets.ContainsKey(limb))
            {
                wound.Held = MathF.Min(wound.Held + wound.Bleed, blood.MaxBleedAmount);
                wound.Bleed = 0f;
            }

            total += wound.Bleed;
        }

        ent.Comp.Settling = true;
        _bloodstream.TryModifyBleedAmount(ent, total - blood.BleedAmount, blood);
        ent.Comp.Settling = false;
        Settle(ent.Comp, blood.BleedAmount);
    }

    public bool CanDress(EntityUid item, EntityUid user, EntityUid target)
    {
        return TryComp<WoundDressingComponent>(item, out var dressing)
            && TryComp<LimbBleedingComponent>(target, out var limbs)
            && PickWound(limbs, user, dressing.Closes) != null;
    }

    public bool TryDress(EntityUid item, EntityUid user, EntityUid target)
    {
        if (!TryComp<WoundDressingComponent>(item, out var dressing) || !TryComp<LimbBleedingComponent>(target, out var limbs))
            return false;

        if (PickWound(limbs, user, dressing.Closes) is not { } part)
            return true;

        var wound = limbs.Wounds[part];
        wound.Dressed = dressing.Closes ? 0f : GetSize(wound, true);
        wound.Bleed = 0f;
        wound.Held = 0f;
        Refresh((target, limbs));
        _popup.PopupEntity(Loc.GetString(dressing.Closes ? "limb-wound-closed" : "limb-wound-dressed", ("part", GetName(target, part))), target, user);
        return true;
    }

    public Dictionary<TargetBodyPart, LimbCareState>? GetCare(EntityUid uid)
    {
        if (!TryComp<LimbBleedingComponent>(uid, out var limbs))
            return null;

        var care = new Dictionary<TargetBodyPart, LimbCareState>();
        foreach (var part in SharedTargetingSystem.GetValidParts())
        {
            var bleed = 0f;
            var dressed = false;
            if (limbs.Wounds.TryGetValue(part, out var wound))
            {
                bleed = wound.Bleed > limbs.MinBleed ? wound.Bleed : 0f;
                dressed = wound.Dressed > 0f;
            }

            int? minutes = limbs.Tourniquets.TryGetValue(part, out var worn) ? (int) worn.Time.TotalMinutes : null;
            if (bleed > 0f || dressed || minutes != null)
                care[part] = new LimbCareState(bleed, dressed, minutes);
        }

        return care;
    }

    private void OnLimbDamaged(Entity<BloodstreamComponent> ent, ref LimbDamagedEvent args)
    {
        if (_bloodstream.IsBleedingSuppressed(ent) || !_prototypes.TryIndex(ent.Comp.DamageBleedModifiers, out var modifiers))
            return;

        var bleed = DamageSpecifier.ApplyModifierSet(args.Damage, modifiers).GetTotal().Float();
        if (bleed <= 0f)
            return;

        var limbs = EnsureLimbs(ent);
        if (limbs.HitsSpent || limbs.HitTick != _timing.CurTick)
        {
            limbs.Hits.Clear();
            limbs.HitsSpent = false;
            limbs.HitTick = _timing.CurTick;
        }

        limbs.Hits.TryGetValue(args.Part, out var before);
        limbs.Hits[args.Part] = before + bleed;

        if (bleed < limbs.ReopenHitBleed
            || !limbs.Wounds.TryGetValue(args.Part, out var wound)
            || wound.Dressed <= 0f
            || !_random.Prob(limbs.ReopenHitChance))
        {
            return;
        }

        Reopen((ent, limbs), args.Part, wound);
        Refresh((ent, limbs));
    }

    private void OnPartDropped(Entity<BloodstreamComponent> ent, ref BodyPartDroppedEvent args)
    {
        if (TerminatingOrDeleted(ent) || !HasComp<TargetingComponent>(ent) || _body.GetTargetBodyPart(args.Part) is not { } part)
            return;

        var limbs = EnsureLimbs(ent);
        var limb = GetLimb(part);
        if (limb == part)
        {
            if (limbs.Tourniquets.TryGetValue(part, out var worn))
                _containers.TryRemoveFromContainer(worn.Item, true);

            foreach (var other in limbs.Wounds.Keys.ToArray())
            {
                if (other != part && GetLimb(other) == part)
                    limbs.Wounds.Remove(other);
            }
        }

        if (HasComp<BleedersClampedComponent>(args.Part) || limb is { } parent && parent != part && !HasPart(ent, parent))
        {
            limbs.Wounds.Remove(part);
        }
        else
        {
            var wound = GetWound(limbs, part == TargetBodyPart.Head ? TargetBodyPart.Torso : part);
            wound.Bleed += wound.Dressed + limbs.StumpBleed;
            wound.Dressed = 0f;
        }

        Refresh((ent, limbs));
    }

    private void OnPartAttached(Entity<LimbBleedingComponent> ent, ref BodyPartAttachedEvent args)
    {
        if (_body.GetTargetBodyPart(args.Part) is not { } part)
            return;

        ent.Comp.Wounds.Remove(part);
        Refresh(ent);
    }

    private void OnBleedChanged(Entity<LimbBleedingComponent> ent, ref BleedAmountChangedEvent args)
    {
        if (ent.Comp.Settling)
            return;

        if (args.Amount > 0f && Spread(ent.Comp, args.Amount))
            Refresh(ent);
        else
            Settle(ent.Comp, args.Total);
    }

    private void OnRejuvenate(Entity<LimbBleedingComponent> ent, ref RejuvenateEvent args)
    {
        ent.Comp.Wounds.Clear();
        foreach (var worn in ent.Comp.Tourniquets.Values.ToArray())
        {
            _containers.TryRemoveFromContainer(worn.Item, true);
        }

        Refresh(ent);
    }

    private void OnExamined(Entity<LimbBleedingComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || GetCare(ent) is not { } care)
            return;

        using (args.PushGroup(nameof(LimbBleedingComponent)))
        {
            PushParts(ent, args, "limb-examine-bleeding", care.Where(entry => entry.Value.Bleed > 0f).Select(entry => entry.Key), 3);
            PushParts(ent, args, "limb-examine-tourniquet", care.Where(entry => entry.Value.Tourniquet != null).Select(entry => entry.Key), 2);
            PushParts(ent, args, "limb-examine-dressed", care.Where(entry => entry.Value.Dressed).Select(entry => entry.Key), 1);
        }
    }

    private void PushParts(EntityUid uid, ExaminedEvent args, string text, IEnumerable<TargetBodyPart> parts, int priority)
    {
        var names = string.Join(", ", parts.Select(part => GetName(uid, part)));
        if (names.Length > 0)
            args.PushMarkup(Loc.GetString(text, ("parts", names)), priority);
    }

    private void CheckDressings(Entity<LimbBleedingComponent> ent)
    {
        var running = IsRunning(ent);
        var opened = false;
        foreach (var (part, wound) in ent.Comp.Wounds)
        {
            if (wound.Dressed <= 0f)
                continue;

            if (IsHealed(ent, part))
            {
                wound.Dressed = 0f;
            }
            else if (running && _random.Prob(ent.Comp.ReopenRunChance))
            {
                Reopen(ent, part, wound);
                opened = true;
            }
        }

        if (opened)
            Refresh(ent);
    }

    private void Reopen(Entity<LimbBleedingComponent> ent, TargetBodyPart part, LimbWound wound)
    {
        wound.Bleed += wound.Dressed * ent.Comp.ReopenShare;
        wound.Dressed = 0f;
        _popup.PopupEntity(Loc.GetString("limb-wound-reopened", ("part", GetName(ent, part))), ent, ent, PopupType.MediumCaution);
    }

    private bool IsRunning(EntityUid uid)
    {
        return TryComp<InputMoverComponent>(uid, out var mover)
            && mover.CanMove
            && mover.Sprinting
            && (mover.HeldMoveButtons & MoveButtons.AnyDirection) != 0
            && _states.IsAlive(uid);
    }

    private bool IsHealed(EntityUid uid, TargetBodyPart part)
    {
        var (type, symmetry) = _body.ConvertTargetBodyPart(part);
        foreach (var (id, comp) in _body.GetBodyChildrenOfType(uid, type, symmetry: symmetry))
        {
            return TryComp<DamageableComponent>(id, out var damage) && damage.TotalDamage <= comp.MinIntegrity;
        }

        return false;
    }

    private TargetBodyPart? PickWound(LimbBleedingComponent limbs, EntityUid user, bool closes)
    {
        if (TryComp<TargetingComponent>(user, out var targeting))
        {
            var chosen = targeting.Target == TargetBodyPart.Groin ? TargetBodyPart.Torso : targeting.Target;
            if (limbs.Wounds.TryGetValue(chosen, out var aimed) && GetSize(aimed, closes) > limbs.MinBleed)
                return chosen;
        }

        TargetBodyPart? worst = null;
        var most = limbs.MinBleed;
        foreach (var (part, wound) in limbs.Wounds)
        {
            var size = GetSize(wound, closes);
            if (size <= most)
                continue;

            most = size;
            worst = part;
        }

        return worst;
    }

    private bool Spread(LimbBleedingComponent limbs, float amount)
    {
        if (limbs.HitTick != _timing.CurTick || limbs.Hits.Count == 0)
            return false;

        limbs.HitsSpent = true;
        var total = limbs.Hits.Values.Sum();
        foreach (var (part, weight) in limbs.Hits)
        {
            GetWound(limbs, part).Bleed += amount * weight / total;
        }

        return true;
    }

    private static void Settle(LimbBleedingComponent limbs, float total)
    {
        var sum = limbs.Wounds.Values.Sum(wound => wound.Bleed);
        if (sum > 0f)
        {
            foreach (var wound in limbs.Wounds.Values)
            {
                wound.Bleed *= total / sum;
            }
        }
        else if (total > 0f)
        {
            GetWound(limbs, TargetBodyPart.Torso).Bleed = total;
        }
    }

    private static float GetSize(LimbWound wound, bool withDressed)
    {
        return wound.Bleed + wound.Held + (withDressed ? wound.Dressed : 0f);
    }

    private static LimbWound GetWound(LimbBleedingComponent limbs, TargetBodyPart part)
    {
        if (!limbs.Wounds.TryGetValue(part, out var wound))
            limbs.Wounds[part] = wound = new LimbWound();

        return wound;
    }
}
