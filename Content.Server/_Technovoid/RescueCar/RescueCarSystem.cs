using Content.Server.Atmos.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Shared._Technovoid.RescueCar;
using Content.Shared.Actions;
using Content.Shared.Atmos;
using Content.Shared.Buckle.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Shuttles.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.RescueCar;

public sealed partial class RescueCarSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private RescueCarDriveSystem _drive = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContentEyeSystem _eyes = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedMoverController _mover = default!;
    [Dependency] private SharedPointLightSystem _lights = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    private static readonly TimeSpan AirGap = TimeSpan.FromSeconds(2);

    private readonly GasMixture _air = new(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
    private TimeSpan _nextAir;

    public override void Initialize()
    {
        base.Initialize();
        _air.SetMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
        _air.SetMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);

        SubscribeLocalEvent<RescueCarBodyComponent, MapInitEvent>(OnBodyInit);
        SubscribeLocalEvent<RescueCarSeatComponent, StrappedEvent>(OnStrapped);
        SubscribeLocalEvent<RescueCarSeatComponent, UnstrappedEvent>(OnUnstrapped);
        SubscribeLocalEvent<RescueCarSeatComponent, RescueCarDockEvent>(OnDock);
        SubscribeLocalEvent<RescueCarSeatComponent, RescueCarViewEvent>(OnView);
        SubscribeLocalEvent<RescueCarSeatComponent, RescueCarRadarEvent>(OnRadar);
        SubscribeLocalEvent<RescueCarSeatComponent, RescueCarBeaconEvent>(OnBeacon);
        SubscribeLocalEvent<RescueCarSeatComponent, RescueCarLightEvent>(OnLight);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextAir)
            return;

        _nextAir = _timing.CurTime + AirGap;
        var query = EntityQueryEnumerator<RescueCarComponent, MapGridComponent>();
        while (query.MoveNext(out var uid, out var car, out var grid))
        {
            if (!_drive.IsDocked(car) && TryComp(car.Port, out DoorComponent? door) && door.State == DoorState.Closed)
                Refill((uid, grid));
        }
    }

    private void Refill(Entity<MapGridComponent> ent)
    {
        var tiles = _maps.GetAllTilesEnumerator(ent, ent.Comp);
        while (tiles.MoveNext(out var tile))
        {
            var spot = tile.Value.GridIndices;
            if (_atmos.GetTileMixture(ent.Owner, null, spot) is not { Immutable: false } mix || IsFresh(mix))
                continue;

            _atmos.GetTileMixture(ent.Owner, null, spot, true)?.CopyFrom(_air);
        }
    }

    private bool IsFresh(GasMixture mix)
    {
        return MathF.Abs(mix.Temperature - _air.Temperature) < 1f
               && MathF.Abs(mix.TotalMoles - _air.TotalMoles) < 1f
               && MathF.Abs(mix.GetMoles(Gas.Oxygen) - _air.GetMoles(Gas.Oxygen)) < 1f
               && MathF.Abs(mix.GetMoles(Gas.Nitrogen) - _air.GetMoles(Gas.Nitrogen)) < 1f;
    }

    private bool TryGetCar(EntityUid part, out Entity<RescueCarComponent> car)
    {
        car = default;
        if (Transform(part).GridUid is not { } grid || !TryComp(grid, out RescueCarComponent? comp))
            return false;

        car = (grid, comp);
        return true;
    }

    private void OnBodyInit(Entity<RescueCarBodyComponent> ent, ref MapInitEvent args)
    {
        if (!TryGetCar(ent, out var car))
            return;

        car.Comp.Body = ent;
        var children = Transform(car).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (HasComp<DockingComponent>(child))
                car.Comp.Port = child;
        }
    }

    private void OnStrapped(Entity<RescueCarSeatComponent> ent, ref StrappedEvent args)
    {
        if (!TryGetCar(ent, out var car))
            return;

        var user = args.Buckle.Owner;
        var driver = EnsureComp<RescueCarDriverComponent>(user);
        driver.View = TryComp(user, out InputMoverComponent? mover)
            ? _mover.GetParentGridAngle(mover)
            : _transform.GetWorldRotation(car);
        Dirty(user, driver);
        car.Comp.Driver = user;
        _eyes.SetZoom(user, car.Comp.Zoom, ignoreLimits: true);

        for (var i = 0; i < ent.Comp.Actions.Count; i++)
        {
            if (ent.Comp.Given.Count <= i)
                ent.Comp.Given.Add(null);

            var action = ent.Comp.Given[i];
            _actions.AddAction(user, ref action, ent.Comp.Actions[i], ent);
            ent.Comp.Given[i] = action;
        }
    }

    private void OnUnstrapped(Entity<RescueCarSeatComponent> ent, ref UnstrappedEvent args)
    {
        var user = args.Buckle.Owner;
        if (TryGetCar(ent, out var car) && car.Comp.Driver == user)
        {
            car.Comp.Driver = null;
            car.Comp.Target = null;
        }

        if (TerminatingOrDeleted(user) || !TryComp(user, out RescueCarDriverComponent? driver))
            return;

        if (TryComp(user, out InputMoverComponent? mover) && TryComp(mover.RelativeEntity, out TransformComponent? ground))
        {
            mover.RelativeRotation = (driver.View - _transform.GetWorldRotation(ground)).Reduced();
            mover.TargetRelativeRotation = mover.RelativeRotation.GetCardinalDir().ToAngle().Reduced();
            Dirty(user, mover);
        }

        RemComp(user, driver);
        _eyes.ResetZoom(user);
        _actions.RemoveProvidedActions(user, ent);
        _ui.CloseUi(ent.Owner, ShuttleConsoleUiKey.Key, user);
    }

    private void OnDock(Entity<RescueCarSeatComponent> ent, ref RescueCarDockEvent args)
    {
        if (args.Handled || !TryGetCar(ent, out var car))
            return;

        args.Handled = true;
        _drive.ToggleDock(car);
    }

    private void OnView(Entity<RescueCarSeatComponent> ent, ref RescueCarViewEvent args)
    {
        if (args.Handled || !TryComp(args.Performer, out RescueCarDriverComponent? driver))
            return;

        args.Handled = true;
        driver.Outside = !driver.Outside;
        Dirty(args.Performer, driver);
    }

    private void OnRadar(Entity<RescueCarSeatComponent> ent, ref RescueCarRadarEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        _ui.TryToggleUi(ent.Owner, ShuttleConsoleUiKey.Key, args.Performer);
    }

    private void OnBeacon(Entity<RescueCarSeatComponent> ent, ref RescueCarBeaconEvent args)
    {
        if (args.Handled || !TryGetCar(ent, out var car))
            return;

        args.Handled = true;
        car.Comp.Beacon = !car.Comp.Beacon;
        Dirty(car);
        if (car.Comp.Beacon && car.Comp.Body is { } body)
            _audio.PlayPvs(car.Comp.BeaconSound, body);
    }

    private void OnLight(Entity<RescueCarSeatComponent> ent, ref RescueCarLightEvent args)
    {
        if (args.Handled || !TryGetCar(ent, out var car) || car.Comp.Body is not { } body)
            return;

        if (!_lights.TryGetLight(body, out var light))
            return;

        args.Handled = true;
        _lights.SetEnabled(body, !light.Enabled, light);
    }
}
