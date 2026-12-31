using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Map;

namespace Content.Server._Technovoid.Mapping;

[AdminCommand(AdminFlags.Mapping)]
public sealed partial class GridGlueCommand : LocalizedEntityCommands
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private GridGlueSystem _glue = default!;

    public override string Command => "gridglue";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length > 1)
        {
            shell.WriteError(Help);
            return;
        }

        var player = EntityManager.GetComponentOrNull<TransformComponent>(shell.Player?.AttachedEntity);
        EntityUid? map = null;
        if (args.Length == 0)
            map = player?.MapUid;
        else if (int.TryParse(args[0], out var id))
            _map.TryGetMap(new MapId(id), out map);

        if (map is not { } target)
        {
            shell.WriteError(Loc.GetString("cmd-gridglue-no-map"));
            return;
        }

        var (joined, left) = _glue.JoinAll(target, player?.MapUid == target ? _transform.GetWorldPosition(player) : null);
        shell.WriteLine(Loc.GetString("cmd-gridglue-result", ("joined", joined), ("left", left)));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(CompletionHelper.MapIds(EntityManager), Loc.GetString("cmd-gridglue-hint"))
            : CompletionResult.Empty;
    }
}
