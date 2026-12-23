using System.Numerics;
using Content.Shared._LuaM.CCVar;
using Content.Shared._LuaM.RpPanel;
using Content.Shared.Input;
using Content.Shared.Mobs.Systems;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Input.Binding;

namespace Content.Client._LuaM.RpPanel;

public sealed partial class RpWheelSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    public Vector2 ClickPosition { get; private set; }
    public TimeSpan CooldownEnd { get; set; }
    public bool SelfIntimate { get; set; }
    public bool TargetIntimate { get; set; }

    public override void Initialize()
    {
        base.Initialize();

        CommandBinds.Builder
            .Bind(ContentKeyFunctions.RpWheel, new PointerInputCmdHandler(OnWheel, outsidePrediction: true))
            .Register<RpWheelSystem>();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CommandBinds.Unregister<RpWheelSystem>();
    }

    private bool OnWheel(in PointerInputCmdHandler.PointerInputCmdArgs args)
    {
        var target = args.EntityUid;
        if (_player.LocalEntity is not { } user ||
            !HasComp<RpPanelOwnerComponent>(user) ||
            !HasComp<RpPanelOwnerComponent>(target) ||
            IsClientSide(target) ||
            !_cfg.GetCVar(LuaMCVars.RpPanelEnabled) ||
            _mobState.IsIncapacitated(user) ||
            _mobState.IsIncapacitated(target))
            return false;

        ClickPosition = args.ScreenCoordinates.Position;
        RaiseNetworkEvent(new RpWheelRequestEvent(GetNetEntity(target)));
        return true;
    }
}
