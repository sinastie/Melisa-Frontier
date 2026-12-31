using Content.Server.Atmos.Components;
using Content.Server.Atmos.Monitor.Components;
using Content.Server.Atmos.Piping.Binary.Components;
using Content.Server.Atmos.Piping.Components;
using Content.Server.Atmos.Piping.Unary.Components;
using Content.Server.NodeContainer.Nodes;
using Content.Server.Power.Components;
using Content.Server.Power.Nodes;
using Content.Shared._Technovoid.Mapping.Assist;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.Piping.Unary.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Light.Components;
using Content.Shared.NodeContainer;
using Content.Shared.NodeContainer.NodeGroups;
using Content.Shared.Pinpointer;
using Content.Shared.Power.Generator;
using Robust.Shared.Map.Components;

namespace Content.Server._Technovoid.Mapping.Assist;

public sealed partial class MapAssistSystem
{
    private const int EntityBatch = 128;
    private const int CellBatch = 1024;
    private const int MinorRoom = 4;
    private const float EmptyCanister = 0.1f;

    private EntityQuery<TransformComponent> _xformQuery;
    private EntityQuery<AirtightComponent> _airtightQuery;
    private EntityQuery<DoorComponent> _doorQuery;
    private EntityQuery<AirlockComponent> _airlockQuery;
    private EntityQuery<FirelockComponent> _firelockQuery;
    private EntityQuery<NavMapBeaconComponent> _beaconQuery;
    private EntityQuery<NodeContainerComponent> _nodeQuery;
    private EntityQuery<ExtensionCableProviderComponent> _extensionQuery;
    private EntityQuery<PowerSupplierComponent> _supplierQuery;
    private EntityQuery<FuelGeneratorComponent> _fuelQuery;
    private EntityQuery<BatteryChargerComponent> _chargerQuery;
    private EntityQuery<BatteryDischargerComponent> _dischargerQuery;
    private EntityQuery<ApcComponent> _apcQuery;
    private EntityQuery<ApcPowerProviderComponent> _providerQuery;
    private EntityQuery<ApcPowerReceiverComponent> _receiverQuery;
    private EntityQuery<PowerConsumerComponent> _consumerQuery;
    private EntityQuery<AtmosDeviceComponent> _atmosDeviceQuery;
    private EntityQuery<GasVentPumpComponent> _ventQuery;
    private EntityQuery<GasVentScrubberComponent> _scrubberQuery;
    private EntityQuery<GasPassiveVentComponent> _passiveQuery;
    private EntityQuery<GasOutletInjectorComponent> _injectorQuery;
    private EntityQuery<GasPortComponent> _portQuery;
    private EntityQuery<GasCanisterComponent> _canisterQuery;
    private EntityQuery<GasMinerComponent> _minerQuery;
    private EntityQuery<AirAlarmComponent> _alarmQuery;
    private EntityQuery<AtmosMonitorComponent> _monitorQuery;
    private EntityQuery<PoweredLightComponent> _lightQuery;

    private void InitializeQueries()
    {
        _xformQuery = GetEntityQuery<TransformComponent>();
        _airtightQuery = GetEntityQuery<AirtightComponent>();
        _doorQuery = GetEntityQuery<DoorComponent>();
        _airlockQuery = GetEntityQuery<AirlockComponent>();
        _firelockQuery = GetEntityQuery<FirelockComponent>();
        _beaconQuery = GetEntityQuery<NavMapBeaconComponent>();
        _nodeQuery = GetEntityQuery<NodeContainerComponent>();
        _extensionQuery = GetEntityQuery<ExtensionCableProviderComponent>();
        _supplierQuery = GetEntityQuery<PowerSupplierComponent>();
        _fuelQuery = GetEntityQuery<FuelGeneratorComponent>();
        _chargerQuery = GetEntityQuery<BatteryChargerComponent>();
        _dischargerQuery = GetEntityQuery<BatteryDischargerComponent>();
        _apcQuery = GetEntityQuery<ApcComponent>();
        _providerQuery = GetEntityQuery<ApcPowerProviderComponent>();
        _receiverQuery = GetEntityQuery<ApcPowerReceiverComponent>();
        _consumerQuery = GetEntityQuery<PowerConsumerComponent>();
        _atmosDeviceQuery = GetEntityQuery<AtmosDeviceComponent>();
        _ventQuery = GetEntityQuery<GasVentPumpComponent>();
        _scrubberQuery = GetEntityQuery<GasVentScrubberComponent>();
        _passiveQuery = GetEntityQuery<GasPassiveVentComponent>();
        _injectorQuery = GetEntityQuery<GasOutletInjectorComponent>();
        _portQuery = GetEntityQuery<GasPortComponent>();
        _canisterQuery = GetEntityQuery<GasCanisterComponent>();
        _minerQuery = GetEntityQuery<GasMinerComponent>();
        _alarmQuery = GetEntityQuery<AirAlarmComponent>();
        _monitorQuery = GetEntityQuery<AtmosMonitorComponent>();
        _lightQuery = GetEntityQuery<PoweredLightComponent>();
    }

