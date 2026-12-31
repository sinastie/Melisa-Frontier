using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server._Technovoid.RestartNotice;

[AdminCommand(AdminFlags.Host)]
public sealed partial class RestartNoticeCommand : LocalizedEntityCommands
{
    private const string OffArg = "off";
    private const int MaxSeconds = 7200;

    [Dependency] private RestartNoticeSystem _notice = default!;

    public override string Command => "restartnotice";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length == 1 && args[0] == OffArg)
            _notice.Cancel();
        else if (args.Length == 1 && int.TryParse(args[0], out var seconds) && seconds is > 0 and <= MaxSeconds)
            _notice.Schedule(TimeSpan.FromSeconds(seconds));
        else
            shell.WriteError(Help);
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(new[] { OffArg }, Loc.GetString("cmd-restartnotice-hint"))
            : CompletionResult.Empty;
    }
}
