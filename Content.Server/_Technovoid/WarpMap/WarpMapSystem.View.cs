using System.Linq;
using System.Numerics;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.Planets;
using Content.Server.Warps;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._FarHorizons.StarSystem;
using Content.Shared._LuaM.Vehicles.Components;
using Content.Shared._Technovoid.HoverDome;
using Content.Shared._Technovoid.WarpMap;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.PlanetMap;
using Content.Shared._WG.Planets;
using Content.Shared.Mobs.Components;
using Content.Shared.Shuttles.Components;
using Content.Shared.Station.Components;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;

namespace Content.Server._Technovoid.WarpMap;

public sealed partial class WarpMapSystem
{
    [Dependency] private WGPlanetPoiSystem _planets = default!;

    private const float MovingSpeed = 0.5f;
    private static readonly Color SiteColor = Color.FromHex("#C9CFD1");
    private static readonly Color DepotColor = Color.FromHex("#E3B341");
    private static readonly Color PointColor = Color.FromHex("#8B9599");

    private void Send(Entity<WarpMapComponent> ent, EntityUid user, bool full)
    {
        var xform = Transform(user);
        if (!TryComp(user, out ActorComponent? actor) || xform.MapUid is not { } map)
            return;

        var people = GetPeople(actor.PlayerSession);
        people.Remove(user);
        if (full)
        {
            var worlds = GetWorlds(GetPeople(null));
            _ui.ServerSendUiMessage(
                ent.Owner,
                WarpMapUiKey.Key,
                new WarpMapWorldsMessage(worlds.Values.ToList(), GetPlaces(worlds)),
                user);
        }

        _ui.ServerSendUiMessage(
            ent.Owner,
            WarpMapUiKey.Key,
            new WarpMapPeopleMessage(
                people.Select(GetPerson).ToList(),
                GetNetEntity(map),
                _transform.GetWorldPosition(xform),
                ent.Comp.Back != null,
                ent.Comp.Ready),
            user);
    }

    private WarpMapPerson GetPerson(EntityUid uid)
    {
        var xform = Transform(uid);
        var grid = xform.GridUid;
        var vehicle = CompOrNull<HoverDomeRiderComponent>(uid)?.Dome ?? CompOrNull<VehicleOccupantComponent>(uid)?.Vehicle;
        var aboard = grid != null && grid != xform.MapUid;
        return new WarpMapPerson(
            GetNetEntity(uid),
            GetNetEntity(xform.MapUid!.Value),
            Name(uid),
            aboard ? Name(grid!.Value) : string.Empty,
            _transform.GetWorldPosition(xform),
            Comp<MobStateComponent>(uid).CurrentState,
            IsMoving(vehicle) || aboard && IsMoving(grid));
    }

    private bool IsMoving(EntityUid? uid)
    {
        return TryComp(uid, out PhysicsComponent? body) && body.LinearVelocity.LengthSquared() > MovingSpeed * MovingSpeed;
    }

    private Dictionary<EntityUid, WarpMapWorld> GetWorlds(HashSet<EntityUid> people)
    {
        var worlds = new Dictionary<EntityUid, WarpMapWorld>();
        var space = Loc.GetString("warp-map-group-space");
        var stars = EntityQueryEnumerator<StarSystemMapComponent, MapComponent>();
        while (stars.MoveNext(out var uid, out _, out _))
            AddWorld(worlds, uid, null, space, GetMapName(uid), WarpMapLayer.Space);

        var layers = new HashSet<EntityUid>();
        var planets = EntityQueryEnumerator<WGPlanetNetworkComponent>();
        while (planets.MoveNext(out var uid, out var planet))
        {
            layers.UnionWith(planet.Layers);
            layers.UnionWith(planet.LowerLayers);
            AddPlanet(worlds, uid, planet);
        }

        var other = Loc.GetString("warp-map-group-other");
        foreach (var map in GetVisited(people))
        {
            if (!layers.Contains(map) && !HasComp<CEZTransitMapComponent>(map) && !HasComp<FTLMapComponent>(map))
                AddWorld(worlds, map, null, other, GetMapName(map), WarpMapLayer.Space);
        }

        return worlds;
    }

