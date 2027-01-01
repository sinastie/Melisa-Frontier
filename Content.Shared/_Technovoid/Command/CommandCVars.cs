using Robust.Shared.Configuration;

namespace Content.Shared._Technovoid.Command;

[CVarDefs]
public sealed class CommandCVars
{
    public static readonly CVarDef<int> PanelScale =
        CVarDef.Create("technovoid.command_scale", 100, CVar.CLIENT | CVar.ARCHIVE);
}
