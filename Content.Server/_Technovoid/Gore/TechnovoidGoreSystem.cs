using System.Linq;
using System.Numerics;
using Content.Server._Technovoid.Breach;
using Content.Server.Body.Components;
using Content.Server.Fluids.EntitySystems;
using Content.Shared._Shitmed.Body.Events;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._Technovoid.Gore;
using Content.Shared._Technovoid.HitLocation;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Mobs.Systems;
using Content.Shared.Rejuvenate;
using Content.Shared.Throwing;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.Gore;

public sealed partial class TechnovoidGoreSystem : SharedTechnovoidGoreSystem
{
    [Dependency] private BreachSystem _breach = default!;
    [Dependency] private HitLocationSystem _hits = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private PuddleSystem _puddles = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ThrowingSystem _throwing = default!;

    private const int MaxMarks = 48;
    private const float MinPierce = 3f;
    private const float ExitPierce = 15f;
    private const float MinSlash = 4f;
    private const float MinBlunt = 6f;
    private const float MinBurn = 5f;
    private const float CraterHit = 20f;
    private const float HeadCrater = 90f;
    private const float TorsoCrater = 120f;
    private const float HalfHit = 120f;
    private const float DamagePerMark = 5f;
    private const byte NeckLine = 235;
    private const byte JointLine = 20;
    private static readonly SoundSpecifier TearSound = new SoundCollectionSpecifier("gib", AudioParams.Default.WithVolume(-4f).WithVariation(0.15f));

    private readonly List<Flight> _flights = new();
    private readonly List<(EntityUid Body, Cut Cut)> _halves = new();
    private readonly List<(EntityUid Body, WoundMark Mark)> _craters = new();
    private Cut? _cut;

    private readonly record struct Cut(EntityUid Body, GameTick Tick, Vector2 Direction, byte Turn, byte Power, bool Clean, bool Blast);

    private readonly record struct Flight(EntityUid Part, EntityUid Body, Vector2 Direction, float Speed);

    protected override bool Blasting => _breach.Blast != null;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BodyComponent, BodyPartDroppedEvent>(OnPartDropped);
        SubscribeLocalEvent<TechnovoidWoundsComponent, BodyPartAddedEvent>(OnPartAdded);
        SubscribeLocalEvent<TechnovoidWoundsComponent, RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<TechnovoidLimbChunkComponent, LandEvent>(OnLand);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        for (var i = 0; i < _halves.Count; i++)
        {
            Halve(_halves[i].Body, _halves[i].Cut);
        }

        _halves.Clear();
        foreach (var (body, crater) in _craters)
        {
            BreakHead(body, crater);
        }

        _craters.Clear();
        for (var i = 0; i < _flights.Count; i++)
        {
            Launch(_flights[i]);
        }

