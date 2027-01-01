using System.Linq;
using System.Numerics;
using Content.Server.Popups;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._LuaM.Shuttles;
using Content.Shared._Mono.Company;
using Content.Shared._Mono.Ships;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._Technovoid.RescueCar;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Content.Shared.Shuttles.UI.MapObjects;
using Content.Shared.Station.Components;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.RescueCar;

public sealed partial class RescueCarNavSystem : EntitySystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private DockingSystem _docking = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _protos = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private RadarStealthFieldSystem _stealth = default!;
    [Dependency] private RescueCarDriveSystem _drive = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ShuttleConsoleSystem _consoles = default!;
    [Dependency] private ShuttleSystem _shuttles = default!;
    [Dependency] private ThrusterSystem _thrusters = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    private const float Limit = 100000f;
    private const float ExitRoom = 48f;
    private const float ExitStep = 24f;
    private const float NearSlack = 70f;
    private const int ExitRings = 12;
    private const int ExitSides = 12;
    private const IFFFlags Hidden = IFFFlags.Hide | IFFFlags.HideLabel | IFFFlags.HideLabelAlways;
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(0.5);
    private static readonly Color Plain = Color.FromHex("#C9CFD1");

    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        Subs.BuiEvents<RescueCarSeatComponent>(RescueCarNavUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnOpened);
            subs.Event<RescueCarGoalMessage>(OnGoal);
            subs.Event<RescueCarOrderMessage>(OnOrder);
        });
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        var query = EntityQueryEnumerator<RescueCarSeatComponent, UserInterfaceComponent>();
        while (query.MoveNext(out var uid, out _, out var ui))
        {
            foreach (var actor in _ui.GetActors((uid, ui), RescueCarNavUiKey.Key).ToArray())
                Send(uid, actor);
        }
    }

    public void Cancel(EntityUid car)
    {
        if (!TryComp(car, out FTLComponent? jump) || jump.State != FTLState.Starting || !TryComp(car, out ShuttleComponent? shuttle))
            return;

        jump.StartupStream = _audio.Stop(jump.StartupStream);
        _thrusters.DisableLinearThrusters(shuttle);
        RemComp(car, jump);
        _consoles.RefreshShuttleConsoles(car);
    }

    private void OnOpened(Entity<RescueCarSeatComponent> ent, ref BoundUIOpenedEvent args)
    {
        Send(ent, args.Actor);
    }

    private void OnGoal(Entity<RescueCarSeatComponent> ent, ref RescueCarGoalMessage args)
    {
        if (!TryGetCar(ent, args.Actor, out var car)
            || car.Comp.Chart is not { } map
            || Transform(car).MapUid != map
            || GetPhase(car) is RescueCarPhase.Charging or RescueCarPhase.Docking)
        {
            return;
        }

        if (args.Grid is { } net)
        {
            if (!TryGetEntity(net, out var grid) || !IsStation(car, grid.Value, map))
                return;

            _drive.Halt(car);
            car.Comp.Goal = grid;
            car.Comp.Spot = null;
        }
        else if (float.IsFinite(args.Spot.X) && float.IsFinite(args.Spot.Y))
        {
            var spot = Vector2.Clamp(args.Spot, new Vector2(-Limit), new Vector2(Limit));
            _drive.Halt(car);
            car.Comp.Goal = null;
            car.Comp.Spot = _drive.FindRoom(map, _drive.GetMiddle(car), spot);
        }

        Send(ent, args.Actor);
    }

    private void OnOrder(Entity<RescueCarSeatComponent> ent, ref RescueCarOrderMessage args)
    {
        if (!TryGetCar(ent, args.Actor, out var car))
            return;

        var phase = GetPhase(car);
        var free = phase is RescueCarPhase.Idle or RescueCarPhase.Flying;
        switch (args.Order)
        {
            case RescueCarOrder.Fly when free:
                _drive.Fly(car);
                break;
            case RescueCarOrder.Dock when free:
                _drive.Berth(car);
                break;
            case RescueCarOrder.Undock when phase == RescueCarPhase.Docked:
                _drive.ToggleDock(car);
                break;
            case RescueCarOrder.Stop:
                _drive.Halt(car);
                break;
            case RescueCarOrder.Jump when free:
                Jump(car, args.Actor);
                break;
            case RescueCarOrder.Cancel:
                Cancel(car);
                break;
        }

        Send(ent, args.Actor);
    }

    private void Jump(Entity<RescueCarComponent> car, EntityUid user)
    {
        if (HasComp<FTLComponent>(car)
            || Transform(car).MapUid is not { } map
            || map != car.Comp.Chart
            || !TryComp(car, out ShuttleComponent? shuttle)
            || !_shuttles.TryGetFTLDrive(car, out _, out var engine)
            || !_drive.TryGetAim(car, out var aim))
        {
            return;
        }

        var here = _drive.GetMiddle(car);
        if (!TryFindExit(car, map, here, aim, out var spot))
        {
            _popup.PopupEntity(Loc.GetString("rescue-car-nav-no-exit"), user, user, PopupType.Medium);
            return;
        }

        var to = new EntityCoordinates(map, spot);
        if (!_shuttles.CanFTL(car, out var reason, to))
        {
            _popup.PopupEntity(reason, user, user, PopupType.Medium);
            return;
        }

        var nose = RescueCarDriveSystem.GetNose(spot - here);
        var middle = Comp<PhysicsComponent>(car).LocalCenter;
        _drive.Halt(car);
        car.Comp.Seen = here;
        _shuttles.FTLToCoordinates(
            car,
            shuttle,
            to.Offset(-nose.RotateVec(middle)),
            nose,
            engine.StartupTime,
            engine.HyperSpaceTime);
    }

    private bool TryFindExit(Entity<RescueCarComponent> car, EntityUid map, Vector2 here, Vector2 aim, out Vector2 spot)
    {
        var centre = aim;
        var side = here == aim ? Vector2.UnitY : (here - aim).Normalized();
        var first = 0f;
        if (car.Comp.Goal is { } goal)
        {
            (centre, var reach) = _drive.GetRing(goal);
            side = aim == centre ? side : (aim - centre).Normalized();
            first = reach + ExitRoom;
        }

        var zones = new List<ShuttleExclusionObject>();
        var query = EntityQueryEnumerator<FTLExclusionComponent, TransformComponent>();
        while (query.MoveNext(out _, out var zone, out var xform))
        {
            if (zone.Enabled)
                zones.Add(new ShuttleExclusionObject(GetNetCoordinates(xform.Coordinates), zone.Range));
        }

        for (var ring = 0; ring < ExitRings; ring++)
        {
            for (var i = 0; i < ExitSides; i++)
            {
                var turn = Angle.FromDegrees(360.0 / ExitSides * ((i + 1) / 2) * (i % 2 == 0 ? 1 : -1));
                spot = centre + turn.RotateVec(side) * (first + ring * ExitStep);
                if (_shuttles.FTLFree(car, new EntityCoordinates(map, spot), RescueCarDriveSystem.GetNose(spot - here), zones))
                    return true;
            }
        }

        spot = default;
        return false;
    }

    private bool TryGetCar(EntityUid seat, EntityUid user, out Entity<RescueCarComponent> car)
    {
        car = default;
        if (Transform(seat).GridUid is not { } grid || !TryComp(grid, out RescueCarComponent? comp) || comp.Driver != user)
            return false;

        car = (grid, comp);
        return true;
    }

    private RescueCarPhase GetPhase(Entity<RescueCarComponent> car)
    {
        if (_drive.IsDocked(car.Comp))
            return RescueCarPhase.Docked;

        switch (CompOrNull<FTLComponent>(car)?.State)
        {
            case FTLState.Starting:
                return RescueCarPhase.Charging;
            case FTLState.Travelling:
            case FTLState.Arriving:
                return RescueCarPhase.Jumping;
        }

        if (car.Comp.Target != null || car.Comp.Berthing)
            return RescueCarPhase.Docking;

        return car.Comp.Auto ? RescueCarPhase.Flying : RescueCarPhase.Idle;
    }

    private void Send(EntityUid seat, EntityUid user)
    {
        if (!TryGetCar(seat, user, out var car))
            return;

        if (Transform(car).MapUid is { } map && !HasComp<FTLMapComponent>(map))
        {
            if (car.Comp.Chart != map)
            {
                _drive.Halt(car);
                car.Comp.Chart = map;
                car.Comp.Goal = null;
                car.Comp.Spot = null;
            }

            car.Comp.Seen = _drive.GetMiddle(car);
        }

        if (car.Comp.Chart is not { } chart || TerminatingOrDeleted(chart))
            return;

        if (car.Comp.Goal is { } goal && (TerminatingOrDeleted(goal) || Transform(goal).MapUid != chart))
            car.Comp.Goal = null;

        var phase = GetPhase(car);
        var jump = CompOrNull<FTLComponent>(car);
        var dock = phase == RescueCarPhase.Docked && TryComp(car.Comp.Port, out DockingComponent? port) && port.DockedWith is { } other
            ? Transform(other).GridUid
            : null;
        _ui.ServerSendUiMessage(
            seat,
            RescueCarNavUiKey.Key,
            new RescueCarNavMessage(
                GetPlaces(car, chart, user),
                GetNetEntity(chart),
                car.Comp.Seen,
                phase,
                GetNetEntity(car.Comp.Goal),
                car.Comp.Spot,
                GetNetEntity(dock),
                dock is { } station ? Name(station) : string.Empty,
                phase == RescueCarPhase.Charging ? jump!.StateTime.End : TimeSpan.Zero,
                jump is { State: FTLState.Cooldown } ? jump.StateTime.End : TimeSpan.Zero,
                _shuttles.GetFTLRange(car),
                car.Comp.Boost),
            user);
    }

    private List<RescueCarPlace> GetPlaces(Entity<RescueCarComponent> car, EntityUid chart, EntityUid user)
    {
        var places = new List<RescueCarPlace>();
        var eye = new MapCoordinates(car.Comp.Seen, Comp<MapComponent>(chart).MapId);
        var query = EntityQueryEnumerator<MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid != chart)
                continue;

            var station = IsStation(car, uid, chart);
            if (!station && !IsShip(car, uid) || _stealth.IsHiddenFrom(uid, eye, user))
                continue;

            var (centre, reach) = _drive.GetRing(uid);
            places.Add(new RescueCarPlace(
                GetNetEntity(uid),
                station ? Name(uid) : string.Empty,
                centre,
                reach + NearSlack,
                station ? GetColor(uid) : Plain,
                !station));
        }

        return places;
    }

    private bool IsStation(EntityUid car, EntityUid uid, EntityUid chart)
    {
        return uid != car
               && uid != chart
               && HasComp<MapGridComponent>(uid)
               && !HasComp<ShuttleDeedComponent>(uid)
               && (HasComp<SectorLandmarkComponent>(uid) || HasComp<StationMemberComponent>(uid))
               && Transform(uid).MapUid == chart
               && _shuttles.CanDraw(uid)
               && ((CompOrNull<IFFComponent>(uid)?.Flags ?? IFFFlags.None) & Hidden) == IFFFlags.None;
    }

    private bool IsShip(EntityUid car, EntityUid uid)
    {
        return uid != car && HasComp<ShuttleDeedComponent>(uid) && _shuttles.CanDraw(uid);
    }

    private Color GetColor(EntityUid uid)
    {
        return TryComp(uid, out CompanyComponent? owner)
               && owner.CompanyName != CompanyPrototype.NoCompany
               && _protos.TryIndex(owner.CompanyName, out var company)
            ? company.Color
            : Plain;
    }
}
