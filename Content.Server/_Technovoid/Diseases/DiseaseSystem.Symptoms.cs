using System.Linq;
using System.Numerics;
using Content.Server.Chat.Systems;
using Content.Server.Fluids.EntitySystems;
using Content.Server.Medical;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Bed.Sleep;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Drowsiness;
using Content.Shared.Drugs;
using Content.Shared.Drunk;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Jittering;
using Content.Shared.Light.Components;
using Content.Shared.Maps;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Speech.EntitySystems;
using Content.Shared.StatusEffect;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Technovoid.Diseases;

public sealed partial class DiseaseSystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private GunSystem _gun = default!;
    [Dependency] private HungerSystem _hunger = default!;
    [Dependency] private PuddleSystem _puddles = default!;
    [Dependency] private SharedDrunkSystem _drunk = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedJitteringSystem _jitter = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedStutteringSystem _stutter = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SleepingSystem _sleeping = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private StrainSystem _strains = default!;
    [Dependency] private TemperatureSystem _temperature = default!;
    [Dependency] private ThirstSystem _thirst = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private TileSystem _tiles = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private VomitSystem _vomit = default!;

    private static readonly ProtoId<ReagentPrototype> InkReagent = "TechnovoidInk";
    private static readonly SoundSpecifier JumpSound = new SoundPathSpecifier("/Audio/Effects/teleport_arrival.ogg");
    private const string DrowsyKey = "Drowsiness";
    private const string RainbowKey = "SeeingRainbows";
    private const int MaxPulled = 6;
    private const float BondNear = 5f;

    private readonly HashSet<Entity<ItemComponent>> _items = new();
    private readonly HashSet<Entity<PoweredLightComponent>> _lamps = new();

    private void RunSymptoms(Entity<TechnovoidDiseaseCarrierComponent> ent, ActiveDisease disease, TimeSpan now)
    {
        foreach (var symptom in disease.Symptoms.ToArray())
        {
            if (!symptom.IsActive(disease.Stage) || !ent.Comp.Diseases.Contains(disease))
                continue;

            if (symptom is HeatSymptom heat)
            {
                Warm(ent, heat, disease.Force);
                continue;
            }

            if (!disease.Next.TryGetValue(symptom, out var next))
            {
                disease.Next[symptom] = now + TimeSpan.FromSeconds(symptom.Every * _random.NextFloat(0.1f, 0.9f));
                continue;
            }

            if (now < next)
                continue;

            disease.Next[symptom] = now + TimeSpan.FromSeconds(symptom.Every * _random.NextFloat(0.6f, 1.4f) / MathF.Max(0.35f, disease.Force));
            if (symptom.Relief is { } relief && HasReagent(ent, relief))
                continue;

            if (!Run(ent, disease, symptom))
                continue;

            if (symptom.Spread > 0f)
                Exhale(ent, disease, symptom.Spread, CoughChance);
        }
    }

    private bool Run(Entity<TechnovoidDiseaseCarrierComponent> ent, ActiveDisease disease, DiseaseSymptom symptom)
    {
        var asleep = HasComp<SleepingComponent>(ent);
        switch (symptom)
        {
            case EmoteSymptom emote:
                if (asleep)
                    return false;
                _chat.TryEmoteWithChat(ent, emote.Emote, ignoreActionBlocker: true, forceEmote: true);
                return true;
            case LineSymptom line:
                _popup.PopupEntity(line.Texts is { } texts ? _random.Pick(texts) : Loc.GetString($"{line.Line}-{_random.Next(1, line.Count + 1)}"), ent, ent, PopupType.Medium);
                return true;
            case SoundSymptom sound:
                if (sound.Moving && (!TryComp<PhysicsComponent>(ent, out var body) || body.LinearVelocity.LengthSquared() < 0.2f))
                    return false;
                _audio.PlayPvs(sound.Sound, ent);
                return true;
            case HarmSymptom harm:
                return Harm(ent, disease, harm);
            case MendSymptom mend:
                _damage.TryChangeDamage(ent, mend.Damage * disease.Force, true, false);
                return true;
            case StatusSymptom status:
                ApplyStatus(ent, status, TimeSpan.FromSeconds(status.Time * MathF.Max(0.5f, disease.Force)));
                return true;
            case VomitSymptom:
                _vomit.Vomit(ent);
                return true;
            case DropSymptom:
                if (!_hands.TryDrop(ent.Owner))
                    return false;
                Tell(ent, "technovoid-disease-drop");
                return true;
            case FallSymptom fall:
                _stun.TryParalyze(ent, TimeSpan.FromSeconds(fall.Time), true);
                return true;
            case SleepSymptom:
                return !asleep && _sleeping.TrySleeping(ent.Owner);
            case NeedSymptom need:
                if (need.Hunger != 0f)
                    _hunger.ModifyHunger(ent, -need.Hunger);
                if (need.Thirst != 0f && TryComp<ThirstComponent>(ent, out var thirst))
                    _thirst.ModifyThirst(ent, thirst, -need.Thirst);
                return true;
            case BleedSymptom bleed:
                return Bleed(ent, bleed);
            case LampSymptom lamp:
                return Blink(ent, lamp.Range);
            case PullSymptom pull:
                return Pull(ent, pull);
            case WarmthSymptom warmth:
                _panel.WarmTo(ent, warmth.Floor * disease.Force);
                return true;
            case JumpSymptom jump:
                return Jump(ent, jump.Range);
            case ShotSymptom shot:
                Shoot(ent, shot);
                return true;
            case BlotSymptom blot:
                return Blot(ent, blot);
            case EmbraceSymptom embrace:
                return StartEmbrace(ent, disease, embrace);
            case BondSymptom:
                return FeelPartner(ent, disease);
            case MutateSymptom:
                Reshape(ent, disease);
                return true;
            case CrumbleSymptom crumble:
                return Crumble(ent, crumble.Range);
        }

        return false;
    }

    private void Warm(EntityUid uid, HeatSymptom heat, float force)
    {
        if (!TryComp<TemperatureComponent>(uid, out var temperature))
            return;

        var gap = heat.Target - temperature.CurrentTemperature;
        if (heat.Target > 310f ? gap <= 0f : gap >= 0f)
            return;

        _temperature.ChangeHeat(uid, gap * heat.Pull * force * _temperature.GetHeatCapacity(uid, temperature), true, temperature);
    }

    private bool Harm(EntityUid uid, ActiveDisease disease, HarmSymptom harm)
    {
        if (!TryComp<DamageableComponent>(uid, out var damageable))
            return false;

        var cap = disease.Proto.Hard && disease.Age >= HardMinutes ? harm.HardCap : harm.Cap;
        if (damageable.TotalDamage >= cap)
            return false;

        _damage.TryChangeDamage(uid, harm.Damage * disease.Force, true, false);
        return true;
    }

    private void ApplyStatus(EntityUid uid, StatusSymptom symptom, TimeSpan time)
    {
        switch (symptom.Status)
        {
            case DiseaseStatus.Drowsy:
                _status.TryAddStatusEffect<DrowsinessComponent>(uid, DrowsyKey, time, false);
                break;
            case DiseaseStatus.Rainbow:
                _status.TryAddStatusEffect<SeeingRainbowsComponent>(uid, RainbowKey, time, false);
                break;
            case DiseaseStatus.Stutter:
                _stutter.DoStutter(uid, time, true);
                break;
            case DiseaseStatus.Slur:
                _drunk.TryApplyDrunkenness(uid, (float) time.TotalSeconds);
                break;
            case DiseaseStatus.Jitter:
                _jitter.DoJitter(uid, time, true, 6f, 5f);
                break;
        }
    }

    private bool Bleed(EntityUid uid, BleedSymptom bleed)
    {
        if (_bloodstream.GetBloodLevelPercentage(uid) <= bleed.Floor)
            return false;

        if (bleed.Bleed != 0f)
            _bloodstream.TryModifyBleedAmount(uid, bleed.Bleed);
        if (bleed.Blood != 0f)
            _bloodstream.TryModifyBloodLevel(uid, -bleed.Blood);

        return true;
    }

    private bool Blink(EntityUid uid, float range)
    {
        _lamps.Clear();
        _lookup.GetEntitiesInRange(Transform(uid).Coordinates, range, _lamps);
        foreach (var lamp in _lamps)
        {
            if (HasComp<BlinkingPoweredLightComponent>(lamp))
                continue;

            var blinking = AddComp<BlinkingPoweredLightComponent>(lamp);
            blinking.StopBlinkingTime = _timing.CurTime + TimeSpan.FromSeconds(_random.NextFloat(1.5f, 4f));
            Dirty(lamp, blinking);
            return true;
        }

        return false;
    }

    private bool Pull(EntityUid uid, PullSymptom pull)
    {
        _items.Clear();
        _lookup.GetEntitiesInRange(Transform(uid).Coordinates, pull.Range, _items, LookupFlags.Dynamic | LookupFlags.Sundries);
        var center = _transform.GetWorldPosition(uid);
        var moved = 0;
        foreach (var item in _items)
        {
            var delta = center - _transform.GetWorldPosition(item);
            var distance = delta.Length();
            if (distance < 0.1f || Transform(item).Anchored || !_interaction.InRangeUnobstructed(uid, item.Owner, pull.Range))
                continue;

            var inward = delta / distance;
            var direction = pull.Pull switch
            {
                DiseasePull.Shiver => _random.NextAngle().ToVec() * 0.3f,
                DiseasePull.Inward => inward * MathF.Max(0.3f, distance - 0.8f),
                DiseasePull.Swirl => new Vector2(-inward.Y, inward.X) * 1.6f + inward * (distance - 1.6f),
                _ => -inward * pull.Range,
            };
            _throwing.TryThrow(item, direction, pull.Speed, recoil: false, playSound: false);
            if (++moved >= MaxPulled)
                break;
        }

        return moved > 0;
    }

    private bool Jump(EntityUid uid, float range)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var map) || xform.Anchored)
            return false;

        var origin = _map.TileIndicesFor(grid, map, xform.Coordinates);
        for (var i = 0; i < 12; i++)
        {
            var offset = _random.NextAngle().ToVec() * _random.NextFloat(1f, range);
            var indices = origin + new Vector2i((int) MathF.Round(offset.X), (int) MathF.Round(offset.Y));
            var tile = _map.GetTileRef(grid, map, indices);
            if (indices == origin || tile.Tile.IsEmpty || _turf.IsTileBlocked(tile, CollisionGroup.MobMask))
                continue;

            _audio.PlayPvs(JumpSound, uid, AudioParams.Default.WithVolume(-4f));
            _transform.SetCoordinates(uid, _map.GridTileToLocal(grid, map, indices));
            Tell(uid, "technovoid-disease-jump");
            return true;
        }

        return false;
    }

    private void Shoot(EntityUid uid, ShotSymptom shot)
    {
        var xform = Transform(uid);
        var direction = _transform.GetWorldRotation(xform).ToWorldVec();
        var bullet = Spawn(shot.Projectile, _transform.GetMapCoordinates(uid, xform).Offset(direction * 0.6f));
        _gun.ShootProjectile(bullet, direction, Vector2.Zero, uid, uid, shot.Speed);
    }

    private bool Blot(EntityUid uid, BlotSymptom blot)
    {
        if (blot.Seed > 0f && _random.Prob(blot.Seed) && _strains.TryBring(uid, StrainSystem.InkStrain))
            return true;

        return _puddles.TrySpillAt(Transform(uid).Coordinates, new Solution(InkReagent.Id, FixedPoint2.New(3)), out _, false);
    }

    private void Bond(EntityUid uid, ActiveDisease disease, EntityUid partner)
    {
        disease.Partner = partner;
        if (!TryComp<TechnovoidDiseaseCarrierComponent>(partner, out var other))
            return;

        foreach (var pair in other.Diseases)
        {
            if (pair.Proto.ID == disease.Proto.ID)
                pair.Partner ??= uid;
        }
    }

    private bool FeelPartner(EntityUid uid, ActiveDisease disease)
    {
        if (disease.Partner is not { } partner || TerminatingOrDeleted(partner))
            return false;

        var here = _transform.GetMapCoordinates(uid);
        var there = _transform.GetMapCoordinates(partner);
        if (here.MapId != there.MapId)
        {
            Tell(uid, "technovoid-bond-lost");
            return true;
        }

        var delta = there.Position - here.Position;
        if (delta.Length() <= BondNear)
        {
            Tell(uid, "technovoid-bond-near");
            return true;
        }

        var side = delta.ToWorldAngle().GetCardinalDir().ToString().ToLowerInvariant();
        _popup.PopupEntity(Loc.GetString($"technovoid-bond-{side}"), uid, uid);
        return true;
    }

    private void Reshape(EntityUid uid, ActiveDisease disease)
    {
        disease.Strain = _random.Next(1000, 9999);
        var pool = disease.Proto.Symptoms.Where(symptom => symptom is not MutateSymptom && !disease.Symptoms.Contains(symptom)).ToList();
        var old = disease.Symptoms.Where(symptom => symptom is not MutateSymptom).ToList();
        if (disease.Proto.Rolls > 0 && pool.Count > 0 && old.Count > 0)
        {
            disease.Symptoms.Remove(_random.Pick(old));
            disease.Symptoms.Add(_random.Pick(pool));
        }

        if (TryComp<TechnovoidDiseaseCarrierComponent>(uid, out var carrier))
            Stain((uid, carrier));

        Tell(uid, "technovoid-disease-reshape");
    }

    private bool Crumble(EntityUid uid, float range)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var map))
            return false;

        var origin = _map.TileIndicesFor(grid, map, xform.Coordinates);
        var reach = (int) MathF.Ceiling(range);
        var tile = _map.GetTileRef(grid, map, origin + new Vector2i(_random.Next(-reach, reach + 1), _random.Next(-reach, reach + 1)));
        return !tile.Tile.IsEmpty && _strains.Wear(tile);
    }
}
