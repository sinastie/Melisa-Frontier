using Content.Client.Administration.Managers;
using Content.Shared._LuaM.CCVar;
using Content.Shared.Input;
using Robust.Client.Console;
using Robust.Client.Input;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Input.Binding;

namespace Content.Client._Technovoid.AdminArrival;

public sealed partial class AdminGhostKeySystem : EntitySystem
{
    [Dependency] private IClientAdminManager _admins = default!;
    [Dependency] private IClientConsoleHost _console = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IInputManager _input = default!;

    private const string Command = "aghost";

    public override void Initialize()
    {
        base.Initialize();
        _input.SetInputCommand(ContentKeyFunctions.ToggleAdminGhost, InputCmdHandler.FromDelegate(_ => Toggle()));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _input.SetInputCommand(ContentKeyFunctions.ToggleAdminGhost, null);
    }

    private void Toggle()
    {
        if (!_config.GetCVar(LuaMCVars.AdminGhostKey)
            || !_admins.CanCommand(Command)
            || _input.GetKeyBindings(new BoundKeyFunction(Command)).Count > 0)
        {
            return;
        }

        _console.ExecuteCommand(Command);
    }
}
