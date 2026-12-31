using System.Linq;
using Content.Server._Technovoid.Toys;
using Content.Shared._LuaM.RpPanel;
using Content.Shared._Technovoid.Consent;
using Content.Shared.Bed.Sleep;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server._LuaM.RpPanel;

public sealed partial class RpPanelSystem
{
    [Dependency] private ToySystem _toys = default!;

    private const float ThrillLineChance = 0.3f;

    public bool IsWilling(EntityUid user, EntityUid target)
    {
        return CanErp(user, target) && MayAct(user, target, ConsentGroup.Toys);
    }

    public bool AllowsToy(EntityUid user, EntityUid target)
    {
        return !TerminatingOrDeleted(user)
               && !TerminatingOrDeleted(target)
               && IsWilling(user, target)
               && !_mobState.IsIncapacitated(target)
               && !HasComp<SleepingComponent>(target);
    }

    public ToyStyle GetToyStyle(EntityUid user)
    {
        return new ToyStyle(false, GetErpDominance(user), GetErpMood(user));
    }

    public bool IsAskingToy(EntityUid user, EntityUid target)
    {
        return _consentWindows.Any(w => w.Waiting && w.User == user && w.Target == target);
    }

    public bool AskToy(EntityUid user, EntityUid target, string action, ToyStyle style)
    {
        if (!CanErp(user, target))
        {
            Popup(user, GetErpRefusal(user, target));
            return false;
        }

        if (MayAct(user, target, ConsentGroup.Toys))
        {
            Popup(user, "rp-panel-target-unavailable");
            return false;
        }

        if (!_catalog.TryGetInteraction(action, out var interaction))
            return false;

        AskConsent(user, target, interaction, style.Private, style.Dominance, style.Mood);
        return _consentWindows.Any(w => w.Waiting && w.User == user && w.Target == target && w.Interaction == action);
    }

    public bool RunToy(EntityUid user, EntityUid target, string action, ToyStyle style)
    {
        if (!_catalog.TryGetInteraction(action, out var interaction)
            || !TryComp<RpPanelOwnerComponent>(user, out var panel)
            || panel.LastInteraction + RpPanelOwnerComponent.Cooldown > _timing.CurTime)
        {
            return false;
        }

        if (!IsValidUi(user, target))
        {
            Popup(user, "rp-panel-target-unavailable");
            return false;
        }

        if (!_actionBlocker.CanInteract(user, null) || !_actionBlocker.CanEmote(user))
        {
            Popup(user, $"rp-panel-blocked-self-{GetBlockReason(user)}");
            return false;
        }

        if (!_interaction.InRangeAndAccessible(user, target, interaction.Range))
        {
            Popup(user, "rp-panel-out-of-reach");
            return false;
        }

        var self = user == target;
        var feel = RpErpFeel.Create(style.Dominance, style.Mood, GetCurrentArousal(user));
        if (PickPhrase(interaction.GetSet(self), user, target, feel) is not { } message)
            return false;

        RunInteraction(user, target, panel, interaction.Sound, Dress(message, (user, panel), self, feel), style.Private);
        ApplyErp(user, target, interaction.MoanChance, feel, style.Private ? Filter.Entities(user, target) : null);
        SpreadDiseases(user, target, interaction);
        return true;
    }

    public void Thrill(EntityUid target, float amount, string? lines = null, EntityUid? only = null)
    {
        var filter = only is { } partner ? Filter.Entities(partner, target) : null;
        if (AddArousal(target, amount, filter)
            || lines == null
            || !_random.Prob(ThrillLineChance)
            || !_actionBlocker.CanEmote(target))
        {
            return;
        }

        SendEmote(target, PickLine(lines, target), filter);
    }
}