    private IEnumerable<bool> Analyze(Entity<MapGridComponent> grid, MapAssistWork work)
    {
        work.Report.Grid = GetNetEntity(grid.Owner);
        if (!Lay(grid, work))
        {
            work.Report.TooBig = true;
            yield break;
        }

        yield return true;

        var children = new List<EntityUid>();
        var enumerator = Transform(grid).ChildEnumerator;
        while (enumerator.MoveNext(out var child))
            children.Add(child);

        for (var i = 0; i < children.Count; i++)
        {
            Inspect(children[i], grid, work);
            if (i % EntityBatch == 0)
                yield return true;
        }

        foreach (var step in FindRooms(work))
            yield return step;

        foreach (var step in CheckPower(work))
            yield return step;

        foreach (var step in CheckAtmos(work))
            yield return step;

        Finish(work);
    }

    private bool Lay(Entity<MapGridComponent> grid, MapAssistWork work)
    {
        if (_map.GetFilledTileCount(grid) > TileLimit)
            return false;

        var min = new Vector2i(int.MaxValue, int.MaxValue);
        var max = new Vector2i(int.MinValue, int.MinValue);
        var tiles = new List<(Vector2i Tile, bool Floor)>();
        foreach (var tile in _map.GetAllTiles(grid.Owner, grid.Comp))
        {
            min = Vector2i.ComponentMin(min, tile.GridIndices);
            max = Vector2i.ComponentMax(max, tile.GridIndices);
            tiles.Add((tile.GridIndices, !_turf.IsSpace(tile)));
        }

        if (tiles.Count == 0)
            min = max = Vector2i.Zero;

        if ((long) (max.X - min.X + 3) * (max.Y - min.Y + 3) > AreaLimit)
            return false;

        work.Resize(min, max);
        foreach (var (tile, floor) in tiles)
        {
            work.TryIndex(tile, out var cell);
            work.Cells.Add(cell);
            work.Present[cell] = true;
            work.Floor[cell] = floor;
        }

        return true;
    }

    private void Inspect(EntityUid uid, Entity<MapGridComponent> grid, MapAssistWork work)
    {
        if (!_xformQuery.TryComp(uid, out var xform)
            || !xform.Anchored
            || xform.GridUid != grid.Owner
            || !work.TryIndex(_map.TileIndicesFor(grid, xform.Coordinates), out var cell))
        {
            return;
        }

        var firelock = _firelockQuery.HasComp(uid);
        if (_airtightQuery.TryComp(uid, out var airtight) && (airtight.AirBlocked || !firelock && _doorQuery.HasComp(uid)))
            work.Blocked[cell] |= (byte) airtight.AirBlockedDirection;

        if (firelock)
            work.Firelocks.Add(cell);
        else if (_airlockQuery.HasComp(uid))
            work.Doors.Add(cell);

        if (_minerQuery.HasComp(uid))
            work.Miners.Add(cell);

        if (_monitorQuery.HasComp(uid))
            work.Monitors.Add((cell, uid));

        if (_beaconQuery.TryComp(uid, out var beacon))
        {
            var text = string.IsNullOrWhiteSpace(beacon.Text) ? null : beacon.Text;
            var key = beacon.DefaultText?.Id;
            work.Beacons.Add((cell, text ?? (key == null ? Name(uid) : null), key));
        }

        var facing = xform.LocalRotation.GetCardinalDir();
        var duct = InspectNodes(uid, cell, work);
        InspectSources(uid, cell, facing, work);
        InspectReceiver(uid, cell, facing, duct, work);

        if (duct == null)
            return;

        if (_passiveQuery.HasComp(uid) || _injectorQuery.HasComp(uid))
            work.Outlets.Add((cell, duct));
        else if (_canisterQuery.TryComp(uid, out var canister) && duct.Nodes.Count > 1)
            work.Canisters.Add((duct, canister.Air.TotalMoles > EmptyCanister));
    }

