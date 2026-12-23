using System.Linq;
using Content.Server.Atmos.Components;
using Content.Shared._LuaM.CCVar;
using Content.Shared._LuaM.RpPanel;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._LuaM.RpPanel;

public sealed partial class RpPanelSystem
{
    [Dependency] private InventorySystem _inventory = default!;

    private const float ArousalTargetGain = 10f;
    private const float ArousalUserGain = 5f;
    private const float ArousalSelfGain = 8f;
    private const float ClimaxReady = 60f;
    private const string IntimacyIcon = "/Textures/_LuaM/Interface/RpPanel/heart_icon.png";
    private const string UndressInteraction = "Undress";
    private const string UndressSelfInteraction = "UndressSelf";

    private static readonly TimeSpan ClimaxRest = TimeSpan.FromSeconds(90);

    private void AddIntimacyVerbs(EntityUid user, EntityUid target, GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !CanErp(user, target))
            return;

        var category = new VerbCategory("rp-panel-verb-category-intimacy", IntimacyIcon);
        var self = user == target;

        var undress = self ? UndressSelfInteraction : UndressInteraction;
        if (_catalog.TryGetInteraction(undress, out var strip) && !strip.Hidden && strip.Strip?.Any(slot => CanStrip(user, target, slot)) == true)
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString(self ? "rp-panel-verb-undress-self" : "rp-panel-verb-undress"),
                Category = category,
                Priority = 10,
                Act = () => ProcessInteraction(user, target, undress),
            });
        }

        var sex = CompOrNull<HumanoidAppearanceComponent>(target)?.Sex;
        var scene = _states.GetScene(user, target);
        foreach (var interaction in _catalog.Interactions)
        {
            if (!interaction.Quick || interaction.Hidden || !interaction.IsFor(self))
                continue;

            if (interaction.QuickSex != null && interaction.QuickSex != sex)
                continue;

            if (interaction.Climax && !IsClimaxReady(user))
                continue;

            if (!_catalog.MeetsRequirements(user, interaction.UserRequirements) ||
                !_catalog.MeetsRequirements(target, interaction.TargetRequirements) ||
                !interaction.FitsScene(scene))
                continue;

            var id = interaction.ID;
            args.Verbs.Add(new Verb
            {
                Text = interaction.Name,
                Icon = interaction.Icon,
                Category = category,
                Priority = interaction.Climax ? 20 : 0,
                Act = () => ProcessInteraction(user, target, id),
            });
        }
    }

    private bool CanStrip(EntityUid user, EntityUid target, string slot)
    {
        return _inventory.TryGetSlotEntity(target, slot, out var item)
               && !HasComp<PressureProtectionComponent>(item)
               && _inventory.CanUnequip(user, target, slot, out _);
    }

    private void Strip(EntityUid user, EntityUid target, List<string> slots)
    {
        foreach (var slot in slots)
        {
            if (CanStrip(user, target, slot))
                _inventory.TryUnequip(user, target, slot, out _, silent: true, keepDependents: true);
        }
    }

    private int GetErpDominance(EntityUid uid)
    {
        return TryComp<ActorComponent>(uid, out var actor)
            ? Math.Clamp(_netCfg.GetClientCVar(actor.PlayerSession.Channel, LuaMCVars.RpErpDominance), -100, 100)
            : 0;
    }

    private RpErpMood GetErpMood(EntityUid uid)
    {
        if (!TryComp<ActorComponent>(uid, out var actor))
            return RpErpMood.Passionate;

        var raw = _netCfg.GetClientCVar(actor.PlayerSession.Channel, LuaMCVars.RpErpMood);
        return Enum.IsDefined((RpErpMood) raw) ? (RpErpMood) raw : RpErpMood.Passionate;
    }

    private float GetCurrentArousal(EntityUid uid)
    {
        return TryComp<RpArousalComponent>(uid, out var arousal) ? arousal.GetValue(_timing.CurTime) : 0f;
    }

    private void SetArousalLevel(EntityUid uid, float value)
    {
        var arousal = EnsureComp<RpArousalComponent>(uid);
        var now = _timing.CurTime;
        if (now < arousal.RestUntil)
            return;

        arousal.Value = Math.Clamp(value, 0f, 99f);
        arousal.Updated = now;
        Dirty(uid, arousal);
    }

    private void AddArousal(EntityUid user, EntityUid target, Filter? privateFilter, int dominance, RpErpMood mood)
    {
        var moodScale = mood is RpErpMood.Passionate or RpErpMood.Rough ? 1.2f : 0.9f;
        if (user == target)
        {
            AddArousal(user, ArousalSelfGain * moodScale, privateFilter);
            return;
        }

        var targetScale = dominance >= 35 ? 1.2f : dominance <= -35 ? 0.9f : 1f;
        var userScale = dominance <= -35 ? 1.35f : 1f;
        AddArousal(target, ArousalTargetGain * moodScale * targetScale, privateFilter);
        AddArousal(user, ArousalUserGain * moodScale * userScale, privateFilter);
    }

    private void AddArousal(EntityUid uid, float amount, Filter? privateFilter)
    {
        var arousal = EnsureComp<RpArousalComponent>(uid);
        var now = _timing.CurTime;
        if (now < arousal.RestUntil)
            return;

        arousal.Value = Math.Min(RpArousalComponent.Max, arousal.GetValue(now) + amount);
        arousal.Updated = now;
        Dirty(uid, arousal);

        if (arousal.Value >= RpArousalComponent.Max)
            Climax((uid, arousal), privateFilter, GetErpDominance(uid), GetErpMood(uid));
    }

    private bool IsClimaxReady(EntityUid uid)
    {
        return TryComp<RpArousalComponent>(uid, out var arousal) && arousal.GetValue(_timing.CurTime) >= ClimaxReady;
    }

    private bool TryClimax(EntityUid user, EntityUid target, Filter? privateFilter, int dominance, RpErpMood mood)
    {
        if (!CanRunInteraction(user, target, 1f, out var userPanel))
            return false;

        if (!TryComp<RpArousalComponent>(user, out var arousal) || arousal.GetValue(_timing.CurTime) < ClimaxReady)
        {
            Popup(user, "rp-panel-climax-not-ready");
            return false;
        }

        userPanel.LastInteraction = _timing.CurTime;
        Climax((user, arousal), privateFilter, dominance, mood);
        return true;
    }

    private void Climax(Entity<RpArousalComponent> ent, Filter? privateFilter, int dominance, RpErpMood mood)
    {
        var now = _timing.CurTime;
        ent.Comp.Value = 0f;
        ent.Comp.Updated = now;
        ent.Comp.RestUntil = now + ClimaxRest;
        Dirty(ent);

        var set = IsFemale(ent) ? RpPhraseDatasets.ClimaxFemale : RpPhraseDatasets.ClimaxMale;
        if (PickPhrase(set, ent, null, true, dominance, mood, RpArousalComponent.Max) is { } message)
            SendEmote(ent, message, privateFilter);

        PlaySound(ent, GetMoanSound(ent), privateFilter);
    }
}
