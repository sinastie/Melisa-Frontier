using System.Linq;
using Content.Shared._Technovoid.Mapping.Assist;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.NodeContainer.NodeGroups;

namespace Content.Server._Technovoid.Mapping.Assist;

public sealed partial class MapAssistSystem
{
    private static readonly int[] PipeSides = { 0, 1, 3, 2 };

    private IEnumerable<bool> CheckAtmos(MapAssistWork work)
    {
        var flows = TraceFlows(work);
        yield return true;

        var steps = new List<MapAssistStep> { CheckHull(work), CheckDucts(work, flows, MapAssistFlow.Supply) };
        yield return true;

        steps.Add(CheckDucts(work, flows, MapAssistFlow.Exhaust));
        yield return true;

        steps.Add(CheckOpenEnds(work));
        steps.Add(CheckAlarms(work));
        steps.Add(CheckFirelocks(work));
        work.Report.Atmos = steps.ToArray();
        yield return true;
    }

    private static Dictionary<INodeGroup, MapAssistFlow> TraceFlows(MapAssistWork work)
    {
        var flows = new Dictionary<INodeGroup, MapAssistFlow>();
        void Mark(INodeGroup? net, MapAssistFlow flow)
        {
            if (net == null)
                return;

            var root = work.Root(net);
            flows[root] = flows.GetValueOrDefault(root) | flow;
        }

        foreach (var (net, filled) in work.Canisters)
            Mark(net, filled ? MapAssistFlow.Supply : MapAssistFlow.Exhaust);

        foreach (var (cell, net) in work.Outlets)
        {
            var room = work.Room[cell];
            if (room == MapAssist.NoRoom)
                Mark(net, MapAssistFlow.Exhaust);
            else if (work.Rooms[room].Miner)
                Mark(net, MapAssistFlow.Supply);
        }

        foreach (var device in work.Vents.Concat(work.Scrubbers))
        {
            var room = work.Room[device.Cell];
            if (room != MapAssist.NoRoom && work.Rooms[room].Miner)
                Mark(device.Duct, MapAssistFlow.Supply);
        }

        foreach (var pipe in work.Pipes)
            work.Flow[pipe.Cell] |= flows.GetValueOrDefault(work.Root(pipe.Group));

        work.Report.Pipes = work.Pipes
            .Where(pipe => pipe.Links != PipeDirection.None)
            .Select(pipe => new MapAssistPipe(work.Tile(pipe.Cell), pipe.Links, pipe.Layer, flows.GetValueOrDefault(work.Root(pipe.Group))))
            .ToArray();
        return flows;
    }

    private static MapAssistStep CheckHull(MapAssistWork work)
    {
        var step = new MapAssistStep { Kind = MapAssistStepKind.Hull };
        for (var i = 0; i < work.Rooms.Count; i++)
        {
            var region = work.Rooms[i];
            if (region.Holes.Count == 0)
            {
                if (region.Info.Minor)
                    continue;

                step.Total++;
                step.Done++;
                continue;
            }

            step.Total++;
            step.Issues.Add(new MapAssistIssue
            {
                Problem = MapAssistProblem.HullLeak,
                Bad = true,
                Room = i,
                Count = region.Holes.Count,
                Cells = work.Tiles(region.Holes.ToList(), CellLimit),
            });
        }

        return step;
    }

