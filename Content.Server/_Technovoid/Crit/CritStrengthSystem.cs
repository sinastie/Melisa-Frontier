using System.Linq;
using Content.Server.Chat.Systems;
using Content.Server.Popups;
using Content.Shared._Technovoid.Crit;
using Content.Shared.Alert;
using Content.Shared.Chat;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Chemistry.Hypospray.Events;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Hands;
using Content.Shared.Humanoid;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Rounding;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.Crit;

public sealed partial class CritStrengthSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private CritStruggleSystem _struggle = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;

    private const int Levels = 7;
    private const int Variants = 4;
    private const float ShortestWork = 0.5f;
    private static readonly TimeSpan EmoteDelay = TimeSpan.FromSeconds(0.6);
    private static readonly ProtoId<EmotePrototype> CoughSound = "Cough";
    private static readonly ProtoId<EmotePrototype> GaspSound = "Gasp";
    private static readonly ProtoId<EmotePrototype> SighSound = "Sigh";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<TechnovoidCritComponent, BagOpenedEvent>(OnBag);
        SubscribeLocalEvent<TechnovoidCritComponent, DidEquipHandEvent>(OnTake);
        SubscribeLocalEvent<TechnovoidCritComponent, SelfBeforeHyposprayInjectsEvent>(OnInject);
        InitializeSpeech();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<TechnovoidCritComponent>();
        while (query.MoveNext(out var uid, out var crit))
        {
            var ent = new Entity<TechnovoidCritComponent>(uid, crit);
            if (crit.Fainted)
            {
                if (now >= crit.WakeAt)
                    Wake(ent);
                continue;
            }

            var cost = GetWork(ent);
            if (IsCrawling(uid))
            {
                cost += crit.CrawlCost;
                Grunt(ent, now);
            }

            if (cost > 0f)
                Spend(ent, cost * frameTime);
            else if (now >= crit.RestAt)
                crit.Strength = MathF.Min(crit.Limit, crit.Strength + crit.Regen * frameTime);

            if (crit.Strength > crit.WarnAt)
                crit.Warned = false;

            Act(ent, now);
            Show(ent);
        }
    }

    private void OnMobState(MobStateChangedEvent args)
    {
        var uid = args.Target;
        if (args.NewMobState != MobState.Critical)
        {
            if (!TryComp(uid, out TechnovoidCritComponent? old))
                return;

            _alerts.ClearAlert(uid, old.Alert);
            RemComp<TechnovoidCritComponent>(uid);
            return;
        }

        if (!HasComp<HumanoidAppearanceComponent>(uid) || !TryComp(uid, out MindContainerComponent? mind) || !mind.HasMind)
            return;

        var crit = EnsureComp<TechnovoidCritComponent>(uid);
        crit.RestAt = _timing.CurTime + crit.RestDelay;
        if (HasComp<CombatModeComponent>(uid))
            _combat.SetInCombatMode(uid, false);

        Show((uid, crit));
        _popup.PopupEntity(Loc.GetString("crit-start"), uid, uid, PopupType.LargeCaution);
    }

    private void OnBag(Entity<TechnovoidCritComponent> ent, ref BagOpenedEvent args)
    {
        Spend(ent, ent.Comp.BagCost);
    }

    private void OnTake(Entity<TechnovoidCritComponent> ent, ref DidEquipHandEvent args)
    {
        Spend(ent, ent.Comp.TakeCost);
    }

    private void OnInject(Entity<TechnovoidCritComponent> ent, ref SelfBeforeHyposprayInjectsEvent args)
    {
        if (!args.Cancelled)
            Spend(ent, ent.Comp.TreatCost);
    }

    private bool IsCrawling(EntityUid uid)
    {
        return TryComp(uid, out InputMoverComponent? mover)
            && mover.CanMove
            && (mover.HeldMoveButtons & MoveButtons.AnyDirection) != MoveButtons.None;
    }

    private float GetWork(Entity<TechnovoidCritComponent> ent)
    {
        if (!TryComp(ent, out DoAfterComponent? active))
            return 0f;

        var work = 0f;
        foreach (var doAfter in active.DoAfters.Values)
        {
            if (doAfter.Cancelled || doAfter.Completed)
                continue;

            var args = doAfter.Args;
            var cost = args.Used != null && args.Target == ent.Owner ? ent.Comp.TreatCost : ent.Comp.WorkCost;
            work += cost / MathF.Max(ShortestWork, (float) args.Delay.TotalSeconds);
        }

        return work;
    }

    private void Spend(Entity<TechnovoidCritComponent> ent, float amount)
    {
        if (ent.Comp.Fainted)
            return;

        ent.Comp.Strength -= amount;
        ent.Comp.RestAt = _timing.CurTime + ent.Comp.RestDelay;
        if (ent.Comp.Strength <= 0f)
        {
            Faint(ent);
            return;
        }

        if (ent.Comp.Warned || ent.Comp.Strength > ent.Comp.WarnAt)
            return;

        ent.Comp.Warned = true;
        _popup.PopupEntity(Loc.GetString("crit-weak"), ent, ent, PopupType.MediumCaution);
    }

    private void Faint(Entity<TechnovoidCritComponent> ent)
    {
        ent.Comp.Strength = 0f;
        ent.Comp.Emote = null;
        ent.Comp.WakeAt = _timing.CurTime + _random.Next(ent.Comp.FaintMin, ent.Comp.FaintMax);
        _struggle.SetFainted(ent, true);
        if (TryComp(ent, out DoAfterComponent? active))
        {
            foreach (var doAfter in active.DoAfters.Values.ToArray())
            {
                if (!doAfter.Cancelled && !doAfter.Completed)
                    _doAfter.Cancel(ent, doAfter.Index, active);
            }
        }

        Show(ent);
        _popup.PopupEntity(Loc.GetString("crit-faint"), ent, ent, PopupType.LargeCaution);
    }

    private void Wake(Entity<TechnovoidCritComponent> ent)
    {
        ent.Comp.Strength = ent.Comp.WakeStrength;
        ent.Comp.RestAt = _timing.CurTime;
        _struggle.SetFainted(ent, false);
        Show(ent);
        _popup.PopupEntity(Loc.GetString("crit-wake"), ent, ent, PopupType.Medium);
    }

    private void Show(Entity<TechnovoidCritComponent> ent)
    {
        var level = (short) ContentHelpers.RoundToLevels(ent.Comp.Strength, ent.Comp.Limit, Levels);
        if (level == ent.Comp.Shown)
            return;

        ent.Comp.Shown = level;
        _alerts.ShowAlert(ent, ent.Comp.Alert, level);
    }

    private void Grunt(Entity<TechnovoidCritComponent> ent, TimeSpan now)
    {
        if (now < ent.Comp.NextGrunt)
            return;

        ent.Comp.NextGrunt = now + _random.Next(ent.Comp.GruntMin, ent.Comp.GruntMax);
        _popup.PopupEntity(Loc.GetString($"crit-crawl-{_random.Next(1, Variants + 1)}"), ent, PopupType.Small);
        _chat.TryEmoteWithoutChat(ent, _random.Prob(0.5f) ? GaspSound : SighSound, true);
    }
}
