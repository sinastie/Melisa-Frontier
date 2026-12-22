using Content.Shared.Humanoid;
using Robust.Shared.Serialization;

namespace Content.Shared._LuaM.RpPanel.Requirements;

[Serializable, NetSerializable]
public sealed partial class SexRequirement : InvertableRpRequirement
{
    [DataField(required: true)]
    public Sex Sex;

    public override bool IsAvailable(EntityUid uid, IEntityManager entityManager)
    {
        if (!entityManager.TryGetComponent<HumanoidAppearanceComponent>(uid, out var humanoid))
            return false;

        var matches = humanoid.Sex == Sex;

        return Inverted ? !matches : matches;
    }
}
