using Content.Shared._Technovoid.Diseases;
using Content.Shared.EntityEffects;
using JetBrains.Annotations;
using Robust.Shared.Prototypes;

namespace Content.Server._Technovoid.Diseases;

[UsedImplicitly]
public sealed partial class TechnovoidTreatDisease : EntityEffect
{
    [DataField(required: true)]
    public DiseaseKind Kind;

    [DataField]
    public float Power = 0.06f;

    [DataField]
    public ProtoId<TechnovoidDiseasePrototype>? Only;

    protected override string? ReagentEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
    {
        return Loc.GetString("reagent-effect-guidebook-technovoid-treat", ("chance", Probability), ("kind", Loc.GetString($"technovoid-kind-{Kind.ToString().ToLowerInvariant()}")));
    }

    public override void Effect(EntityEffectBaseArgs args)
    {
        var scale = args is EntityEffectReagentArgs reagent ? reagent.Scale.Float() : 1f;
        args.EntityManager.System<DiseaseSystem>().Treat(args.TargetEntity, Kind, Power * scale, Only);
    }
}

[UsedImplicitly]
public sealed partial class TechnovoidBoostImmunity : EntityEffect
{
    [DataField]
    public float Seconds = 60f;

    protected override string? ReagentEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
    {
        return Loc.GetString("reagent-effect-guidebook-technovoid-boost", ("chance", Probability));
    }

    public override void Effect(EntityEffectBaseArgs args)
    {
        args.EntityManager.System<DiseaseSystem>().Boost(args.TargetEntity, TimeSpan.FromSeconds(Seconds));
    }
}
