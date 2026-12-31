using Content.Client._LuaM.UserInterface.Hud;
using Content.Shared._Technovoid.Mapping.Assist;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._Technovoid.Mapping.Assist;

public static class MapAssistText
{
    private static readonly EntProtoId CableHv = "CableHV";
    private static readonly EntProtoId CableMv = "CableMV";
    private static readonly EntProtoId CableLv = "CableApcExtension";
    private static readonly EntProtoId Generator = "PortableGeneratorPacman";
    private static readonly EntProtoId Substation = "SubstationBasic";
    private static readonly EntProtoId Apc = "APCBasic";
    private static readonly EntProtoId Wall = "WallSolid";
    private static readonly EntProtoId Port = "GasPort";
    private static readonly EntProtoId FullCanister = "AirCanister";
    private static readonly EntProtoId EmptyCanister = "StorageCanister";
    private static readonly EntProtoId Vent = "GasVentPump";
    private static readonly EntProtoId Scrubber = "GasVentScrubber";
    private static readonly EntProtoId Pipe = "GasPipeStraight";
    private static readonly EntProtoId Alarm = "AirAlarm";
    private static readonly EntProtoId Firelock = "Firelock";

    public static readonly Color Hv = StyleBoxLamp.Mix(HudPalette.Caution, HudPalette.Bad, 0.5f);
    public static readonly Color Mv = HudPalette.Caution;
    public static readonly Color Lv = HudPalette.Good;
    public static readonly Color Supply = HudPalette.Advisory;
    public static readonly Color Exhaust = StyleBoxLamp.Mix(HudPalette.Bad, HudPalette.Text, 0.8f);

    public static EntProtoId[] Tools(MapAssistProblem problem)
    {
        return problem switch
        {
            MapAssistProblem.GeneratorMissing => new[] { Generator },
            MapAssistProblem.GeneratorLoose or MapAssistProblem.SubstationNoInput or MapAssistProblem.OrphanHv => new[] { CableHv },
            MapAssistProblem.SubstationMissing => new[] { Substation },
            MapAssistProblem.SubstationNoOutput or MapAssistProblem.ApcNoInput or MapAssistProblem.OrphanMv => new[] { CableMv },
            MapAssistProblem.ApcMissing => new[] { Apc },
            MapAssistProblem.ApcNoOutput or MapAssistProblem.DevicesUnpowered or MapAssistProblem.OrphanLv => new[] { CableLv },
            MapAssistProblem.HullLeak => new[] { Wall },
            MapAssistProblem.SupplySourceMissing => new[] { Port, FullCanister },
            MapAssistProblem.ExhaustSinkMissing => new[] { Port, EmptyCanister },
            MapAssistProblem.VentMissing => new[] { Vent },
            MapAssistProblem.ScrubberMissing => new[] { Scrubber },
            MapAssistProblem.AlarmMissing => new[] { Alarm },
            MapAssistProblem.AlarmUnlinked => Array.Empty<EntProtoId>(),
            MapAssistProblem.FirelockMissing => new[] { Firelock },
            _ => new[] { Pipe },
        };
    }

    public static bool WholeRoom(MapAssistProblem problem)
    {
        return problem is MapAssistProblem.VentMissing or MapAssistProblem.ScrubberMissing or MapAssistProblem.AlarmMissing;
    }

    public static Color PathColor(MapAssistProblem problem)
    {
        return problem switch
        {
            MapAssistProblem.SubstationNoInput => Hv,
            MapAssistProblem.ApcNoInput => Mv,
            MapAssistProblem.DevicesUnpowered => Lv,
            MapAssistProblem.ScrubberDetached or MapAssistProblem.ScrubberWrongPipe => Exhaust,
            _ => Supply,
        };
    }

    public static string Step(MapAssistStepKind kind)
    {
        return Loc.GetString(string.Concat("map-assist-step-", CaseConversion.PascalToKebab(kind.ToString())));
    }

    public static string Title(MapAssistReportEvent report, MapAssistIssue issue)
    {
        return Loc.GetString(Key(issue.Problem), ("room", Room(report, issue.Room)), ("count", issue.Count));
    }

    public static string Fix(MapAssistIssue issue)
    {
        var route = issue.Problem switch
        {
            MapAssistProblem.SubstationNoInput => "map-assist-route-hv",
            MapAssistProblem.ApcNoInput => "map-assist-route-mv",
            MapAssistProblem.VentDetached or MapAssistProblem.VentWrongPipe => "map-assist-route-supply",
            MapAssistProblem.ScrubberDetached or MapAssistProblem.ScrubberWrongPipe => "map-assist-route-exhaust",
            _ => null,
        };
        if (route == null)
            return Loc.GetString(string.Concat(Key(issue.Problem), "-fix"), ("count", issue.Count));

        if (issue.Path.Length == 0)
            return Loc.GetString(string.Concat(route, "-lost"));

        return issue.Missing == 0
            ? Loc.GetString(string.Concat(route, "-near"))
            : Loc.GetString(route, ("count", issue.Missing));
    }

    public static string Room(MapAssistReportEvent report, int room)
    {
        if (room < 0 || room >= report.Rooms.Length)
            return Loc.GetString("map-assist-room-none");

        var info = report.Rooms[room];
        if (info.Name != null)
            return info.Name;

        return info.NameKey != null
            ? Loc.GetString(info.NameKey)
            : Loc.GetString("map-assist-room-number", ("number", info.Number));
    }

    private static string Key(MapAssistProblem problem)
    {
        return string.Concat("map-assist-problem-", CaseConversion.PascalToKebab(problem.ToString()));
    }
}