    private INodeGroup? InspectNodes(EntityUid uid, int cell, MapAssistWork work)
    {
        if (!_nodeQuery.TryComp(uid, out var container))
            return null;

        INodeGroup? duct = null;
        var plain = !_atmosDeviceQuery.HasComp(uid) && !_portQuery.HasComp(uid) && !_passiveQuery.HasComp(uid);
        foreach (var node in container.Nodes.Values)
        {
            if (node.NodeGroup is not { } group)
                continue;

            if (node is PipeNode pipe)
            {
                if (duct != null)
                    work.Join(duct, group);
                duct = group;
                if (node is not PortablePipeNode)
                    work.Pipes.Add(new MapAssistWork.Pipe(uid, cell, pipe.CurrentPipeDirection, pipe.CurrentPipeLayer, group, plain));
                continue;
            }

            if (node is not CableNode)
                continue;

            var kind = node.NodeGroupID switch
            {
                NodeGroupID.HVPower => MapAssistTile.Hv,
                NodeGroupID.MVPower => MapAssistTile.Mv,
                NodeGroupID.Apc => MapAssistTile.Lv,
                _ => MapAssistTile.None,
            };
            if (kind == MapAssistTile.None)
                continue;

            var reach = _extensionQuery.TryComp(uid, out var extension) ? extension.TransferRange : 0;
            work.Flags[cell] |= kind;
            work.Cabled.Add(group);
            work.Cables.Add(new MapAssistWork.Cable(cell, kind, group, reach));
        }

        return duct;
    }

    private void InspectSources(EntityUid uid, int cell, Direction facing, MapAssistWork work)
    {
        if (_supplierQuery.TryComp(uid, out var supplier))
        {
            work.Generators.Add(new MapAssistWork.Device
            {
                Uid = uid,
                Cell = cell,
                Facing = facing,
                Kind = MapAssistDeviceKind.Generator,
                Input = supplier.Net as INodeGroup,
                Watts = _fuelQuery.TryComp(uid, out var fuel) ? fuel.TargetPower : supplier.MaxSupply,
            });
        }

        if (_consumerQuery.TryComp(uid, out var consumer))
            work.ConsumerLoad += consumer.DrawRate;

        if (!_chargerQuery.TryComp(uid, out var charger))
            return;

        if (_apcQuery.TryComp(uid, out var apc))
        {
            work.Transfers.Add(new MapAssistWork.Device
            {
                Uid = uid,
                Cell = cell,
                Facing = facing,
                Kind = MapAssistDeviceKind.Apc,
                Input = charger.Net as INodeGroup,
                Output = apc.Net as INodeGroup,
                Reach = _extensionQuery.TryComp(uid, out var extension) ? extension.TransferRange : 0,
                Served = _providerQuery.TryComp(uid, out var provider) ? provider.LinkedReceivers.Count : 0,
            });
            return;
        }

        if (!_dischargerQuery.TryComp(uid, out var discharger))
            return;

        work.Transfers.Add(new MapAssistWork.Device
        {
            Uid = uid,
            Cell = cell,
            Facing = facing,
            Kind = charger.Voltage == Voltage.High && discharger.Voltage == Voltage.Medium
                ? MapAssistDeviceKind.Substation
                : MapAssistDeviceKind.Generator,
            Input = charger.Net as INodeGroup,
            Output = discharger.Net as INodeGroup,
        });
    }

