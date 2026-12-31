using System.Globalization;
using System.Linq;
using Content.Client.Power.Components;
using Content.Shared._Technovoid.Mapping.Assist;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Doors.Components;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client._Technovoid.Mapping.Assist;

public sealed partial class MapAssistSystem
{
    private static readonly Dictionary<string, Item> Items = new()
    {
        { "CableHV", Item.CableHv },
        { "CableMV", Item.CableMv },
        { "CableApcExtension", Item.CableLv },
        { "BaseGenerator", Item.Generator },
        { "BaseGeneratorWallmount", Item.WallGenerator },
        { "PortableGeneratorBase", Item.Generator },
        { "BaseSubstation", Item.Substation },
        { "BaseSubstationWall", Item.WallSubstation },
        { "BaseAPC", Item.Apc },
        { "GasVentPump", Item.Vent },
        { "GasVentScrubber", Item.Scrubber },
        { "GasPort", Item.Port },
        { "GasUnaryBase", Item.Other },
        { "GasPipeBase", Item.Pipe },
        { "GasCanister", Item.Canister },
        { "AirAlarm", Item.Alarm },
        { "BaseFirelock", Item.Firelock },
        { "BaseWall", Item.Wall },
        { "Window", Item.Wall },
    };

    private readonly Dictionary<string, Item> _classified = new();

    private Item Classify(EntityPrototype prototype)
    {
        if (_classified.TryGetValue(prototype.ID, out var known))
            return known;

        var item = Item.Other;
        var found = false;
        foreach (var (id, _) in _prototypes.EnumerateAllParents<EntityPrototype>(prototype.ID, true))
        {
            if (!Items.TryGetValue(id, out item))
                continue;

            found = true;
            break;
        }

        if (!found)
        {
            item = prototype.TryComp<ApcPowerReceiverComponent>(out _, EntityManager.ComponentFactory)
                ? Item.Receiver
                : Item.Other;
        }

        _classified[prototype.ID] = item;
        return item;
    }

    private MapAssistHint? Advise(MapAssistView view, Vector2i tile, string held)
    {
        if (!_prototypes.TryIndex<EntityPrototype>(held, out var prototype))
            return null;

        var item = Classify(prototype);
        if (item == Item.Other)
            return null;

        var name = prototype.Name;
        if (!view.Has(tile))
        {
            return new MapAssistHint(MapAssistMood.Bad, name, item == Item.Wall && view.Holes.Contains(tile)
                ? Loc.GetString("map-assist-hint-floor-first")
                : Loc.GetString("map-assist-hint-no-floor"));
        }

        switch (item)
        {
            case Item.CableHv:
                return AdviseCable(view, tile, name, MapAssistTile.Hv, MapAssistDeviceKind.Generator, MapAssistText.Hv);
            case Item.CableMv:
                return AdviseCable(view, tile, name, MapAssistTile.Mv, MapAssistDeviceKind.Substation, MapAssistText.Mv);
            case Item.CableLv:
                return AdviseCable(view, tile, name, MapAssistTile.Lv, MapAssistDeviceKind.Apc, MapAssistText.Lv);
            case Item.Apc:
                return AdviseApc(view, tile, name);
            case Item.Alarm:
                return view.IsSolid(tile)
                    ? AdviseReceiver(view, tile, name)
                    : new MapAssistHint(MapAssistMood.Bad, name, Loc.GetString("map-assist-hint-wall-only"));
            case Item.Receiver:
                return AdviseReceiver(view, tile, name);
            case Item.Firelock:
                return AdviseFirelock(view, tile, name);
            case Item.Wall:
                return AdviseWall(view, tile, name);
            case Item.Pipe:
                return AdvisePipe(view, tile, name);
            case Item.WallSubstation:
                return AdviseSubstation(view, tile, name);
            case Item.WallGenerator:
                return AdviseGenerator(view, tile, name);
        }

        if (view.IsSolid(tile))
            return new MapAssistHint(MapAssistMood.Bad, name, Loc.GetString("map-assist-hint-floor-only"));

        return item switch
        {
            Item.Generator => AdviseGenerator(view, tile, name),
            Item.Substation => AdviseSubstation(view, tile, name),
            Item.Canister => view.Pipes.ContainsKey(tile)
                ? new MapAssistHint(MapAssistMood.Good, name, Loc.GetString("map-assist-hint-canister-good"))
                : new MapAssistHint(MapAssistMood.Caution, name, Loc.GetString("map-assist-hint-canister-bare")),
            _ => AdviseDuct(view, tile, prototype, item),
        };
    }

