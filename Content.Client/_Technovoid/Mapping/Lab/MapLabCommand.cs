using Content.Shared.Administration;
using JetBrains.Annotations;
using Robust.Shared.Console;

namespace Content.Client._Technovoid.Mapping.Lab;

[UsedImplicitly, AnyCommand]
public sealed partial class MapLabCommand : LocalizedEntityCommands
{
    [Dependency] private MapLabSystem _lab = default!;

    public override string Command => "maplab";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (_lab.Allowed)
            _lab.ToggleStart();
        else
            shell.WriteError(Loc.GetString("maplab-not-allowed"));
    }
}
