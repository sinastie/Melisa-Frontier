using Content.Server._Technovoid.Diseases;
using Content.Shared._LuaM.RpPanel;
using Content.Shared._Technovoid.Diseases;
using Robust.Shared.Player;

namespace Content.Server._LuaM.RpPanel;

public sealed partial class RpPanelSystem
{
    [Dependency] private DiseaseSystem _diseases = default!;

    private const string KissMark = "Kiss";
    private const float KeenGain = 6f;

    private static readonly HashSet<string> IntimateCategories = new() { "Intimacy", "TechnovoidToys" };

    public bool AllowsAdultDisease(EntityUid uid)
    {
        return WhyNoDisease(uid, false) == null;
    }

    public bool AllowsDarkDisease(EntityUid uid)
    {
        return WhyNoDisease(uid, true) == null;
    }

    public LocId? WhyNoDisease(EntityUid uid, bool dark)
    {
        if (!IsAdult(uid))
            return "technovoid-refusal-young";

        if (!TryComp<ActorComponent>(uid, out var actor) || !IsErpEnabled(uid))
            return "technovoid-refusal-erp";

        if (dark && !_netCfg.GetClientCVar(actor.PlayerSession.Channel, DiseaseCVars.DarkConsent))
            return "technovoid-refusal-dark";

        return null;
    }

    public bool IsSpent(EntityUid uid)
    {
        return TryComp<RpArousalComponent>(uid, out var arousal) && _timing.CurTime < arousal.RestUntil;
    }

    public void Overwhelm(EntityUid uid, float gain)
    {
        if (AllowsDarkDisease(uid))
            AddArousal(uid, gain, Filter.Entities(uid));
    }

    public void WarmTo(EntityUid uid, float level)
    {
        if (AllowsAdultDisease(uid) && GetCurrentArousal(uid) < level)
            SetArousalLevel(uid, level);
    }

    private void SpreadDiseases(EntityUid user, EntityUid target, RpInteraction interaction)
    {
        if (user == target || !(interaction.Erp ? CanErp(user, target) : IsWilling(user, target)))
            return;

        if (interaction.ID.Contains(KissMark))
            _diseases.SpreadIntimacy(user, target, DiseaseWay.Kiss);

        if (!interaction.Erp)
            return;

        if (IntimateCategories.Contains(interaction.Category.ID))
            _diseases.SpreadIntimacy(user, target, DiseaseWay.Intimacy);

        if (_diseases.IsKeen(target))
            AddArousal(target, KeenGain, null, false);
    }
}
