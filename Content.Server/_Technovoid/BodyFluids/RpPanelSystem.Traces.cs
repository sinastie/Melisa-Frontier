using Content.Server._Technovoid.BodyFluids;
using Content.Shared._Technovoid.Consent;
using Content.Shared.Humanoid;
using Robust.Shared.Player;

namespace Content.Server._LuaM.RpPanel;

public sealed partial class RpPanelSystem
{
    [Dependency] private TechnovoidBodyFluidsSystem _fluids = default!;

    private const int TraceAmount = 4;

    private void LeaveTraces(EntityUid uid, Filter? privateFilter, EntityUid? partner)
    {
        if (partner is { } other && !MayAct(uid, other, ConsentGroup.Fluids))
            return;

        if (privateFilter != null || !IsAdult(uid) || !IsErpEnabled(uid) || _fluids.GetFluids(uid) is not { } fluids)
            return;

        _fluids.Spill(uid, CompOrNull<HumanoidAppearanceComponent>(uid)?.Sex switch
        {
            Sex.Male => fluids.Semen,
            Sex.Female => fluids.Lubricant,
            _ => null,
        }, TraceAmount);
    }
}
