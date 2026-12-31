using System.Linq;
using Content.Shared._Technovoid.Mapping.Assist;
using Content.Shared.NodeContainer.NodeGroups;

namespace Content.Server._Technovoid.Mapping.Assist;

public sealed partial class MapAssistSystem
{
    private const int CellLimit = 64;

    private static IEnumerable<bool> CheckPower(MapAssistWork work)
    {
        Energize(work);
        yield return true;

        var substations = work.Transfers.Where(device => device.Kind == MapAssistDeviceKind.Substation).ToList();
        var apcs = work.Transfers.Where(device => device.Kind == MapAssistDeviceKind.Apc).ToList();
        var steps = new List<MapAssistStep>
        {
            CheckGenerators(work),
            CheckSubstations(work, substations),
        };
        yield return true;

        steps.Add(CheckApcs(work, apcs, substations.Count > 0));
        yield return true;

        steps.Add(CheckReceivers(work));
        yield return true;

        steps.Add(CheckOrphans(work));
        work.Report.Power = steps.ToArray();
        work.Report.Load = work.ConsumerLoad + work.Receivers.Sum(device => device.Watts);
        work.Report.Supply = work.Generators.Where(device => IsCabled(work, device.Input)).Sum(device => device.Watts);
    }

    private static void Energize(MapAssistWork work)
    {
        var queue = new Queue<INodeGroup>();
        foreach (var generator in work.Generators)
        {
            if (generator.Input is { } net && work.Live.Add(net))
                queue.Enqueue(net);
        }

        while (queue.TryDequeue(out var net))
        {
            foreach (var transfer in work.Transfers)
            {
                if (ReferenceEquals(transfer.Input, net) && transfer.Output is { } output && work.Live.Add(output))
                    queue.Enqueue(output);
            }
        }

        foreach (var cable in work.Cables)
        {
            if (!work.Live.Contains(cable.Group))
                continue;

            work.Flags[cable.Cell] |= (MapAssistTile) ((byte) cable.Kind << 1);
            if (cable.Kind == MapAssistTile.Lv)
                Feed(work, cable.Cell, cable.Reach);
        }

        foreach (var transfer in work.Transfers)
        {
            if (transfer.Kind == MapAssistDeviceKind.Apc && IsLive(work, transfer.Input))
                Feed(work, transfer.Cell, transfer.Reach);
        }

        foreach (var device in work.Receivers)
            device.Powered = IsLive(work, device.Input);
    }

    private static void Feed(MapAssistWork work, int cell, int reach)
    {
        reach = Math.Min(reach, MapAssist.Reach);
        var center = work.Tile(cell);
        for (var x = -reach; x <= reach; x++)
        {
            for (var y = -reach; y <= reach; y++)
            {
                if (x * x + y * y <= reach * reach && work.TryIndex(center + new Vector2i(x, y), out var near))
                    work.Flags[near] |= MapAssistTile.Fed;
            }
        }
    }

    private static bool IsLive(MapAssistWork work, INodeGroup? net)
    {
        return net != null && work.Live.Contains(net);
    }

    private static bool IsCabled(MapAssistWork work, INodeGroup? net)
    {
        return net != null && work.Cabled.Contains(net);
    }

    private static MapAssistStep CheckGenerators(MapAssistWork work)
    {
        var step = new MapAssistStep
        {
            Kind = MapAssistStepKind.Generator,
            Total = Math.Max(1, work.Generators.Count),
        };
        if (work.Generators.Count == 0)
            step.Issues.Add(new MapAssistIssue { Problem = MapAssistProblem.GeneratorMissing, Bad = true });

        foreach (var generator in work.Generators)
        {
            if (IsCabled(work, generator.Input))
                step.Done++;
            else
                step.Issues.Add(At(work, MapAssistProblem.GeneratorLoose, true, generator));
        }

        return step;
    }

    private static MapAssistStep CheckSubstations(MapAssistWork work, List<MapAssistWork.Device> substations)
    {
        var step = new MapAssistStep
        {
            Kind = MapAssistStepKind.Substation,
            Total = Math.Max(1, substations.Count),
        };
        if (substations.Count == 0)
        {
            if (work.Cables.Any(cable => cable.Kind == MapAssistTile.Mv && work.Live.Contains(cable.Group)))
                step.Done = 1;
            else
                step.Issues.Add(new MapAssistIssue { Problem = MapAssistProblem.SubstationMissing, Bad = work.Generators.Count > 0 });
        }

        foreach (var substation in substations)
        {
            if (!IsLive(work, substation.Input))
            {
                var issue = At(work, MapAssistProblem.SubstationNoInput, true, substation);
                Route(work, step, issue, substation.Cell, MapAssistTile.Hv);
            }
            else if (!IsCabled(work, substation.Output))
                step.Issues.Add(At(work, MapAssistProblem.SubstationNoOutput, true, substation));
            else
                step.Done++;
        }

        return step;
    }