    private void AddPlanet(Dictionary<EntityUid, WarpMapWorld> worlds, EntityUid uid, WGPlanetNetworkComponent planet)
    {
        if (TerminatingOrDeleted(planet.GroundMap))
            return;

        var group = _planets.OperationWorldName(planet.GroundMap);
        for (var i = planet.Layers.Count - 1; i >= 0; i--)
        {
            var map = planet.Layers[i];
            if (map == planet.OrbitMap)
                AddWorld(worlds, map, uid, group, Loc.GetString("warp-map-layer-orbit"), WarpMapLayer.Orbit);
            else if (map == planet.GroundMap)
                AddWorld(worlds, map, uid, group, Loc.GetString("warp-map-layer-surface"), WarpMapLayer.Surface);
            else
                AddWorld(worlds, map, uid, group, Loc.GetString("warp-map-layer-air", ("number", i)), WarpMapLayer.Air);
        }

        for (var i = 0; i < planet.LowerLayers.Count; i++)
        {
            AddWorld(
                worlds,
                planet.LowerLayers[i],
                uid,
                group,
                Loc.GetString("warp-map-layer-cave", ("number", i + 1)),
                WarpMapLayer.Cave);
        }
    }

    private void AddWorld(
        Dictionary<EntityUid, WarpMapWorld> worlds,
        EntityUid map,
        EntityUid? planet,
        string group,
        string name,
        WarpMapLayer layer)
    {
        if (!TerminatingOrDeleted(map) && _map.IsInitialized(map) && !_map.IsPaused(map))
            worlds.TryAdd(map, new WarpMapWorld(GetNetEntity(map), GetNetEntity(planet), group, name, layer));
    }

    private HashSet<EntityUid> GetVisited(HashSet<EntityUid> people)
    {
        var maps = new HashSet<EntityUid>();
        foreach (var person in people)
        {
            if (Transform(person).MapUid is { } map)
                maps.Add(map);
        }

        var stations = EntityQueryEnumerator<StationMemberComponent, TransformComponent>();
        while (stations.MoveNext(out _, out var xform))
        {
            if (xform.MapUid is { } map)
                maps.Add(map);
        }

        return maps;
    }

    private string GetMapName(EntityUid map)
    {
        var name = Name(map);
        return string.IsNullOrWhiteSpace(name)
            ? Loc.GetString("warp-map-unnamed", ("number", (int) Comp<MapComponent>(map).MapId))
            : name;
    }

    private bool IsPlace(EntityUid uid)
    {
        return HasComp<WarpPointComponent>(uid)
            || HasComp<MapGridComponent>(uid) && (HasComp<ShuttleDeedComponent>(uid) || HasComp<StationMemberComponent>(uid));
    }

    private List<WarpMapPlace> GetPlaces(Dictionary<EntityUid, WarpMapWorld> worlds)
    {
        var places = new List<WarpMapPlace>();
        var grids = EntityQueryEnumerator<MapGridComponent, TransformComponent>();
        while (grids.MoveNext(out var uid, out var grid, out var xform))
        {
            if (xform.MapUid is not { } map || map == uid || !worlds.ContainsKey(map) || !IsPlace(uid))
                continue;

            var box = grid.LocalAABB;
            places.Add(new WarpMapPlace(
                GetNetEntity(map),
                GetNetEntity(uid),
                Name(uid),
                Vector2.Transform(box.Center, _transform.GetWorldMatrix(xform)),
                MathF.Max(box.Width, box.Height),
                CompOrNull<IFFComponent>(uid)?.Color ?? IFFComponent.IFFColor,
                HasComp<ShuttleDeedComponent>(uid) ? WarpMapPlaceKind.Ship : WarpMapPlaceKind.Station));
        }

        var points = EntityQueryEnumerator<WarpPointComponent, TransformComponent>();
        while (points.MoveNext(out var uid, out var point, out var xform))
        {
            if (point.UseStationName || xform.MapUid is not { } map || !worlds.ContainsKey(map))
                continue;

            var name = string.IsNullOrWhiteSpace(point.Location) ? Name(uid) : point.Location;
            if (xform.GridUid is { } on && Name(on) == name)
                continue;

            places.Add(new WarpMapPlace(
                GetNetEntity(map),
                GetNetEntity(uid),
                name,
                _transform.GetWorldPosition(xform),
                0f,
                PointColor,
                WarpMapPlaceKind.Point));
        }

        var planets = EntityQueryEnumerator<WGPlanetNetworkComponent>();
        while (planets.MoveNext(out _, out var planet))
        {
            if (!worlds.ContainsKey(planet.GroundMap) || !TryComp(planet.OrbitMap, out WGPlanetMapComponent? map))
                continue;

            foreach (var site in map.Sites)
            {
                if (site.Name.Length == 0)
                    continue;

                places.Add(new WarpMapPlace(
                    GetNetEntity(planet.GroundMap),
                    null,
                    Loc.GetString(site.Name),
                    new Vector2(site.Position.X + 0.5f, site.Position.Y + 0.5f),
                    MathF.Max(site.Bounds.Width, site.Bounds.Height),
                    site.Kind == WGPlanetMapSiteKind.Depot ? DepotColor : SiteColor,
                    WarpMapPlaceKind.Site));
            }
        }

        return places;
    }
}