    private MapAssistHint AdviseCable(MapAssistView view, Vector2i tile, string name, MapAssistTile kind, MapAssistDeviceKind source, Color color)
    {
        var live = (MapAssistTile) ((byte) kind << 1);
        var zone = kind == MapAssistTile.Lv;
        var lit = view.Touches(tile, live);
        if (lit || view.HasDevice(tile, source))
        {
            var first = lit ? Loc.GetString("map-assist-hint-cable-live") : Loc.GetString("map-assist-hint-cable-start");
            if (!zone)
                return new MapAssistHint(MapAssistMood.Good, name, first);

            var extra = view.Hungry(tile);
            var second = extra > 0
                ? Loc.GetString("map-assist-hint-cable-extra", ("count", extra))
                : Loc.GetString("map-assist-hint-cable-reach", ("reach", MapAssist.Reach));
            return new MapAssistHint(MapAssistMood.Good, name, first, second) { Zone = true };
        }

        if (!view.Any(live))
        {
            return new MapAssistHint(MapAssistMood.Caution, name, source switch
            {
                MapAssistDeviceKind.Generator => Loc.GetString("map-assist-hint-start-generator"),
                MapAssistDeviceKind.Substation => Loc.GetString("map-assist-hint-start-substation"),
                _ => Loc.GetString("map-assist-hint-start-apc"),
            }) { Zone = zone };
        }

        var path = view.Route(tile, next => (view.Flags(next) & live) != 0);
        if (path.Length == 0)
            return new MapAssistHint(MapAssistMood.Caution, name, Loc.GetString("map-assist-hint-gap")) { Zone = zone };

        var missing = Math.Max(1, path.Count(step => (view.Flags(step) & kind) == 0) - 1);
        return new MapAssistHint(MapAssistMood.Caution, name, Loc.GetString("map-assist-hint-net-far", ("count", missing)))
        {
            Path = path,
            PathColor = color,
            Zone = zone,
        };
    }

    private MapAssistHint AdviseApc(MapAssistView view, Vector2i tile, string name)
    {
        if (!view.IsSolid(tile))
            return new MapAssistHint(MapAssistMood.Bad, name, Loc.GetString("map-assist-hint-wall-only"));

        var flags = view.Flags(tile);
        if ((flags & MapAssistTile.MvLive) != 0)
            return new MapAssistHint(MapAssistMood.Good, name, Loc.GetString("map-assist-hint-apc-good"));

        if ((flags & MapAssistTile.Mv) != 0)
            return new MapAssistHint(MapAssistMood.Caution, name, Loc.GetString("map-assist-hint-apc-dead"));

        var path = view.Any(MapAssistTile.MvLive)
            ? view.Route(tile, next => (view.Flags(next) & MapAssistTile.MvLive) != 0)
            : Array.Empty<Vector2i>();
        return path.Length == 0
            ? new MapAssistHint(MapAssistMood.Caution, name, Loc.GetString("map-assist-hint-apc-lost"))
            : new MapAssistHint(MapAssistMood.Caution, name, Loc.GetString("map-assist-hint-apc-far", ("count", path.Length - 1)))
            {
                Path = path,
                PathColor = MapAssistText.Mv,
            };
    }