        _flights.Clear();
    }

    protected override void OnHealed(Entity<BodyComponent> body, Entity<BodyPartComponent> part)
    {
        if (!TryComp<TechnovoidWoundsComponent>(body, out var wounds) || _body.GetTargetBodyPart(part) is not { } target)
            return;

        var total = GetDamage(part);
        var excess = wounds.Marks.Count(mark => mark.Part == target && !mark.Heavy) - (int) MathF.Ceiling(total / DamagePerMark);
        var removed = wounds.Marks.RemoveAll(mark => mark.Part == target
            && (mark.Heavy ? total <= 0f && mark.Kind is (WoundKind.Crater or WoundKind.Break) : excess-- > 0));
        if (removed > 0)
            Dirty(body, wounds);
    }

    protected override void OnHurt(Entity<BodyComponent> body, Entity<BodyPartComponent> part, in LimbHit hit, bool severed, bool broken)
    {
        if (TerminatingOrDeleted(body) || !HasComp<HumanoidAppearanceComponent>(body) || _body.GetTargetBodyPart(part) is not { } target)
            return;

        var blast = Blasting;
        var direction = GetDirection(body);
        var turn = GetTurn(body, direction);
        var force = hit.Force * (blast ? 2f : 1f);
        var cut = new Cut(body, Timing.CurTick, direction, turn, ToByte(force), hit.IsSlash && !blast, blast);
        if (severed)
        {
            _cut = cut;
            return;
        }

        var marks = new List<WoundMark>();
        var along = ToByte(_random.NextFloat(38f, 217f));
        if (hit.Pierce >= MinPierce)
        {
            marks.Add(Mark(WoundKind.Hole, target, turn, along, hit.Pierce));
            if (hit.Pierce >= ExitPierce && !blast)
                marks.Add(Mark(WoundKind.Hole, target, (byte) (turn + 128), ToByte(along + _random.NextFloat(-25f, 25f)), hit.Pierce));
        }

        if (hit.Slash >= MinSlash)
            marks.Add(Mark(WoundKind.Slash, target, turn, along, hit.Slash));

        if (hit.Blunt >= MinBlunt && !blast)
            marks.Add(Mark(WoundKind.Bruise, target, turn, along, hit.Blunt));

        if (hit.Burn >= MinBurn || blast && hit.Force >= MinBlunt)
            marks.Add(Mark(WoundKind.Burn, target, turn, along, hit.Burn + (blast ? hit.Force : 0f)));

        var total = GetDamage(part);
        var strongest = MathF.Max(hit.Pierce, hit.Blunt);
        if (broken && part.Comp.PartType is not (BodyPartType.Head or BodyPartType.Torso))
            marks.Add(Mark(WoundKind.Break, target, turn, ToByte(_random.NextFloat(64f, 166f)), hit.Blunt));

        var crater = Mark(WoundKind.Crater, target, turn, ToByte(_random.NextFloat(77f, 153f)), hit.IsBlunt ? 10f : strongest);
        if (strongest >= CraterHit && part.Comp.PartType == BodyPartType.Head && total >= HeadCrater)
            _craters.Add((body, crater));
        else if (hit.Pierce >= CraterHit && part.Comp.PartType == BodyPartType.Torso && total >= TorsoCrater)
            marks.Add(crater);

        if (marks.Count == 0 && force < HalfHit)
            return;

        var wounds = EnsureWounds(body);
        foreach (var mark in marks)
        {
            if (mark.Heavy && wounds.Marks.Any(other => other.Kind == mark.Kind && other.Part == mark.Part))
                continue;

            wounds.Marks.Add(mark);
            if (mark.Heavy)
                wounds.Torn = Timing.CurTime;
        }

        while (wounds.Marks.Count > MaxMarks)
        {
            var oldest = wounds.Marks.FindIndex(mark => !mark.Heavy);
            if (oldest < 0)
                break;

            wounds.Marks.RemoveAt(oldest);
        }

        if (part.Comp.PartType == BodyPartType.Torso && force >= HalfHit && !hit.IsBlunt && wounds.Marks.All(mark => mark.Kind != WoundKind.Half))
            _halves.Add((body, cut));

        Dirty(body, wounds);
    }

    private void BreakHead(EntityUid body, WoundMark crater)
    {
        if (TerminatingOrDeleted(body) || !_mobs.IsDead(body) || !_body.GetBodyChildrenOfType(body, BodyPartType.Head).Any())
            return;

        var wounds = EnsureWounds(body);
        if (wounds.Marks.Any(mark => mark.Kind == WoundKind.Crater && mark.Part == TargetBodyPart.Head))
            return;

        wounds.Marks.Add(crater);
        wounds.Torn = Timing.CurTime;
        Dirty(body, wounds);
    }

    private void Halve(EntityUid body, Cut cut)
    {
        if (TerminatingOrDeleted(body) || !HasComp<BodyComponent>(body))
            return;

        var legs = _body.GetBodyChildrenOfType(body, BodyPartType.Leg).ToArray();
        if (legs.Length == 0)
            return;

        var wounds = EnsureWounds(body);
        wounds.Marks.Add(Mark(WoundKind.Half, TargetBodyPart.Torso, cut.Turn, 190, cut.Power));
        wounds.Torn = Timing.CurTime;
        Dirty(body, wounds);
        _cut = cut with { Tick = Timing.CurTick };
        foreach (var leg in legs)
        {
            var amputate = new AmputateAttemptEvent(leg.Id);
            RaiseLocalEvent(leg.Id, ref amputate);
        }
    }

    private void OnPartDropped(Entity<BodyComponent> ent, ref BodyPartDroppedEvent args)
    {
        if (TerminatingOrDeleted(ent) || !HasComp<HumanoidAppearanceComponent>(ent) || _body.GetTargetBodyPart(args.Part) is not { } target
            || target == TargetBodyPart.Torso)
        {
            return;
        }

        var cut = _cut is { } last && last.Body == ent.Owner && last.Tick == Timing.CurTick ? last : (Cut?) null;
        var wounds = EnsureWounds(ent);
        var carried = wounds.Marks.Where(mark => mark.Part == target && mark.Kind != WoundKind.Stump).ToList();
        var child = GetChild(target);
        wounds.Marks.RemoveAll(mark => mark.Part == target || mark.Kind == WoundKind.Stump && mark.Part == child);

        var parent = GetParent(target);
        var torn = wounds.Marks.Any(mark => mark.Kind == WoundKind.Half && target >= TargetBodyPart.LeftLeg
            || mark.Kind == WoundKind.Stump && mark.Part == parent);
        var stump = cut is { } made
            ? Mark(WoundKind.Stump, target, made.Turn, target == TargetBodyPart.Head ? NeckLine : ToByte(_random.NextFloat(51f, 191f)), made.Clean ? 0f : made.Power)
            : Mark(WoundKind.Stump, target, 0, target == TargetBodyPart.Head ? NeckLine : JointLine, 0f) with { Tilt = 0 };
        if (torn)
            carried.Add(stump with { Along = 0 });
        else
        {
            carried.Add(stump);
            wounds.Marks.Add(stump);
        }

        var chunk = EnsureComp<TechnovoidLimbChunkComponent>(args.Part);
        chunk.Body = GetNetEntity(ent);
        chunk.Part = target;
        chunk.Marks = carried;
        chunk.Blood = wounds.Blood;
        if (cut is { } tear)
        {
            wounds.Torn = Timing.CurTime;
            chunk.Torn = Timing.CurTime;
            chunk.Leak = target is TargetBodyPart.Head || child != null ? 5f : 2f;
            var turned = new Angle(tear.Blast ? _random.NextFloat(-0.6f, 0.6f) : _random.NextFloat(-0.35f, 0.35f)).RotateVec(tear.Direction);
            _flights.Add(new Flight(args.Part, ent, turned, GetSpeed(tear)));
            if (!torn)
            {
                _audio.PlayPvs(TearSound, ent);
                RaiseNetworkEvent(
                    new TechnovoidBloodSprayEvent(GetNetEntity(ent), new Angle(tear.Direction), 1f, false, true, wounds.Blood),
                    Filter.Pvs(ent, entityManager: EntityManager));
            }
        }

        Dirty(args.Part, chunk);
        Dirty(ent, wounds);
    }

    private void Launch(Flight flight)
    {
        if (TerminatingOrDeleted(flight.Part) || TerminatingOrDeleted(flight.Body)
            || _containers.IsEntityInContainer(flight.Part) || _containers.IsEntityInContainer(flight.Body))
        {
            return;
        }

        _transform.SetMapCoordinates(flight.Part, _transform.GetMapCoordinates(flight.Body));
        _throwing.TryThrow(flight.Part, flight.Direction * (flight.Speed * _random.NextFloat(0.4f, 0.65f)), flight.Speed * 1.6f,
            pushbackRatio: 0f, recoil: false, animated: false, playSound: false, doSpin: false);
    }

    private void OnPartAdded(Entity<TechnovoidWoundsComponent> ent, ref BodyPartAddedEvent args)
    {
        RemComp<TechnovoidLimbChunkComponent>(args.Part);
        if (_body.GetTargetBodyPart(args.Part) is not { } target)
            return;

        var leg = target >= TargetBodyPart.LeftLeg;
        if (ent.Comp.Marks.RemoveAll(mark => mark.Part == target || leg && mark.Kind == WoundKind.Half) > 0)
            Dirty(ent);
    }

    private void OnRejuvenate(Entity<TechnovoidWoundsComponent> ent, ref RejuvenateEvent args)
    {
        ent.Comp.Marks.Clear();
        Dirty(ent);
    }

    private void OnLand(Entity<TechnovoidLimbChunkComponent> ent, ref LandEvent args)
    {
        if (ent.Comp.Leak <= 0f)
            return;

        var blood = new Solution(ent.Comp.Blood, FixedPoint2.New(ent.Comp.Leak));
        ent.Comp.Leak = 0f;
        _puddles.TrySpillAt(ent.Owner, blood, out _, sound: false);
    }

    private TechnovoidWoundsComponent EnsureWounds(EntityUid body)
    {
        if (EnsureComp<TechnovoidWoundsComponent>(body, out var wounds))
            return wounds;

        if (TryComp<BloodstreamComponent>(body, out var bloodstream))
            wounds.Blood = bloodstream.BloodReagent;

        return wounds;
    }

    private WoundMark Mark(WoundKind kind, TargetBodyPart part, byte turn, byte along, float power)
    {
        return new WoundMark(kind, part, turn, along, ToByte(power), (sbyte) _random.Next(-100, 101), (ushort) _random.Next(ushort.MaxValue));
    }

    private Vector2 GetDirection(EntityUid body)
    {
        if (_breach.Blast is { } blast)
        {
            var away = _transform.GetWorldPosition(body) - blast.Position;
            if (away.LengthSquared() > 0.0001f)
                return Vector2.Normalize(away);
        }
        else if (_hits.TryGetDirection(body, out var direction))
        {
            return direction;
        }

        return _random.NextAngle().ToVec();
    }

    private byte GetTurn(EntityUid body, Vector2 direction)
    {
        var entry = (-_transform.GetWorldRotation(body)).RotateVec(-direction);
        var turn = MathF.Atan2(entry.X, -entry.Y) / MathF.Tau * 256f;
        return (byte) ((int) MathF.Round(turn) & 255);
    }

    private float GetDamage(EntityUid part)
    {
        return CompOrNull<DamageableComponent>(part)?.TotalDamage.Float() ?? 0f;
    }

    private static float GetSpeed(in Cut cut)
    {
        return cut.Clean ? 1.7f : Math.Clamp((cut.Blast ? 2.5f : 1.2f) + cut.Power / 32f, 1.5f, 6f);
    }

    private static byte ToByte(float value)
    {
        return (byte) Math.Clamp(MathF.Round(value), 0f, 255f);
    }

    private static TargetBodyPart? GetChild(TargetBodyPart part)
    {
        return part switch
        {
            TargetBodyPart.LeftArm => TargetBodyPart.LeftHand,
            TargetBodyPart.RightArm => TargetBodyPart.RightHand,
            TargetBodyPart.LeftLeg => TargetBodyPart.LeftFoot,
            TargetBodyPart.RightLeg => TargetBodyPart.RightFoot,
            _ => null,
        };
    }

    private static TargetBodyPart? GetParent(TargetBodyPart part)
    {
        return part switch
        {
            TargetBodyPart.LeftHand => TargetBodyPart.LeftArm,
            TargetBodyPart.RightHand => TargetBodyPart.RightArm,
            TargetBodyPart.LeftFoot => TargetBodyPart.LeftLeg,
            TargetBodyPart.RightFoot => TargetBodyPart.RightLeg,
            _ => null,
        };
    }
}
