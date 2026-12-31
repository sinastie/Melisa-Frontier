using Content.Server.Atmos.Rotting;
using Content.Server.Body.Systems;
using Content.Server.EUI;
using Content.Server.Ghost;
using Content.Server.Mind;
using Content.Server.Popups;
using Content.Shared._Technovoid.EventRoles;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Traits.Assorted;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;

namespace Content.Server._Technovoid.EventRoles;

public sealed partial class DefibInjectorSystem : EntitySystem
{
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private EuiManager _euis = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private MindSystem _minds = default!;
    [Dependency] private MobStateSystem _states = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private RottingSystem _rotting = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<DefibInjectorComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<DefibInjectorComponent, DefibInjectorDoAfterEvent>(OnDoAfter);
    }

    private void OnAfterInteract(Entity<DefibInjectorComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || !HasComp<MobStateComponent>(target))
            return;

        args.Handled = true;
        if (Refusal(target) is { } reason)
        {
            _popup.PopupEntity(Loc.GetString(reason), target, args.User, PopupType.MediumCaution);
            return;
        }

        _audio.PlayPvs(ent.Comp.ChargeSound, ent);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, ent.Comp.Delay, new DefibInjectorDoAfterEvent(), ent, target, ent)
        {
            NeedHand = true,
            BreakOnMove = true,
        });
    }

    private void OnDoAfter(Entity<DefibInjectorComponent> ent, ref DefibInjectorDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } target || Refusal(target) != null)
            return;

        args.Handled = true;
        _audio.PlayPvs(ent.Comp.ZapSound, target);
        _damage.TryChangeDamage(target, ent.Comp.Heal, true, false, origin: args.User);
        _bloodstream.TryAddToChemicals(target, ent.Comp.Dose.Clone());
        QueueDel(ent);

        if (!TryComp(target, out DamageableComponent? damage)
            || !_thresholds.TryGetThresholdForState(target, MobState.Dead, out var dead)
            || damage.TotalDamage >= dead)
        {
            _audio.PlayPvs(ent.Comp.FailSound, target);
            _popup.PopupEntity(Loc.GetString("event-defib-heavy"), target, args.User, PopupType.MediumCaution);
            return;
        }

        var up = !_thresholds.TryGetThresholdForState(target, MobState.Critical, out var crit) || damage.TotalDamage < crit;
        _states.ChangeMobState(target, up ? MobState.Alive : MobState.Critical, origin: args.User);
        _popup.PopupEntity(Loc.GetString("event-defib-done"), target, PopupType.Medium);

        if (_minds.TryGetMind(target, out _, out var mind)
            && mind.CurrentEntity != target
            && _players.TryGetSessionById(mind.UserId, out var session))
        {
            _euis.OpenEui(new ReturnToBodyEui(mind, _minds, _players), session);
        }
    }

    private LocId? Refusal(EntityUid target)
    {
        if (!_states.IsDead(target))
            return "event-defib-alive";

        if (_rotting.IsRotten(target))
            return "defibrillator-rotten";

        return TryComp(target, out UnrevivableComponent? unrevivable) ? unrevivable.ReasonMessage : (LocId?) null;
    }
}
