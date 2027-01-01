using System.Linq;
using System.Numerics;
using Content.Shared.Input;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using WorldEye = Robust.Shared.Graphics.Eye;

namespace Content.Client._Technovoid.Diseases.Glitches;

public sealed partial class GlitchAwaySystem : EntitySystem
{
    [Dependency] private IEyeManager _eyes = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IInputManager _keys = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private InputSystem _input = default!;

    private static readonly BoundKeyFunction[] Moves =
    [
        EngineKeyFunctions.MoveUp,
        EngineKeyFunctions.MoveDown,
        EngineKeyFunctions.MoveLeft,
        EngineKeyFunctions.MoveRight,
        EngineKeyFunctions.Walk,
        ContentKeyFunctions.Sprint,
    ];

    private static readonly BoundKeyFunction[] Deeds =
    [
        EngineKeyFunctions.Use,
        EngineKeyFunctions.UseSecondary,
        ContentKeyFunctions.ActivateItemInWorld,
        ContentKeyFunctions.AltActivateItemInWorld,
        ContentKeyFunctions.UseItemInHand,
        ContentKeyFunctions.AltUseItemInHand,
        ContentKeyFunctions.ThrowItemInHand,
        ContentKeyFunctions.Drop,
        ContentKeyFunctions.TryPullObject,
        ContentKeyFunctions.MovePulledObject,
        ContentKeyFunctions.ReleasePulledObject,
        ContentKeyFunctions.ToggleStanding,
        ContentKeyFunctions.ToggleAim,
        ContentKeyFunctions.RackGun,
        ContentKeyFunctions.Point,
        ContentKeyFunctions.MouseMiddle,
    ];

    private readonly HashSet<BoundKeyFunction> _held = new();
    private EntityUid _viewer;
    private WorldEye? _eye;

    public override void Shutdown()
    {
        base.Shutdown();
        Return();
    }

    public WorldEye? Leave(EntityUid viewer, MapCoordinates to)
    {
        if (_eye != null || _player.LocalEntity != viewer)
            return null;

        _held.Clear();
        foreach (var function in Moves.Concat(Deeds))
        {
            if (_input.CmdStates.GetState(function) != BoundKeyState.Down)
                continue;

            Send(function, BoundKeyState.Up);
            _held.Add(function);
        }

        var from = _eyes.CurrentEye;
        _viewer = viewer;
        _eye = new WorldEye
        {
            Position = to,
            Rotation = from.Rotation,
            Zoom = from.Zoom,
            DrawFov = from.DrawFov,
            DrawLight = from.DrawLight,
        };
        _eyes.CurrentEye = _eye;
        return _eye;
    }

    public void Return()
    {
        if (_eye is not { } eye)
            return;

        _eye = null;
        if (_eyes.CurrentEye == eye)
        {
            if (_player.LocalEntity is { } own && TryComp<EyeComponent>(own, out var comp))
                _eyes.CurrentEye = comp.Eye;
            else
                _eyes.ClearCurrentEye();
        }

        foreach (var function in Moves)
        {
            if (_held.Contains(function) && _player.LocalEntity == _viewer)
                Send(function, BoundKeyState.Down);
        }

        _held.Clear();
    }

    public bool Take(BoundKeyFunction function, BoundKeyState state)
    {
        if (_eye == null || !Moves.Contains(function) && !Deeds.Contains(function))
            return false;

        if (state == BoundKeyState.Down)
            _held.Add(function);
        else
            _held.Remove(function);

        return true;
    }

    public Vector2 Heading()
    {
        if (_eye == null)
            return Vector2.Zero;

        var way = new Vector2(Push(EngineKeyFunctions.MoveRight) - Push(EngineKeyFunctions.MoveLeft), Push(EngineKeyFunctions.MoveUp) - Push(EngineKeyFunctions.MoveDown));
        return way == Vector2.Zero ? way : (-_eye.Rotation).RotateVec(Vector2.Normalize(way));
    }

    public bool IsHeld(BoundKeyFunction function)
    {
        return _held.Contains(function);
    }

    private float Push(BoundKeyFunction function)
    {
        return _held.Contains(function) ? 1f : 0f;
    }

    private void Send(BoundKeyFunction function, BoundKeyState state)
    {
        var message = new ClientFullInputCmdMessage(_timing.CurTick, _timing.TickFraction, _keys.NetworkBindMap.KeyFunctionID(function))
        {
            State = state,
            Coordinates = EntityCoordinates.Invalid,
        };
        _input.HandleInputCommand(_player.LocalSession, function, message);
    }
}
