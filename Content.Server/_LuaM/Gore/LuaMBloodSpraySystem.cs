using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._LuaM.Gore;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Content.Shared._Technovoid.Gore;

namespace Content.Server._LuaM.Gore;

public sealed partial class LuaMBloodSpraySystem : EntitySystem
{
    private const float MinWounding = 4f;
    private const float BluntShare = 0.4f;
    private const float PierceFloor = 0.55f;
    private const float PierceScale = 0.5f;
    private const float PierceFull = 20f;
    private const float HitFull = 25f;
    private const float MinHit = 0.15f;
    private const float MaxHit = 1.1f;
    private const float ArterySlash = 8f;
    private const float ArteryChance = 0.25f;
    private const float ArteryBlood = 0.35f;
    private const float DryPower = 0.3f;
    private const int BurstBudget = 2;
    private static readonly TimeSpan BurstWindow = TimeSpan.FromSeconds(1.5);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly Dictionary<EntityUid, Burst> _bursts = new();

    public override void Initialize()
    {
        base.Initialize();
        // -- Пара Bloodstream + DamageChanged уже занята BloodstreamSystem, поэтому слушаем Damageable
        SubscribeLocalEvent<DamageableComponent, DamageChangedEvent>(OnDamageChanged);
    }

    private void OnDamageChanged(Entity<DamageableComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || args.DamageDelta is not { } delta || !TryComp(ent, out BloodstreamComponent? bloodstream))
            return;

        var body = new Entity<BloodstreamComponent>(ent, bloodstream);

        var slash = Damage(delta, "Slash");
        var piercing = Damage(delta, "Piercing");
        var blunt = Damage(delta, "Blunt") * BluntShare;
        var wounding = slash + piercing + blunt;
        if (wounding < MinWounding)
            return;

        var blood = GetBloodShare(body);
        if (blood <= 0f || !TakeBurst(body))
            return;

        var through = args.Origin != null && piercing > slash + blunt;
        var power = through
            ? PierceFloor + PierceScale * MathF.Min(1f, wounding / PierceFull)
            : Math.Clamp(wounding / HitFull, MinHit, MaxHit);
        power *= DryPower + (1f - DryPower) * blood;
        var artery = slash >= ArterySlash && blood > ArteryBlood && _random.Prob(ArteryChance);
        RaiseNetworkEvent(
            new TechnovoidBloodSprayEvent(GetNetEntity(ent), GetHitAngle(body, args.Origin), power, through, artery, bloodstream.BloodReagent),
            Filter.Pvs(ent, entityManager: EntityManager));
    }

    private static float Damage(DamageSpecifier delta, string type)
    {
        return delta.DamageDict.TryGetValue(type, out var value) && value > FixedPoint2.Zero ? value.Float() : 0f;
    }

    // -- Автоматический огонь не превращает тело в фонтан: не больше двух брызг за полторы секунды
    private bool TakeBurst(EntityUid body)
    {
        var now = _timing.CurTime;
        if (_bursts.Count > 256)
        {
            foreach (var (uid, old) in _bursts)
            {
                if (now - old.Start > BurstWindow)
                    _bursts.Remove(uid);
            }
        }

        if (!_bursts.TryGetValue(body, out var burst) || now - burst.Start > BurstWindow)
            burst = new Burst(now, 0);

        if (burst.Count >= BurstBudget)
            return false;

        _bursts[body] = burst with { Count = burst.Count + 1 };
        return true;
    }

    private float GetBloodShare(Entity<BloodstreamComponent> body)
    {
        return _solutions.ResolveSolution(body.Owner, body.Comp.BloodSolutionName, ref body.Comp.BloodSolution, out var solution)
            ? BloodstreamSystem.GetVisibleShare(solution.Volume)
            : 0f;
    }

    // -- Линия удара: от нападающего к телу; если её нет — случайное направление
    private Angle GetHitAngle(EntityUid body, EntityUid? origin)
    {
        if (origin is { } source && source != body && !TerminatingOrDeleted(source))
        {
            var from = _transform.GetMapCoordinates(source);
            var to = _transform.GetMapCoordinates(body);
            var away = to.Position - from.Position;
            if (from.MapId == to.MapId && away.LengthSquared() > 0.01f)
                return new Angle(away);
        }

        return _random.NextAngle();
    }

    private readonly record struct Burst(TimeSpan Start, int Count);
}
