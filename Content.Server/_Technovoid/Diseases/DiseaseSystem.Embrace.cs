using Content.Shared._Technovoid.Diseases;
using Content.Shared.Bed.Sleep;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Random;

namespace Content.Server._Technovoid.Diseases;

public sealed partial class DiseaseSystem
{
    private const float EmbraceDamageLimit = 40f;

    private void InitializeEmbrace()
    {
        SubscribeLocalEvent<TechnovoidDiseaseCarrierComponent, DamageChangedEvent>(OnHurt);
        SubscribeLocalEvent<TechnovoidDiseaseCarrierComponent, GetVerbsEvent<AlternativeVerb>>(OnVerbs);
    }

    private bool StartEmbrace(Entity<TechnovoidDiseaseCarrierComponent> ent, ActiveDisease disease, EmbraceSymptom scene)
    {
        if (ent.Comp.Embrace != null
            || _panel.IsSpent(ent)
            || HasComp<SleepingComponent>(ent)
            || Transform(ent).GridUid == null
            || !TryComp<MobStateComponent>(ent, out var mob) || mob.CurrentState != MobState.Alive
            || TryComp<DamageableComponent>(ent, out var damage) && damage.TotalDamage >= EmbraceDamageLimit
            || TryComp<CombatModeComponent>(ent, out var combat) && combat.IsInCombatMode)
        {
            return false;
        }

        var now = _timing.CurTime;
        ent.Comp.Embrace = new DiseaseEmbrace(disease, scene, now) { NextBeat = now + TimeSpan.FromSeconds(scene.Beat) };
        TellEmbrace(ent, scene, "start");
        _stun.TryParalyze(ent, TimeSpan.FromSeconds(scene.Beat + 1.5f), true);
        return true;
    }

    private void HoldEmbrace(Entity<TechnovoidDiseaseCarrierComponent> ent, TimeSpan now)
    {
        if (ent.Comp.Embrace is not { } embrace || now < embrace.NextBeat)
            return;

        var scene = embrace.Scene;
        var held = (float) (now - embrace.Started).TotalSeconds;
        var limit = embrace.Disease.Stage == DiseaseStage.Peak ? scene.Longest : scene.Hold;
        if (_panel.IsSpent(ent))
        {
            Release(ent, "spent");
            return;
        }

        if (held >= limit || Transform(ent).GridUid == null)
        {
            Release(ent, "release");
            return;
        }

        embrace.NextBeat = now + TimeSpan.FromSeconds(scene.Beat);
        var line = embrace.LastLine % scene.Lines + 1;
        embrace.LastLine = line;
        TellEmbrace(ent, scene, line.ToString());
        _stun.TryParalyze(ent, TimeSpan.FromSeconds(scene.Beat + 1.5f), true);
        if (scene.Thirst > 0f && TryComp<ThirstComponent>(ent, out var thirst))
            _thirst.ModifyThirst(ent, thirst, -scene.Thirst);

        _panel.Overwhelm(ent, scene.Gain * _random.NextFloat(0.8f, 1.2f));
    }

    private void Release(Entity<TechnovoidDiseaseCarrierComponent> ent, string? line)
    {
        if (ent.Comp.Embrace is not { } embrace)
            return;

        ent.Comp.Embrace = null;
        if (line != null)
            TellEmbrace(ent, embrace.Scene, line);
    }

    private void TellEmbrace(EntityUid uid, EmbraceSymptom scene, string line)
    {
        var text = scene.Texts == null
            ? Loc.GetString($"technovoid-embrace-{scene.Scene}-{line}")
            : scene.Texts.GetValueOrDefault(line) ?? Loc.GetString($"technovoid-embrace-any-{line}");
        _popup.PopupEntity(text, uid, uid, PopupType.LargeCaution);
    }

    private void OnHurt(Entity<TechnovoidDiseaseCarrierComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageIncreased)
            Release(ent, "freed");
    }

    private void OnVerbs(Entity<TechnovoidDiseaseCarrierComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (ent.Comp.Embrace == null || !args.CanAccess || args.User != ent.Owner && !args.CanInteract)
            return;

        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString(args.User == ent.Owner ? "technovoid-embrace-break" : "technovoid-embrace-help"),
            Priority = 50,
            Act = () => Release(ent, "freed"),
        });
    }
}
