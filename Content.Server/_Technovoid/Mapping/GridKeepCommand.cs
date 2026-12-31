using System.Linq;
using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._Technovoid.Mapping;

[AdminCommand(AdminFlags.Mapping)]
public sealed partial class GridKeepCommand : LocalizedEntityCommands
{
    [Dependency] private GridKeepSystem _kept = default!;

    private const string ListAction = "list";
    private const string SaveAction = "save";
    private const string UndoAction = "undo";
    private const string DropAction = "drop";

    public override string Command => "gridkeep";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        switch (args)
        {
            case []:
            case [ListAction]:
                List(shell);
                break;
            case [SaveAction]:
                shell.WriteLine(Loc.GetString("cmd-gridkeep-saved", ("count", _kept.SaveAll(true))));
                break;
            case [UndoAction, var key]:
                Report(shell, _kept.Undo(key), "cmd-gridkeep-undone", key);
                break;
            case [UndoAction, var key, var copy]:
                Report(shell, _kept.Undo(key, copy), "cmd-gridkeep-undone", key);
                break;
            case [DropAction, var key]:
                Report(shell, _kept.Forget(key), "cmd-gridkeep-dropped", key);
                break;
            default:
                shell.WriteError(Help);
                break;
        }
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHintOptions(new[] { ListAction, SaveAction, UndoAction, DropAction }, Loc.GetString("cmd-gridkeep-hint-action")),
            2 when args[0] is UndoAction or DropAction => CompletionResult.FromHintOptions(_kept.Stored(), Loc.GetString("cmd-gridkeep-hint-key")),
            3 when args[0] == UndoAction => CompletionResult.FromHintOptions(_kept.Copies(args[1]), Loc.GetString("cmd-gridkeep-hint-copy")),
            _ => CompletionResult.Empty,
        };
    }

    private void List(IConsoleShell shell)
    {
        var keys = _kept.Stored();
        if (keys.Count == 0)
        {
            shell.WriteLine(Loc.GetString("cmd-gridkeep-empty"));
            return;
        }

        foreach (var key in keys)
        {
            var name = _kept.Find(key) is { } live
                ? EntityManager.GetComponent<MetaDataComponent>(live).EntityName
                : Loc.GetString("cmd-gridkeep-away");
            shell.WriteLine(Loc.GetString("cmd-gridkeep-entry", ("key", key), ("name", name), ("copies", _kept.Copies(key).Count)));
        }
    }

    private void Report(IConsoleShell shell, bool done, string message, string key)
    {
        if (done)
            shell.WriteLine(Loc.GetString(message, ("key", key)));
        else
            shell.WriteError(Loc.GetString("cmd-gridkeep-missing", ("key", key)));
    }
}
