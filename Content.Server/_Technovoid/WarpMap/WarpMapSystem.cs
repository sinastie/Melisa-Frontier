using System.Linq;
using System.Numerics;
using Content.Server._Technovoid.AdminArrival;
using Content.Server._Technovoid.HostVeil;
using Content.Server._WG.Planets;
using Content.Server.Administration.Logs;
using Content.Server.Popups;
using Content.Shared._LuaM.Vehicles.Components;
using Content.Shared._Technovoid.HoverDome;
using Content.Shared._Technovoid.WarpMap;
using Content.Shared._WG.PlanetMap;
using Content.Shared._WG.Planets;
using Content.Shared.Database;
using Content.Shared.Ghost;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.WarpMap;

public sealed partial class WarpMapSystem : EntitySystem
{
    [Dependency] private AdminArrivalSystem _arrival = default!;
    [Dependency] private HostVeilSystem _veil = default!;
    [Dependency] private IAdminLogManager _log = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WarpMapAccessSystem _access = default!;

    private const int Reach = 16;
    private const int WorldsEvery = 3;
    private const float Limit = 50000f;
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);
    private static readonly Vector2 PulledOffset = new(0f, -0.4f);
    private static readonly Vector2 BesideOffset = new(1.2f, 0f);

    private static readonly Vector2i[] Around = Enumerable.Range(-Reach, Reach * 2 + 1)
        .SelectMany(x => Enumerable.Range(-Reach, Reach * 2 + 1).Select(y => new Vector2i(x, y)))
        .Where(tile => tile.X * tile.X + tile.Y * tile.Y <= Reach * Reach)
        .OrderBy(tile => tile.X * tile.X + tile.Y * tile.Y)
        .ToArray();

    private TimeSpan _next;
    private int _round;

    public override void Initialize()
    {
        base.Initialize();
        Subs.BuiEvents<WarpMapComponent>(WarpMapUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnOpened);
            subs.Event<WarpMapPlanetRequestMessage>(OnPlanetRequest);
            subs.Event<WarpMapPointMessage>(OnPoint);
            subs.Event<WarpMapEntityMessage>(OnEntity);
            subs.Event<WarpMapBackMessage>(OnBack);
        });
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        _round = (_round + 1) % WorldsEvery;
        var query = EntityQueryEnumerator<WarpMapComponent, UserInterfaceComponent>();
        while (query.MoveNext(out var uid, out var map, out var ui))
        {
            foreach (var actor in _ui.GetActors((uid, ui), WarpMapUiKey.Key).ToArray())
                Send((uid, map), actor, _round == 0);
        }
    }

    private void OnOpened(Entity<WarpMapComponent> ent, ref BoundUIOpenedEvent args)
    {
        Send(ent, args.Actor, true);
    }

    private void OnPlanetRequest(Entity<WarpMapComponent> ent, ref WarpMapPlanetRequestMessage args)
    {
        if (!_access.IsAllowed(args.Actor, ent)
            || !TryGetEntity(args.Planet, out var planet)
            || !TryComp(planet, out WGPlanetNetworkComponent? network)
            || !TryComp(network.OrbitMap, out WGPlanetMapComponent? map))
        {
            return;
        }

        _ui.ServerSendUiMessage(
            ent.Owner,
            WarpMapUiKey.Key,
            new WarpMapPlanetMessage(args.Planet, map.Centre, map.Radius, map.RoadWidth, map.Terrain, map.Lines),
            args.Actor);
    }

    private void OnPoint(Entity<WarpMapComponent> ent, ref WarpMapPointMessage args)
    {
        if (!float.IsFinite(args.Position.X)
            || !float.IsFinite(args.Position.Y)
            || !TryGetEntity(args.Map, out var map)
            || !GetWorlds(GetPeople(null)).TryGetValue(map.Value, out var world)
            || !TryStart(ent, args.Actor, out var session, out var mover))
        {
            return;
        }

        var target = map.Value;
        var at = Vector2.Clamp(args.Position, new Vector2(-Limit), new Vector2(Limit));
        if (TryComp(target, out WGPlanetBoundsComponent? bounds))
            at = bounds.Clamp(at);

        if (world.Layer == WarpMapLayer.Air
            && mover == args.Actor
            && !_map.TryFindGridAt(target, at, out _, out _)
            && TryGetEntity(world.Planet, out var planet)
            && TryComp(planet, out WGPlanetNetworkComponent? network))
        {
            target = network.GroundMap;
            _popup.PopupEntity(Loc.GetString("warp-map-grounded"), args.Actor, args.Actor, PopupType.Medium);
        }

        Move(ent, args.Actor, session, mover, FindSpot(target, at, null, mover != args.Actor, false));
    }

    private void OnEntity(Entity<WarpMapComponent> ent, ref WarpMapEntityMessage args)
    {
        if (!TryGetEntity(args.Target, out var found)
            || found is not { } target
            || target == args.Actor
            || Transform(target).MapUid is not { } map
            || !TryComp(args.Actor, out ActorComponent? actor))
        {
            return;
        }

        var people = GetPeople(actor.PlayerSession);
        var person = people.Contains(target);
        if (!person && !(IsPlace(target) && GetWorlds(people).ContainsKey(map)))
            return;

        if (!TryStart(ent, args.Actor, out var session, out var mover))
            return;

        var grid = Transform(target).GridUid;
        var at = TryComp(target, out MapGridComponent? comp) && target != map
            ? Vector2.Transform(comp.LocalAABB.Center, _transform.GetWorldMatrix(target))
            : _transform.GetWorldPosition(target);
        Move(ent, args.Actor, session, mover, FindSpot(map, at, grid, mover != args.Actor, person));
    }

    private void OnBack(Entity<WarpMapComponent> ent, ref WarpMapBackMessage args)
    {
        if (ent.Comp.Back is not { } back || !TryStart(ent, args.Actor, out var session, out var mover))
            return;

        ent.Comp.Back = null;
        if (!back.IsValid(EntityManager) || _transform.GetMap(back) is not { } map)
        {
            _popup.PopupEntity(Loc.GetString("warp-map-lost"), args.Actor, args.Actor, PopupType.Medium);
            Send(ent, args.Actor, false);
            return;
        }

        var spot = FindSpot(map, _transform.ToWorldPosition(back), _transform.GetGrid(back), mover != args.Actor, false);
        Move(ent, args.Actor, session, mover, spot, false);
    }

    private bool TryStart(Entity<WarpMapComponent> ent, EntityUid user, out ICommonSession session, out EntityUid mover)
    {
        session = default!;
        mover = user;
        if (_timing.CurTime < ent.Comp.Ready || !_access.IsAllowed(user, ent) || !TryComp(user, out ActorComponent? actor))
            return false;

        session = actor.PlayerSession;
        if (TryComp(user, out HoverDomeRiderComponent? rider))
        {
            mover = rider.Dome;
            if (!rider.Patient)
                return true;
        }
        else if (TryComp(user, out VehicleOccupantComponent? occupant))
        {
            mover = occupant.Vehicle;
            if (occupant.Role == VehicleSeatRole.Driver)
                return true;
        }
        else
        {
            return true;
        }

        _popup.PopupEntity(Loc.GetString("warp-map-passenger"), user, user, PopupType.Medium);
        return false;
    }

    private void Move(
        Entity<WarpMapComponent> ent,
        EntityUid user,
        ICommonSession session,
        EntityUid mover,
        EntityCoordinates to,
        bool remember = true)
    {
        var from = _transform.GetMoverCoordinates(mover);
        var pulled = mover == user ? CompOrNull<PullerComponent>(user)?.Pulling : null;
        _arrival.Watch(session, user);
        if (mover == user)
            _arrival.Detach(user);

        Place(mover, to);
        if (pulled is { } patient && !TerminatingOrDeleted(patient))
        {
            Place(patient, to.Offset(PulledOffset));
            _pulling.TryStartPull(user, patient);
        }

        ent.Comp.Ready = _timing.CurTime + ent.Comp.Cooldown;
        if (remember)
            ent.Comp.Back = from;

        _log.Add(LogType.Teleport, LogImpact.Medium, $"{ToPrettyString(user):player} warped with {ToPrettyString(ent):tool} from {from} to {to}");
        Send(ent, user, true);
    }

    private void Place(EntityUid uid, EntityCoordinates to)
    {
        _transform.SetCoordinates(uid, to);
        if (!TryComp(uid, out PhysicsComponent? body))
            return;

        _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);
        _physics.SetAngularVelocity(uid, 0f, body: body);
    }

    private EntityCoordinates FindSpot(EntityUid map, Vector2 at, EntityUid? grid, bool wide, bool beside)
    {
        if (grid == null && _map.TryFindGridAt(map, at, out var found, out _))
            grid = found;

        if (!TryComp(grid, out MapGridComponent? comp))
            return new EntityCoordinates(map, beside ? at + BesideOffset : at);

        var centre = _map.WorldToTile(grid.Value, comp, at);
        for (var room = wide ? 1 : 0; room >= 0; room--)
        {
            foreach (var step in Around)
            {
                if ((!beside || step != Vector2i.Zero) && IsFree(grid.Value, comp, centre + step, room))
                    return _map.GridTileToLocal(grid.Value, comp, centre + step);
            }
        }

        return _transform.ToCoordinates(grid.Value, new MapCoordinates(at, Comp<MapComponent>(map).MapId));
    }

    private bool IsFree(EntityUid grid, MapGridComponent comp, Vector2i tile, int room)
    {
        for (var x = -room; x <= room; x++)
        {
            for (var y = -room; y <= room; y++)
            {
                var turf = _map.GetTileRef(grid, comp, tile + new Vector2i(x, y));
                if (_turf.IsSpace(turf) || _turf.IsTileBlocked(turf, CollisionGroup.MobMask))
                    return false;
            }
        }

        return true;
    }

    private EntityUid? GetBody(ICommonSession session)
    {
        if (_minds.TryGetMind(session.UserId, out _, out var mind) && IsBody(mind.OwnedEntity))
            return mind.OwnedEntity;

        return IsBody(session.AttachedEntity) ? session.AttachedEntity : null;
    }

    private bool IsBody(EntityUid? uid)
    {
        return HasComp<MobStateComponent>(uid)
            && !HasComp<GhostComponent>(uid)
            && Transform(uid.Value).MapUid is { } map
            && !_map.IsPaused(map);
    }

    private HashSet<EntityUid> GetPeople(ICommonSession? viewer)
    {
        var people = new HashSet<EntityUid>();
        foreach (var session in _players.Sessions)
        {
            if (GetBody(session) is { } body && (viewer == null || _veil.CanSee(viewer, body)))
                people.Add(body);
        }

        return people;
    }
}
