using System.Numerics;
using Content.Server._Technovoid.EventRoles;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Systems;
using Content.Server.Popups;
using Content.Shared._Technovoid.EventRoles;
using Content.Shared._Technovoid.HoverDome;
using Content.Shared._Technovoid.WarpMap;
using Content.Shared.Actions;
using Content.Shared.Atmos;
using Content.Shared.Buckle;
using Content.Shared.Damage;
using Content.Shared.Explosion;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.HoverDome;

public sealed partial class HoverDomeSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private HoverDomeDriveSystem _drive = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMoverController _mover = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPointLightSystem _lights = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private VehicleCapsuleSystem _capsules = default!;

    private const float PickRange = 1.6f;
    private const float HitSpeed = 3f;
    private const float LampEnergy = 2.6f;
    private const float GlowReach = 2.5f;
    private const float GlowEnergy = 1.1f;
    private static readonly TimeSpan HitGap = TimeSpan.FromSeconds(0.25);
    private static readonly TimeSpan ProbeGap = TimeSpan.FromSeconds(1);

    private readonly GasMixture _air = new(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
    private TimeSpan _nextProbe;

    public override void Initialize()
    {
        base.Initialize();
        _air.SetMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
        _air.SetMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
        _air.MarkImmutable();

        SubscribeLocalEvent<HoverDomeComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<HoverDomeComponent, GetVerbsEvent<AlternativeVerb>>(OnVerbs);
        SubscribeLocalEvent<HoverDomeComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<HoverDomeComponent, EntityTerminatingEvent>(OnTerminating);
        SubscribeLocalEvent<HoverDomeComponent, ContainerRelayMovementEntityEvent>(OnStruggle);
        SubscribeLocalEvent<HoverDomeComponent, StartCollideEvent>(OnCollide);
        SubscribeLocalEvent<HoverDomeComponent, HoverDomeExitEvent>(OnExit);
        SubscribeLocalEvent<HoverDomeComponent, HoverDomePanelEvent>(OnPanel);
        SubscribeLocalEvent<HoverDomeComponent, HoverDomeMapEvent>(OnMap);
        SubscribeLocalEvent<HoverDomeComponent, HoverDomeLightEvent>(OnLight);
        SubscribeLocalEvent<HoverDomeComponent, HoverDomePatientEvent>(OnPatient);
        SubscribeLocalEvent<HoverDomeRiderComponent, InhaleLocationEvent>(OnInhale, after: [typeof(InternalsSystem)]);
        SubscribeLocalEvent<HoverDomeRiderComponent, ExhaleLocationEvent>(OnExhale);
        SubscribeLocalEvent<HoverDomeRiderComponent, AtmosExposedGetAirEvent>(OnExposed);
        SubscribeLocalEvent<HoverDomeRiderComponent, BeforeDamageChangedEvent>(OnDamage);
        SubscribeLocalEvent<HoverDomeRiderComponent, GetExplosionResistanceEvent>(OnBlast);

        Subs.BuiEvents<HoverDomeComponent>(HoverDomeUiKey.Key, subs =>
        {
            subs.Event<HoverDomeSettingsMessage>(OnSettings);
            subs.Event<HoverDomeMapMessage>(OnMapMessage);
            subs.Event<HoverDomeFoldMessage>(OnFold);
        });
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextProbe)
            return;

        _nextProbe = _timing.CurTime + ProbeGap;
        var query = EntityQueryEnumerator<HoverDomeComponent>();
        while (query.MoveNext(out var uid, out var dome))
        {
            if (dome.Pilot == null)
                continue;

            var vacuum = (_atmos.GetContainingMixture(uid)?.Pressure ?? 0f) < Atmospherics.HazardLowPressure;
            if (vacuum == dome.Vacuum)
                continue;

            dome.Vacuum = vacuum;
            Dirty(uid, dome);
        }
    }

    public bool TryBoard(Entity<HoverDomeComponent> ent, EntityUid user)
    {
        if (!_drive.IsAllowed(ent, user))
        {
            _popup.PopupEntity(Loc.GetString("hover-dome-denied"), ent, user, PopupType.Medium);
            return false;
        }

        if (ent.Comp.Pilot != null)
        {
            _popup.PopupEntity(Loc.GetString("hover-dome-busy"), ent, user, PopupType.Medium);
            return false;
        }

        var pulled = CompOrNull<PullerComponent>(user)?.Pulling;
        if (!Insert(ent, user))
            return false;

        ent.Comp.Pilot = user;
        Dirty(ent);
        _mover.SetRelay(user, ent);
        for (var i = 0; i < ent.Comp.Actions.Count; i++)
        {
            if (ent.Comp.Given.Count <= i)
                ent.Comp.Given.Add(null);

            var action = ent.Comp.Given[i];
            _actions.AddAction(user, ref action, ent.Comp.Actions[i], ent);
            ent.Comp.Given[i] = action;
        }

        _drive.Refresh(ent);
        RefreshLight(ent);
        _audio.PlayPvs(ent.Comp.BoardSound, ent);
        if (pulled is { } patient && IsPatient(patient))
            TakePatient(ent, patient);

        return true;
    }

    private bool Insert(Entity<HoverDomeComponent> ent, EntityUid rider, bool patient = false)
    {
        _buckle.Unbuckle(rider, rider);
        var cabin = _containers.EnsureContainer<Container>(ent, HoverDomeComponent.Cabin);
        if (!_containers.Insert(rider, cabin))
            return false;

        var comp = EnsureComp<HoverDomeRiderComponent>(rider);
        comp.Dome = ent;
        comp.Patient = patient;
        Dirty(rider, comp);
        return true;
    }

    private void Eject(Entity<HoverDomeComponent> ent, EntityUid rider)
    {
        if (_containers.TryGetContainer(ent, HoverDomeComponent.Cabin, out var cabin))
            _containers.Remove(rider, cabin, force: true);
    }

    private void EjectAll(Entity<HoverDomeComponent> ent)
    {
        if (ent.Comp.Pilot is { } pilot)
            Eject(ent, pilot);

        if (ent.Comp.Patient is { } patient)
            Eject(ent, patient);
    }

    private void RefreshLight(Entity<HoverDomeComponent> ent)
    {
        _lights.SetRadius(ent, ent.Comp.Light ? ent.Comp.Reach : GlowReach);
        _lights.SetEnergy(ent, ent.Comp.Light ? LampEnergy : GlowEnergy);
        _lights.SetEnabled(ent, ent.Comp.Pilot != null);
    }

    private void OnActivate(Entity<HoverDomeComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || HasComp<HoverDomeRiderComponent>(args.User))
            return;

        args.Handled = true;
        TryBoard(ent, args.User);
    }

    private void OnVerbs(Entity<HoverDomeComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || HasComp<HoverDomeRiderComponent>(args.User))
            return;

        var user = args.User;
        if (ent.Comp.Pilot is not { } pilot)
        {
            if (_drive.IsAllowed(ent, user))
            {
                args.Verbs.Add(new AlternativeVerb
                {
                    Text = Loc.GetString("hover-dome-board"),
                    Priority = 6,
                    Act = () => TryBoard(ent, user),
                });
            }

            return;
        }

        if (!_mobs.IsIncapacitated(pilot))
            return;

        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("hover-dome-pull-out"),
            Priority = 6,
            Act = () => EjectAll(ent),
        });
    }

    private void OnRemoved(Entity<HoverDomeComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID != HoverDomeComponent.Cabin)
            return;

        var rider = args.Entity;
        var pilot = ent.Comp.Pilot == rider;
        if (pilot)
            ent.Comp.Pilot = null;
        else if (ent.Comp.Patient == rider)
            ent.Comp.Patient = null;

        if (!TerminatingOrDeleted(rider))
        {
            RemComp<HoverDomeRiderComponent>(rider);
            if (pilot)
            {
                RemComp<RelayInputMoverComponent>(rider);
                _actions.RemoveProvidedActions(rider, ent);
            }
        }

        if (TerminatingOrDeleted(ent))
            return;

        Dirty(ent);
        if (!pilot)
            return;

        _ui.CloseUi(ent.Owner, HoverDomeUiKey.Key);
        _ui.CloseUi(ent.Owner, WarpMapUiKey.Key);
        ent.Comp.DashEnd = TimeSpan.Zero;
        _physics.SetLinearVelocity(ent, Vector2.Zero);
        RefreshLight(ent);
        _audio.PlayPvs(ent.Comp.BoardSound, ent);
        if (ent.Comp.Patient is { } patient)
            Eject(ent, patient);
    }

    private void OnTerminating(Entity<HoverDomeComponent> ent, ref EntityTerminatingEvent args)
    {
        if (!TerminatingOrDeleted(Transform(ent).ParentUid))
            EjectAll(ent);
    }

    private void OnStruggle(Entity<HoverDomeComponent> ent, ref ContainerRelayMovementEntityEvent args)
    {
        if (args.Entity == ent.Comp.Patient)
            Eject(ent, args.Entity);
    }

    private void OnCollide(Entity<HoverDomeComponent> ent, ref StartCollideEvent args)
    {
        if (ent.Comp.Pilot == null || !args.OurFixture.Hard || _timing.CurTime < ent.Comp.NextHit)
            return;

        var side = args.OurBody.LinearVelocity - args.OtherBody.LinearVelocity;
        if (side.LengthSquared() < HitSpeed * HitSpeed)
            return;

        ent.Comp.NextHit = _timing.CurTime + HitGap;
        _audio.PlayPvs(ent.Comp.HitSound, ent);
        RaiseNetworkEvent(new HoverDomeHitEvent(GetNetEntity(ent), side.Normalized()), Filter.Pvs(ent));
    }

    private void OnExit(Entity<HoverDomeComponent> ent, ref HoverDomeExitEvent args)
    {
        if (args.Handled || args.Performer != ent.Comp.Pilot)
            return;

        args.Handled = true;
        EjectAll(ent);
    }

    private void OnPanel(Entity<HoverDomeComponent> ent, ref HoverDomePanelEvent args)
    {
        if (args.Handled || args.Performer != ent.Comp.Pilot)
            return;

        args.Handled = true;
        _ui.TryToggleUi(ent.Owner, HoverDomeUiKey.Key, args.Performer);
    }

    private void OnMap(Entity<HoverDomeComponent> ent, ref HoverDomeMapEvent args)
    {
        if (args.Handled || args.Performer != ent.Comp.Pilot)
            return;

        args.Handled = true;
        _ui.TryToggleUi(ent.Owner, WarpMapUiKey.Key, args.Performer);
    }

    private void OnMapMessage(Entity<HoverDomeComponent> ent, ref HoverDomeMapMessage args)
    {
        if (args.Actor == ent.Comp.Pilot)
            _ui.TryOpenUi(ent.Owner, WarpMapUiKey.Key, args.Actor);
    }

    private void OnLight(Entity<HoverDomeComponent> ent, ref HoverDomeLightEvent args)
    {
        if (args.Handled || args.Performer != ent.Comp.Pilot)
            return;

        args.Handled = true;
        ent.Comp.Light = !ent.Comp.Light;
        Dirty(ent);
        RefreshLight(ent);
    }

    private void OnPatient(Entity<HoverDomeComponent> ent, ref HoverDomePatientEvent args)
    {
        if (args.Handled || args.Performer != ent.Comp.Pilot)
            return;

        args.Handled = true;
        if (ent.Comp.Patient is { } aboard)
        {
            Eject(ent, aboard);
            return;
        }

        if (FindPatient(ent) is not { } patient || !TakePatient(ent, patient))
            _popup.PopupEntity(Loc.GetString("hover-dome-no-patient"), ent, args.Performer, PopupType.Medium);
    }

    private bool TakePatient(Entity<HoverDomeComponent> ent, EntityUid patient)
    {
        if (!Insert(ent, patient, true))
            return false;

        ent.Comp.Patient = patient;
        Dirty(ent);
        _audio.PlayPvs(ent.Comp.BoardSound, ent);
        return true;
    }

    private bool IsPatient(EntityUid uid)
    {
        return HasComp<MobStateComponent>(uid) && (_mobs.IsIncapacitated(uid) || _standing.IsDown(uid));
    }

    private EntityUid? FindPatient(Entity<HoverDomeComponent> ent)
    {
        var centre = _transform.GetWorldPosition(ent);
        EntityUid? best = null;
        var closest = float.MaxValue;
        foreach (var (uid, _) in _lookup.GetEntitiesInRange<MobStateComponent>(Transform(ent).Coordinates, PickRange))
        {
            if (!IsPatient(uid)
                || _containers.IsEntityInContainer(uid)
                || !_interaction.InRangeUnobstructed(ent.Owner, uid, PickRange))
            {
                continue;
            }

            var distance = Vector2.DistanceSquared(_transform.GetWorldPosition(uid), centre);
            if (distance >= closest)
                continue;

            closest = distance;
            best = uid;
        }

        return best;
    }

    private void OnSettings(Entity<HoverDomeComponent> ent, ref HoverDomeSettingsMessage args)
    {
        var next = args.Settings;
        if (args.Actor != ent.Comp.Pilot
            || !float.IsFinite(next.Speed + next.Boost + next.Softness + next.Dash + next.Density + next.Reach))
        {
            return;
        }

        ent.Comp.Speed = Math.Clamp(next.Speed, HoverDomeLimits.MinSpeed, HoverDomeLimits.MaxSpeed);
        ent.Comp.Boost = Math.Clamp(next.Boost, HoverDomeLimits.MinBoost, HoverDomeLimits.MaxBoost);
        ent.Comp.Softness = Math.Clamp(next.Softness, 0f, 1f);
        ent.Comp.Dash = Math.Clamp(next.Dash, HoverDomeLimits.MinDash, HoverDomeLimits.MaxDash);
        ent.Comp.Tint = Math.Clamp(next.Tint, 0, HoverDomeLimits.Tints.Length - 1);
        ent.Comp.Density = Math.Clamp(next.Density, HoverDomeLimits.MinDensity, 1f);
        ent.Comp.Gloss = next.Gloss;
        ent.Comp.Light = next.Light;
        ent.Comp.Reach = Math.Clamp(next.Reach, HoverDomeLimits.MinReach, HoverDomeLimits.MaxReach);
        Dirty(ent);
        _drive.Refresh(ent);
        RefreshLight(ent);
    }

    private void OnFold(Entity<HoverDomeComponent> ent, ref HoverDomeFoldMessage args)
    {
        if (args.Actor != ent.Comp.Pilot || !TryComp(ent, out FoldableVehicleComponent? foldable))
            return;

        EjectAll(ent);
        _capsules.Pack((ent, foldable), args.Actor);
    }

    private void OnInhale(Entity<HoverDomeRiderComponent> ent, ref InhaleLocationEvent args)
    {
        args.Gas = _air;
    }

    private void OnExhale(Entity<HoverDomeRiderComponent> ent, ref ExhaleLocationEvent args)
    {
        args.Gas = _air;
    }

    private void OnExposed(Entity<HoverDomeRiderComponent> ent, ref AtmosExposedGetAirEvent args)
    {
        if (args.Handled)
            return;

        args.Gas = _air;
        args.Handled = true;
    }

    private void OnDamage(Entity<HoverDomeRiderComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (args.Origin is not { } origin || origin == ent.Owner)
            return;

        if (CompOrNull<HoverDomeRiderComponent>(origin)?.Dome != ent.Comp.Dome)
            args.Cancelled = true;
    }

    private void OnBlast(Entity<HoverDomeRiderComponent> ent, ref GetExplosionResistanceEvent args)
    {
        args.DamageCoefficient = 0f;
    }
}