    private static MapAssistStep CheckDucts(MapAssistWork work, Dictionary<INodeGroup, MapAssistFlow> flows, MapAssistFlow flow)
    {
        var supply = flow == MapAssistFlow.Supply;
        var devices = supply ? work.Vents : work.Scrubbers;
        var others = supply ? work.Scrubbers : work.Vents;
        var foreign = others.Where(device => device.Duct != null).Select(device => work.Root(device.Duct!)).ToHashSet();
        var ready = flows.Values.Any(value => (value & flow) != 0);
        var step = new MapAssistStep { Kind = supply ? MapAssistStepKind.Supply : MapAssistStepKind.Exhaust };
        if (!ready && work.Rooms.Any(region => region.Counted))
        {
            step.Issues.Add(new MapAssistIssue
            {
                Problem = supply ? MapAssistProblem.SupplySourceMissing : MapAssistProblem.ExhaustSinkMissing,
                Bad = true,
            });
        }

        bool Flows(INodeGroup? net) => net != null && (flows.GetValueOrDefault(work.Root(net)) & flow) != 0;

        for (var i = 0; i < work.Rooms.Count; i++)
        {
            var region = work.Rooms[i];
            if (!region.Counted)
                continue;

            step.Total++;
            var found = devices.Where(device => work.Room[device.Cell] == i).ToList();
            var fits = found.Any(device => Flows(device.Duct))
                       || supply && work.Outlets.Any(outlet => work.Room[outlet.Cell] == i && Flows(outlet.Group));
            if (supply)
                region.Info.Vent = fits;
            else
                region.Info.Scrubber = fits;

            if (fits)
            {
                step.Done++;
                continue;
            }

            if (!ready)
                continue;

            if (found.Count == 0)
            {
                step.Issues.Add(new MapAssistIssue
                {
                    Problem = supply ? MapAssistProblem.VentMissing : MapAssistProblem.ScrubberMissing,
                    Bad = supply,
                    Room = i,
                    Cells = new[] { region.Info.Label },
                });
                continue;
            }

            var device = found[0];
            var wrong = device.Duct != null && (foreign.Contains(work.Root(device.Duct)) || flows.ContainsKey(work.Root(device.Duct)));
            var issue = At(work, supply
                ? wrong ? MapAssistProblem.VentWrongPipe : MapAssistProblem.VentDetached
                : wrong ? MapAssistProblem.ScrubberWrongPipe : MapAssistProblem.ScrubberDetached, true, device);
            var path = work.PathToPipe(device.Cell, flow);
            issue.Path = work.Tiles(path);
            issue.Missing = Math.Max(0, path.Count - 2);
            step.Issues.Add(issue);
        }

        return step;
    }

    private static MapAssistStep CheckOpenEnds(MapAssistWork work)
    {
        var step = new MapAssistStep { Kind = MapAssistStepKind.OpenEnds, Total = 1 };
        var links = new Dictionary<(int Cell, AtmosPipeLayer Layer), PipeDirection>();
        foreach (var pipe in work.Pipes)
        {
            var key = (pipe.Cell, pipe.Layer);
            links[key] = links.GetValueOrDefault(key) | pipe.Links;
        }

        var ends = new List<int>();
        foreach (var group in work.Pipes.Where(pipe => pipe.Plain).GroupBy(pipe => pipe.Uid))
        {
            var sides = 0;
            var joined = 0;
            var cell = 0;
            foreach (var pipe in group)
            {
                cell = pipe.Cell;
                for (var i = 0; i < PipeSides.Length; i++)
                {
                    if (((int) pipe.Links & (1 << i)) == 0)
                        continue;

                    sides++;
                    var next = links.GetValueOrDefault((work.Neighbor(cell, PipeSides[i]), pipe.Layer));
                    if (((int) next & (1 << (i ^ 1))) != 0)
                        joined++;
                }
            }

            if (joined < Math.Min(2, sides))
                ends.Add(cell);
        }

        if (ends.Count == 0)
        {
            step.Done = 1;
            return step;
        }

        step.Issues.Add(new MapAssistIssue
        {
            Problem = MapAssistProblem.OpenEnds,
            Count = ends.Count,
            Cells = work.Tiles(ends, CellLimit),
        });
        return step;
    }

    private MapAssistStep CheckAlarms(MapAssistWork work)
    {
        var step = new MapAssistStep { Kind = MapAssistStepKind.Alarms };
        var alarms = work.Alarms.ToLookup(device => work.RoomOf(device.Cell, device.Facing));
        var monitors = work.Monitors.ToLookup(monitor => work.Room[monitor.Cell], monitor => monitor.Uid);
        for (var i = 0; i < work.Rooms.Count; i++)
        {
            var region = work.Rooms[i];
            if (!region.Counted)
                continue;

            step.Total++;
            var found = alarms[i].ToList();
            foreach (var alarm in found)
            {
                work.Links[alarm.Uid] = monitors[i].ToList();
                alarm.Linked = Exists(alarm.Uid) && _devices.GetAllDevices(alarm.Uid).Any();
            }

            if (found.Any(alarm => alarm.Linked))
            {
                step.Done++;
                continue;
            }

            if (found.Count == 0)
            {
                step.Issues.Add(new MapAssistIssue
                {
                    Problem = MapAssistProblem.AlarmMissing,
                    Room = i,
                    Cells = new[] { region.Info.Label },
                });
                continue;
            }

            var issue = At(work, MapAssistProblem.AlarmUnlinked, false, found[0]);
            issue.Count = work.Links[found[0].Uid].Count;
            if (TryGetNetEntity(found[0].Uid, out var target))
                issue.Target = target;
            step.Issues.Add(issue);
        }

        return step;
    }

