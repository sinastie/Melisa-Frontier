using System.Linq;
using Content.Shared._Technovoid.Diseases;
using Robust.Shared.Console;

namespace Content.Client._Technovoid.Diseases.Glitches;

public sealed partial class GlitchCommand : LocalizedEntityCommands
{
    [Dependency] private GlitchSystem _glitches = default!;

    public override string Command => "technovoidglitch";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1 || !Enum.TryParse<DiseaseVision>(args[0], true, out var vision) || !GlitchSystem.Visions.Contains(vision))
        {
            shell.WriteError(Loc.GetString("cmd-technovoidglitch-none", ("kinds", string.Join(", ", GlitchSystem.Visions))));
            return;
        }

        if (!_glitches.Force(vision))
            shell.WriteError(Loc.GetString("cmd-technovoidglitch-fail"));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(GlitchSystem.Visions.Select(vision => vision.ToString()), Loc.GetString("cmd-technovoidglitch-help"))
            : CompletionResult.Empty;
    }
}
