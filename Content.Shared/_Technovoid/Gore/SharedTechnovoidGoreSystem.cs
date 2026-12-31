using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Robust.Shared.Timing;

namespace Content.Shared._Technovoid.Gore;

public abstract partial class SharedTechnovoidGoreSystem : EntitySystem
{
    [Dependency] protected IGameTiming Timing = default!;

    private const float StrongPierce = 20f;
    private const float BluntShare = 0.8f;
    private const float SlashShare = 1.2f;
    private const float PierceShare = 0.5f;
    private const float HeatShare = 0.8f;

    private EntityUid _pierced;
    private GameTick _piercedTick;
    private float _pierce;

    protected virtual bool Blasting => false;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BodyComponent, LimbHurtEvent>(OnLimbHurt);
    }

    protected virtual void OnHurt(Entity<BodyComponent> body, Entity<BodyPartComponent> part, in LimbHit hit, bool severed, bool broken)
    {
    }

    protected virtual void OnHealed(Entity<BodyComponent> body, Entity<BodyPartComponent> part)
    {
    }

    private void OnLimbHurt(Entity<BodyComponent> ent, ref LimbHurtEvent args)
    {
        if (Timing.ApplyingState)
        {
            args.Severed = false;
            return;
        }

        if (args.Delta is not { } delta || delta.GetTotal() <= FixedPoint2.Zero)
        {
            OnHealed(ent, args.Part);
            return;
        }

        var share = SharedBodySystem.GetPartDamageModifier(args.Part.Comp.PartType);
        var hit = new LimbHit(
            Read(delta, "Slash") / (share * SlashShare),
            Read(delta, "Piercing") / (share * PierceShare),
            Read(delta, "Blunt") / (share * BluntShare),
            (Read(delta, "Heat") + Read(delta, "Shock")) / (share * HeatShare));

        if (_pierced != args.Part.Owner || _piercedTick != Timing.CurTick)
            _pierce = 0f;

        _pierced = args.Part;
        _piercedTick = Timing.CurTick;
        _pierce += hit.Pierce;

        var wanted = args.Severed;
        args.Severed = wanted && CanTear(args.Part.Comp.PartType, hit);
        OnHurt(ent, args.Part, hit, args.Severed, wanted && !args.Severed && hit.IsBlunt);
    }

    private bool CanTear(BodyPartType type, in LimbHit hit)
    {
        if (Blasting || hit.IsSlash)
            return true;

        return !hit.IsBlunt && type switch
        {
            BodyPartType.Head => false,
            BodyPartType.Hand or BodyPartType.Foot => true,
            _ => _pierce >= StrongPierce,
        };
    }

    private static float Read(DamageSpecifier delta, string type)
    {
        return delta.DamageDict.TryGetValue(type, out var value) && value > FixedPoint2.Zero ? value.Float() : 0f;
    }
}

public readonly record struct LimbHit(float Slash, float Pierce, float Blunt, float Burn)
{
    public float Force => Slash + Pierce + Blunt;
    public bool IsSlash => Slash > 0f && Slash >= Pierce && Slash >= Blunt;
    public bool IsBlunt => Blunt > 0f && Blunt > Slash && Blunt >= Pierce;
}