    private MapAssistHint AdviseGenerator(MapAssistView view, Vector2i tile, string name)
    {
        return (view.Flags(tile) & MapAssistTile.Hv) != 0
            ? new MapAssistHint(MapAssistMood.Good, name, Loc.GetString("map-assist-hint-generator-good"))
            : new MapAssistHint(MapAssistMood.Caution, name, Loc.GetString("map-assist-hint-generator-bare"));
    }

    private MapAssistHint AdviseSubstation(MapAssistView view, Vector2i tile, string name)
    {
        var flags = view.Flags(tile);
        var input = (flags & MapAssistTile.Hv) != 0;
        var output = (flags & MapAssistTile.Mv) != 0;
        return new MapAssistHint(input && output ? MapAssistMood.Good : MapAssistMood.Caution,
            name,
            input ? Loc.GetString("map-assist-hint-hv-here") : Loc.GetString("map-assist-hint-hv-none"),
            output ? Loc.GetString("map-assist-hint-mv-here") : Loc.GetString("map-assist-hint-mv-none"));
    }

    private MapAssistHint AdviseReceiver(MapAssistView view, Vector2i tile, string name)
    {
        var cable = view.Nearest(tile, MapAssistTile.LvLive, out var distance);
        if ((view.Flags(tile) & MapAssistTile.Fed) != 0)
        {
            return cable == null || distance > MapAssist.Reach
                ? new MapAssistHint(MapAssistMood.Good, name, Loc.GetString("map-assist-hint-fed-apc"))
                : new MapAssistHint(MapAssistMood.Good, name, Reach("map-assist-hint-fed", distance)) { Target = cable };
        }

        return cable == null
            ? new MapAssistHint(MapAssistMood.Bad, name, Loc.GetString("map-assist-hint-no-live"))
            : new MapAssistHint(MapAssistMood.Bad, name, Reach("map-assist-hint-unfed", distance)) { Target = cable };
    }

    private MapAssistHint AdviseFirelock(MapAssistView view, Vector2i tile, string name)
    {
        var door = false;
        if (TryComp(view.Grid, out MapGridComponent? grid))
        {
            foreach (var uid in _map.GetAnchoredEntities((view.Grid, grid), tile))
            {
                if (HasComp<FirelockComponent>(uid))
                    return new MapAssistHint(MapAssistMood.Plain, name, Loc.GetString("map-assist-hint-firelock-there"));

                door |= HasComp<DoorComponent>(uid);
            }
        }

        return door
            ? new MapAssistHint(MapAssistMood.Good, name, Loc.GetString("map-assist-hint-firelock-good"))
            : new MapAssistHint(MapAssistMood.Bad, name, Loc.GetString("map-assist-hint-firelock-bare"));
    }

    private MapAssistHint? AdviseWall(MapAssistView view, Vector2i tile, string name)
    {
        if (view.Holes.Contains(tile))
            return new MapAssistHint(MapAssistMood.Good, name, Loc.GetString("map-assist-hint-wall-good"));

        return view.IsSolid(tile)
            ? new MapAssistHint(MapAssistMood.Plain, name, Loc.GetString("map-assist-hint-wall-there"))
            : null;
    }

    private MapAssistHint AdvisePipe(MapAssistView view, Vector2i tile, string name)
    {
        var flow = view.Flow(tile);
        foreach (var side in MapAssistView.Sides)
            flow |= view.Flow(tile + side);

        if (flow != MapAssistFlow.None)
        {
            return new MapAssistHint(MapAssistMood.Good, name, (flow & MapAssistFlow.Supply) != 0
                ? Loc.GetString("map-assist-hint-pipe-supply")
                : Loc.GetString("map-assist-hint-pipe-exhaust"));
        }

        var path = view.Any(MapAssistFlow.Supply | MapAssistFlow.Exhaust)
            ? view.Route(tile, next => view.Flow(next) != MapAssistFlow.None)
            : Array.Empty<Vector2i>();
        if (path.Length == 0)
            return new MapAssistHint(MapAssistMood.Caution, name, Loc.GetString("map-assist-hint-pipe-start"));

        var missing = Math.Max(1, path.Count(step => !view.Pipes.ContainsKey(step)) - 1);
        return new MapAssistHint(MapAssistMood.Caution, name, Loc.GetString("map-assist-hint-net-far", ("count", missing)))
        {
            Path = path,
            PathColor = (view.Flow(path[^1]) & MapAssistFlow.Supply) != 0 ? MapAssistText.Supply : MapAssistText.Exhaust,
        };
    }