    private void InspectReceiver(EntityUid uid, int cell, Direction facing, INodeGroup? duct, MapAssistWork work)
    {
        var kind = _ventQuery.HasComp(uid) ? MapAssistDeviceKind.Vent
            : _scrubberQuery.HasComp(uid) ? MapAssistDeviceKind.Scrubber
            : _alarmQuery.HasComp(uid) ? MapAssistDeviceKind.Alarm
            : MapAssistDeviceKind.Receiver;
        var needs = _receiverQuery.TryComp(uid, out var receiver)
                    && receiver.NeedsPower
                    && !receiver.PowerDisabled;
        if (!needs && kind == MapAssistDeviceKind.Receiver)
            return;

        var device = new MapAssistWork.Device
        {
            Uid = uid,
            Cell = cell,
            Facing = facing,
            Kind = kind,
            Duct = duct,
            Input = needs ? receiver?.Provider?.Net as INodeGroup : null,
            Watts = needs ? Demand(uid, receiver!) : 0,
            Powered = !needs,
        };

        if (needs)
            work.Receivers.Add(device);

        switch (kind)
        {
            case MapAssistDeviceKind.Vent:
                work.Vents.Add(device);
                break;
            case MapAssistDeviceKind.Scrubber:
                work.Scrubbers.Add(device);
                break;
            case MapAssistDeviceKind.Alarm:
                work.Alarms.Add(device);
                break;
        }
    }

    private float Demand(EntityUid uid, ApcPowerReceiverComponent receiver)
    {
        if (LifeStage(uid) >= EntityLifeStage.MapInitialized
            || !_lightQuery.TryComp(uid, out var light)
            || light.HasLampOnSpawn is not { } bulb
            || !_prototypes.TryIndex(bulb, out var prototype)
            || !prototype.TryComp<LightBulbComponent>(out var lamp, Factory))
        {
            return receiver.Load;
        }

        return lamp.PowerUse;
    }

    private static IEnumerable<bool> FindRooms(MapAssistWork work)
    {
        var seen = new bool[work.Floor.Length];
        var equipped = new HashSet<int>();
        foreach (var device in work.Vents)
            equipped.Add(device.Cell);
        foreach (var device in work.Scrubbers)
            equipped.Add(device.Cell);

        var stack = new Stack<int>();
        var passed = 0;
        foreach (var start in work.Cells)
        {
            if (seen[start] || !work.Floor[start] || work.Blocked[start] == MapAssistWork.Sealed)
                continue;

            var region = new MapAssistWork.Region();
            var used = false;
            seen[start] = true;
            stack.Push(start);
            while (stack.TryPop(out var cell))
            {
                region.Cells.Add(cell);
                used |= equipped.Contains(cell);
                if (Spread(work, region, cell, seen, stack))
                    region.Exposed++;
                if (++passed % CellBatch == 0)
                    yield return true;
            }

            if (region.Exposed * 2 > region.Cells.Count && !used)
                continue;

            foreach (var cell in region.Cells)
                work.Room[cell] = work.Rooms.Count;
            work.Rooms.Add(region);
        }

        NameRooms(work);
        yield return true;
    }

    private static bool Spread(MapAssistWork work, MapAssistWork.Region region, int cell, bool[] seen, Stack<int> stack)
    {
        var exposed = false;
        for (var i = 0; i < MapAssistWork.Directions; i++)
        {
            var next = work.Neighbor(cell, i);
            if ((work.Blocked[cell] & (1 << i)) != 0 || (work.Blocked[next] & (1 << (i ^ 1))) != 0)
                continue;

            if (!work.Floor[next])
            {
                exposed = true;
                region.Holes.Add(next);
                continue;
            }

            if (seen[next])
                continue;

            seen[next] = true;
            stack.Push(next);
        }

        return exposed;
    }

    private static void NameRooms(MapAssistWork work)
    {
        foreach (var (cell, name, key) in work.Beacons)
        {
            var room = work.RoomOf(cell, Direction.South);
            if (room == MapAssist.NoRoom || work.Rooms[room].Info is not { Name: null, NameKey: null } info)
                continue;

            info.Name = name;
            info.NameKey = key;
        }

        foreach (var cell in work.Miners)
        {
            if (work.Room[cell] != MapAssist.NoRoom)
                work.Rooms[work.Room[cell]].Miner = true;
        }

        for (var i = 0; i < work.Rooms.Count; i++)
        {
            var region = work.Rooms[i];
            var center = Vector2i.Zero;
            foreach (var cell in region.Cells)
                center += work.Tile(cell);
            center /= region.Cells.Count;

            var label = region.Cells[0];
            foreach (var cell in region.Cells)
            {
                if ((work.Tile(cell) - center).LengthSquared < (work.Tile(label) - center).LengthSquared)
                    label = cell;
            }

            region.Info.Number = i + 1;
            region.Info.Label = work.Tile(label);
            region.Info.Minor = region.Miner || region.Cells.Count < MinorRoom;
            region.Info.Leak = region.Holes.Count > 0;
        }
    }
}