    private static MapAssistStep CheckApcs(MapAssistWork work, List<MapAssistWork.Device> apcs, bool substations)
    {
        var step = new MapAssistStep
        {
            Kind = MapAssistStepKind.Apc,
            Total = Math.Max(1, apcs.Count),
        };
        if (apcs.Count == 0)
            step.Issues.Add(new MapAssistIssue { Problem = MapAssistProblem.ApcMissing, Bad = substations });

        foreach (var apc in apcs)
        {
            if (!IsLive(work, apc.Input))
            {
                var issue = At(work, MapAssistProblem.ApcNoInput, true, apc);
                Route(work, step, issue, apc.Cell, MapAssistTile.Mv);
            }
            else if (!IsCabled(work, apc.Output) && apc.Served == 0)
                step.Issues.Add(At(work, MapAssistProblem.ApcNoOutput, true, apc));
            else
                step.Done++;
        }

        return step;
    }

    private static MapAssistStep CheckReceivers(MapAssistWork work)
    {
        var step = new MapAssistStep
        {
            Kind = MapAssistStepKind.Devices,
            Done = work.Receivers.Count(device => device.Powered),
            Total = work.Receivers.Count,
        };
        var hungry = work.Receivers
            .Where(device => !device.Powered)
            .GroupBy(device => work.RoomOf(device.Cell, device.Facing));
        foreach (var group in hungry)
        {
            var devices = group.ToList();
            var first = devices[0].Cell;
            var path = work.PathToCable(first, MapAssistTile.LvLive);
            var start = path.FindLastIndex(cell => work.Distance(cell, first) <= MapAssist.Reach);
            step.Issues.Add(new MapAssistIssue
            {
                Problem = MapAssistProblem.DevicesUnpowered,
                Bad = true,
                Room = group.Key,
                Count = devices.Count,
                Cells = work.Tiles(devices.Select(device => device.Cell).Distinct().ToList(), CellLimit),
                Path = start < 0 ? Array.Empty<Vector2i>() : work.Tiles(path.GetRange(start, path.Count - start)),
            });
        }

        return step;
    }

    private static MapAssistStep CheckOrphans(MapAssistWork work)
    {
        var step = new MapAssistStep { Kind = MapAssistStepKind.Orphans, Total = 1 };
        var used = new HashSet<INodeGroup>();
        foreach (var device in work.Generators.Concat(work.Transfers))
        {
            if (device.Input != null)
                used.Add(device.Input);
            if (device.Output != null)
                used.Add(device.Output);
        }

        var powered = work.Cables
            .Where(cable => work.Live.Contains(cable.Group))
            .Select(cable => cable.Kind)
            .ToHashSet();
        var orphans = work.Cables
            .Where(cable => powered.Contains(cable.Kind) && !work.Live.Contains(cable.Group) && !used.Contains(cable.Group))
            .GroupBy(cable => cable.Group);
        foreach (var orphan in orphans)
        {
            var cables = orphan.ToList();
            step.Issues.Add(new MapAssistIssue
            {
                Problem = cables[0].Kind switch
                {
                    MapAssistTile.Hv => MapAssistProblem.OrphanHv,
                    MapAssistTile.Mv => MapAssistProblem.OrphanMv,
                    _ => MapAssistProblem.OrphanLv,
                },
                Room = work.RoomOf(cables[0].Cell, Direction.South),
                Count = cables.Count,
                Cells = work.Tiles(cables.Select(cable => cable.Cell).ToList(), CellLimit),
            });
        }

        step.Done = step.Issues.Count == 0 ? 1 : 0;
        return step;
    }

    private static MapAssistIssue At(MapAssistWork work, MapAssistProblem problem, bool bad, MapAssistWork.Device device)
    {
        return new MapAssistIssue
        {
            Problem = problem,
            Bad = bad,
            Room = work.RoomOf(device.Cell, device.Facing),
            Cells = new[] { work.Tile(device.Cell) },
        };
    }

    private static void Route(MapAssistWork work, MapAssistStep step, MapAssistIssue issue, int from, MapAssistTile kind)
    {
        var path = work.PathToCable(from, (MapAssistTile) ((byte) kind << 1));
        issue.Path = work.Tiles(path);
        issue.Missing = path.Count(cell => (work.Flags[cell] & kind) == 0);
        step.Issues.Add(issue);
    }
}