    private MapAssistHint AdviseDuct(MapAssistView view, Vector2i tile, EntityPrototype prototype, Item item)
    {
        var name = prototype.Name;
        var layer = prototype.TryComp<AtmosPipeLayersComponent>(out var layers, EntityManager.ComponentFactory)
            ? layers.CurrentPipeLayer
            : AtmosPipeLayer.Primary;
        var facing = _placement.Direction;
        var back = facing.GetOpposite().ToPipeDirection();
        var joined = false;
        var flow = MapAssistFlow.None;
        if (view.Pipes.TryGetValue(tile + facing.ToIntVec(), out var pipes))
        {
            foreach (var pipe in pipes)
            {
                if (pipe.Layer != layer || !pipe.Links.HasDirection(back))
                    continue;

                joined = true;
                flow |= pipe.Flow;
            }
        }

        if (item == Item.Port)
        {
            return joined
                ? new MapAssistHint(MapAssistMood.Good, name, Loc.GetString("map-assist-hint-port-good"))
                : new MapAssistHint(MapAssistMood.Caution, name, Loc.GetString("map-assist-hint-port-bare"));
        }

        var supply = item == Item.Vent;
        var need = supply ? MapAssistFlow.Supply : MapAssistFlow.Exhaust;
        var room = view.Room(tile);
        var second = room == MapAssist.NoRoom
            ? Loc.GetString("map-assist-hint-outside")
            : Loc.GetString(view.RoomHas(room, supply ? MapAssistDeviceKind.Vent : MapAssistDeviceKind.Scrubber)
                ? "map-assist-hint-room-has"
                : "map-assist-hint-room-lacks", ("room", MapAssistText.Room(view.Report, room)));

        if ((flow & need) != 0)
            return new MapAssistHint(MapAssistMood.Good, name, Loc.GetString("map-assist-hint-duct-good"), second);

        if (flow != MapAssistFlow.None)
        {
            return new MapAssistHint(MapAssistMood.Bad, name, supply
                ? Loc.GetString("map-assist-hint-duct-exhaust")
                : Loc.GetString("map-assist-hint-duct-supply"), second);
        }

        if (joined)
            return new MapAssistHint(MapAssistMood.Caution, name, Loc.GetString("map-assist-hint-duct-idle"), second);

        var path = view.Any(need) ? view.Route(tile, next => (view.Flow(next) & need) != 0) : Array.Empty<Vector2i>();
        if (path.Length == 0)
            return new MapAssistHint(MapAssistMood.Caution, name, Loc.GetString("map-assist-hint-duct-none"), second);

        return new MapAssistHint(MapAssistMood.Caution, name, path.Length <= 2
            ? Loc.GetString("map-assist-hint-duct-turn")
            : Loc.GetString("map-assist-hint-duct-far", ("count", path.Length - 2)), second)
        {
            Path = path,
            PathColor = supply ? MapAssistText.Supply : MapAssistText.Exhaust,
        };
    }

    private MapAssistHint? Inspect(MapAssistView view, Vector2i tile)
    {
        if (view.Holes.Contains(tile))
            return new MapAssistHint(MapAssistMood.Bad, Loc.GetString("map-assist-hint-hole"), Loc.GetString("map-assist-hint-hole-leak"));

        if (view.Devices.TryGetValue(tile, out var devices))
            return InspectDevice(view, devices[0]);

        var room = view.Room(tile);
        if (room == MapAssist.NoRoom)
            return null;

        var name = MapAssistText.Room(view.Report, room);
        if (Atmos)
        {
            return view.Report.Rooms[room].Leak
                ? new MapAssistHint(MapAssistMood.Bad, name, Loc.GetString("map-assist-hint-leak"))
                : null;
        }

        return view.Any(MapAssistTile.Fed) && (view.Flags(tile) & MapAssistTile.Fed) == 0
            ? new MapAssistHint(MapAssistMood.Bad, name, Loc.GetString("map-assist-hint-dark"))
            : null;
    }

