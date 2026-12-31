using Content.Shared._LuaM.RpPanel;
using Content.Shared._LuaM.RpPanel.Requirements;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Technovoid.Toys;

[Serializable, NetSerializable]
public sealed partial class TechnovoidToyRequirement : RpRequirement
{
    [DataField(required: true)]
    public ProtoId<RpInteractionPrototype> Action;

    public override bool IsAvailable(EntityUid uid, IEntityManager entityManager)
    {
        return entityManager.System<SharedToySystem>().TryGetHeld(uid, Action, out _);
    }
}
