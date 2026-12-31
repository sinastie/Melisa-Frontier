using System.Globalization;
using System.Numerics;
using Content.Server._Technovoid.Mapping.Lab;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._Technovoid.Mapping;

public sealed partial class MapperGuardSystem
{
    private const string GhostCommand = "aghost";
    private const string TeleportCommand = "tp";

    private static readonly HashSet<string> Loaders = new() { "addmap", "loadmap", "loadgrid", "loadgridclean" };

    private static readonly Dictionary<string, Func<MapperGuardSystem, ICommonSession, List<string>, bool>> Rules = new()
    {
        [GhostCommand] = (_, _, _) => true,
        [TeleportCommand] = (_, _, _) => true,
        ["msay"] = (_, _, _) => true,
        ["deadmin"] = (_, _, _) => true,
        ["mapping"] = (_, _, _) => true,
        ["loadmap"] = (_, _, _) => true,
        ["lsmap"] = (_, _, _) => true,
        ["querymappaused"] = (_, _, _) => true,
        ["addmap"] = (_, _, args) => args.Count == 2 && bool.TryParse(args[1], out var raw) && raw,
        ["loadgrid"] = (guard, _, args) => guard.FreshMap(args, 0) || guard.FrozenMap(args, 0),
        ["loadgridclean"] = (guard, _, args) => guard.FreshMap(args, 0) || guard.FrozenMap(args, 0),
        ["rmmap"] = (guard, _, args) => guard.FrozenMap(args, 0),
        ["savemap"] = (guard, session, args) => guard.FrozenMap(args, 0) && guard.Writable(session, args, 1),
        ["setambientlight"] = (guard, _, args) => guard.FrozenMap(args, 0),
        ["toggleautosave"] = (guard, _, args) => guard.FrozenMap(args, 0),
        ["rmgrid"] = (guard, _, args) => guard.FrozenEntity(args, 0),
        ["savegrid"] = (guard, session, args) => guard.FrozenEntity(args, 0) && guard.Writable(session, args, 1),
        ["tpgrid"] = (guard, _, args) => guard.FrozenEntity(args, 0) && (args.Count < 4 || guard.FrozenMap(args, 3)),
        ["gridtc"] = (guard, _, args) => guard.FrozenEntity(args, 0),
        ["rename"] = (guard, _, args) => guard.FrozenEntity(args, 0),
        ["variantize"] = (guard, _, args) => guard.FrozenEntity(args, 0),
        ["colornetwork"] = (guard, _, args) => guard.FrozenEntity(args, 0),
        ["editdecal"] = (guard, _, args) => guard.FrozenEntity(args, 0),
        ["rmdecal"] = (guard, _, args) => guard.FrozenEntity(args, 1),
        ["adddecal"] = (guard, _, args) => guard.FrozenEntity(args, 3),
        ["fixrotations"] = (guard, session, args) => args.Count == 0 ? guard.Frozen(session.AttachedEntity) : guard.FrozenEntity(args, 0),
        ["tilewalls"] = (guard, session, args) => args.Count == 0 ? guard.Frozen(session.AttachedEntity) : guard.FrozenEntity(args, 0),
        ["tilereplace"] = (guard, session, args) => args.Count < 3 ? guard.Frozen(session.AttachedEntity) : guard.FrozenEntity(args, 0),
        ["gridglue"] = (guard, session, args) => args.Count == 0 ? guard.Frozen(session.AttachedEntity) : guard.FrozenMap(args, 0),
        ["mapassist"] = (guard, session, _) => guard.Frozen(session.AttachedEntity),
    };

    public static bool Knows(string command)
    {
        return Rules.ContainsKey(command);
    }

    public bool Allow(ICommonSession session, string text)
    {
        if (_admins.GetAdminData(session) is not { } data)
            return true;

        var args = new List<string>();
        CommandParsing.ParseArguments(text, args);
        if (args.Count == 0 || !Rules.TryGetValue(args[0], out var rule))
            return true;

        var command = args[0];
        args.RemoveAt(0);
        if (Loaders.Contains(command) && FreshMap(args, 0))
            Open(new MapId(int.Parse(args[0])));

        if (!data.MapperOnly)
            return true;

        switch (command)
        {
            case GhostCommand when HasComp<MapperGhostComponent>(session.AttachedEntity):
                Leave(session.AttachedEntity.Value);
                return false;
            case TeleportCommand when Destination(session, args) is { } target:
                if (!Enter(session, target.MapId, target.Position))
                    _console.WriteError(session, Loc.GetString("aghost-no-mind-self"));
                return false;
            case not (GhostCommand or TeleportCommand) when rule(this, session, args):
                return true;
        }

        _console.WriteError(session, Loc.GetString("mapper-guard-refused"));
        return false;
    }

    private MapCoordinates? Destination(ICommonSession session, List<string> args)
    {
        if (args.Count is < 2 or > 3 ||
            !float.TryParse(args[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ||
            !float.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y))
            return null;

        var map = args.Count == 3 ? ParseMap(args, 2) : CompOrNull<TransformComponent>(session.AttachedEntity)?.MapID;
        return map is { } id && Frozen(id) ? new MapCoordinates(new Vector2(x, y), id) : null;
    }

    private bool FreshMap(List<string> args, int index)
    {
        return ParseMap(args, index) is { } map && map != MapId.Nullspace && !_map.MapExists(map);
    }

    private bool FrozenMap(List<string> args, int index)
    {
        return ParseMap(args, index) is { } map && Frozen(map);
    }

    private bool FrozenEntity(List<string> args, int index)
    {
        return index < args.Count &&
               NetEntity.TryParse(args[index], out var net) &&
               TryGetEntity(net, out var uid) &&
               Frozen(uid);
    }

    private static MapId? ParseMap(List<string> args, int index)
    {
        return index < args.Count && int.TryParse(args[index], out var id) ? new MapId(id) : null;
    }

    private bool Writable(ICommonSession session, List<string> args, int index)
    {
        if (index >= args.Count)
            return false;

        var path = new ResPath(args[index]).ToRootedPath().Clean();
        return path.Extension == "yml" &&
               !path.TryRelativeTo(GridKeepSystem.Folder, out _) &&
               !path.TryRelativeTo(MapLabSystem.Folder, out _) &&
               (!_resources.UserData.Exists(path) || path.TryRelativeTo(new ResPath($"/{session.Name}"), out _));
    }
}