    private static MapAssistStep CheckFirelocks(MapAssistWork work)
    {
        var step = new MapAssistStep { Kind = MapAssistStepKind.Firelocks };
        var bare = new List<int>();
        foreach (var door in work.Doors)
        {
            var rooms = 0;
            var outside = false;
            for (var i = 0; i < MapAssistWork.Directions; i++)
            {
                var next = work.Neighbor(door, i);
                if (work.Room[next] != MapAssist.NoRoom)
                    rooms++;
                else if (!work.Floor[next] || work.Blocked[next] != MapAssistWork.Sealed)
                    outside = true;
            }

            if (outside || rooms < 2)
                continue;

            step.Total++;
            if (work.Firelocks.Contains(door))
                step.Done++;
            else
                bare.Add(door);
        }

        if (bare.Count > 0)
        {
            step.Issues.Add(new MapAssistIssue
            {
                Problem = MapAssistProblem.FirelockMissing,
                Count = bare.Count,
                Cells = work.Tiles(bare, CellLimit),
            });
        }

        return step;
    }

    private void Finish(MapAssistWork work)
    {
        var report = work.Report;
        Number(report.Power);
        Number(report.Atmos);
        report.Rooms = work.Rooms.Select(region => region.Info).ToArray();
        report.Tiles = work.Tiles(work.Cells);
        report.TileFlags = new MapAssistTile[work.Cells.Count];
        report.TileRooms = new short[work.Cells.Count];
        for (var i = 0; i < work.Cells.Count; i++)
        {
            var cell = work.Cells[i];
            report.TileFlags[i] = work.Flags[cell];
            if (work.Blocked[cell] == MapAssistWork.Sealed)
                report.TileFlags[i] |= MapAssistTile.Solid;
            report.TileRooms[i] = (short) work.Room[cell];
        }

        var devices = new List<MapAssistDevice>();
        void Add(MapAssistWork.Device device, bool input, bool output)
        {
            if (TryGetNetEntity(device.Uid, out var net))
                devices.Add(new MapAssistDevice(net.Value, work.Tile(device.Cell), device.Kind, input, output, (int) device.Watts));
        }

        foreach (var generator in work.Generators)
            Add(generator, IsCabled(work, generator.Input), true);
        foreach (var transfer in work.Transfers.Where(device => device.Kind != MapAssistDeviceKind.Generator))
            Add(transfer, IsLive(work, transfer.Input), IsCabled(work, transfer.Output) || transfer.Served > 0);
        foreach (var receiver in work.Receivers.Where(device => device.Kind == MapAssistDeviceKind.Receiver))
            Add(receiver, receiver.Powered, true);
        foreach (var vent in work.Vents)
            Add(vent, vent.Powered, (FlowOf(work, vent) & MapAssistFlow.Supply) != 0);
        foreach (var scrubber in work.Scrubbers)
            Add(scrubber, scrubber.Powered, (FlowOf(work, scrubber) & MapAssistFlow.Exhaust) != 0);
        foreach (var alarm in work.Alarms)
            Add(alarm, alarm.Powered, alarm.Linked);
        report.Devices = devices.ToArray();
    }

    private static MapAssistFlow FlowOf(MapAssistWork work, MapAssistWork.Device device)
    {
        return device.Duct == null ? MapAssistFlow.None : work.Flow[device.Cell];
    }

    private static void Number(MapAssistStep[] steps)
    {
        var number = 1;
        foreach (var step in steps)
        {
            foreach (var issue in step.Issues)
                issue.Number = number++;
        }
    }
}