    private MapAssistHint InspectDevice(MapAssistView view, MapAssistDevice device)
    {
        var mood = device.Input && device.Output ? MapAssistMood.Good : MapAssistMood.Bad;
        switch (device.Kind)
        {
            case MapAssistDeviceKind.Generator:
                var power = (device.Watts / 1000f).ToString("0.##", CultureInfo.InvariantCulture);
                return new MapAssistHint(mood, Loc.GetString("map-assist-hint-generator", ("power", power)), device.Input
                    ? Loc.GetString("map-assist-hint-generator-good")
                    : Loc.GetString("map-assist-hint-generator-bare"));
            case MapAssistDeviceKind.Substation:
                return new MapAssistHint(mood,
                    Loc.GetString("map-assist-hint-substation"),
                    device.Input ? Loc.GetString("map-assist-hint-hv-live") : Loc.GetString("map-assist-hint-hv-dead"),
                    device.Output ? Loc.GetString("map-assist-hint-mv-here") : Loc.GetString("map-assist-hint-mv-none"));
            case MapAssistDeviceKind.Apc:
                var room = MapAssistText.Room(view.Report, view.RoomNear(device.Tile));
                return new MapAssistHint(mood,
                    Loc.GetString("map-assist-hint-apc", ("room", room)),
                    device.Input ? Loc.GetString("map-assist-hint-mv-live") : Loc.GetString("map-assist-hint-mv-dead"),
                    device.Output ? Loc.GetString("map-assist-hint-lv-here") : Loc.GetString("map-assist-hint-lv-none"));
        }

        var title = TryGetEntity(device.Uid, out var uid) ? Name(uid.Value) : Loc.GetString("map-assist-hint-device");
        var current = InspectPower(view, device);
        return device.Kind switch
        {
            MapAssistDeviceKind.Vent => new MapAssistHint(mood, title, current, device.Output
                ? Loc.GetString("map-assist-hint-vent-good")
                : Loc.GetString("map-assist-hint-vent-bare")),
            MapAssistDeviceKind.Scrubber => new MapAssistHint(mood, title, current, device.Output
                ? Loc.GetString("map-assist-hint-scrubber-good")
                : Loc.GetString("map-assist-hint-scrubber-bare")),
            MapAssistDeviceKind.Alarm => new MapAssistHint(mood, title, current, device.Output
                ? Loc.GetString("map-assist-hint-alarm-good")
                : Loc.GetString("map-assist-hint-alarm-bare")),
            _ => new MapAssistHint(mood, title, current),
        };
    }

    private string InspectPower(MapAssistView view, MapAssistDevice device)
    {
        if (device.Input)
        {
            return device.Watts > 0
                ? Loc.GetString("map-assist-hint-powered", ("watts", device.Watts))
                : Loc.GetString("map-assist-hint-powerless");
        }

        return view.Nearest(device.Tile, MapAssistTile.LvLive, out var distance) == null
            ? Loc.GetString("map-assist-hint-unpowered")
            : Reach("map-assist-hint-unpowered-far", distance);
    }

    private string Reach(string key, float distance)
    {
        return Loc.GetString(key,
            ("distance", distance.ToString("0.0", CultureInfo.InvariantCulture)),
            ("reach", MapAssist.Reach));
    }

    private enum Item : byte
    {
        Other,
        CableHv,
        CableMv,
        CableLv,
        Generator,
        Substation,
        WallSubstation,
        WallGenerator,
        Apc,
        Vent,
        Scrubber,
        Port,
        Pipe,
        Canister,
        Alarm,
        Firelock,
        Wall,
        Receiver,
    }
}
