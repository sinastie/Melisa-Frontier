using System.Numerics;
using Content.Client._Technovoid.Tattoo.Canvas;
using Content.Shared._Technovoid.Tattoo;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Tattoo.Studio;

public enum TattooDrag : byte
{
    None,
    Press,
    Pan,
    Paint,
    Haul,
}

public sealed partial class TattooStage
{
    private const float Brim = 40f;
    private const float BrimWait = 0.45f;
    private const float Slack = 3f;
    private const float KnobReach = 13f;
    private const float RubFade = 0.09f;
    private const float WheelIn = 1.12f;
    private const float WheelOut = 0.89f;

    public static readonly TattooSide[] Around = { TattooSide.South, TattooSide.East, TattooSide.North, TattooSide.West };

    private readonly IInputManager _input = IoCManager.Resolve<IInputManager>();

    private TattooDrag _drag;
    private Keyboard.Key _button;
    private Vector2? _mouse;
    private Vector2 _from;
    private Vector2i _last;
    private bool _moved;
    private bool _stirred;
    private bool _swapped;
    private float _waited;
    private float _rubbed;

    public event Action<string>? OnSay;
    public event Action<Color>? OnPicked;

    public bool Contact { get; private set; }
    public float Rub { get; private set; }
    public bool Buzzing => _canvas.Working || _drag == TattooDrag.Paint && _canvas is { Painting: true, Tool: TattooTool.Brush };

    private bool Over => UserInterfaceManager.CurrentlyHovered == this;

    private bool Reaching => _canvas.Stamp == null && (_canvas.Tool == TattooTool.Hand ||
        _input.IsKeyDown(Keyboard.Key.Control) || _input.IsKeyDown(Keyboard.Key.LSystem));

    public void Next(int step)
    {
        Turn(Around[(Array.IndexOf(Around, _canvas.Side) + step + Around.Length) % Around.Length]);
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (_drag != TattooDrag.None)
            return;
        var left = _input.IsKeyDown(Keyboard.Key.MouseLeft);
        if (!left && !_input.IsKeyDown(Keyboard.Key.MouseRight))
            return;
        args.Handle();
        _button = left ? Keyboard.Key.MouseLeft : Keyboard.Key.MouseRight;
        _from = args.RelativePixelPosition;
        _mouse = _from;
        _moved = false;
        _drag = left ? Press(_from) : TattooDrag.Pan;
    }

    private TattooDrag Press(Vector2 at)
    {
        if (_canvas.Busy)
            return TattooDrag.Press;
        var dot = Dot(at);
        if (_canvas.Stamp != null)
        {
            _canvas.Print(dot, _input.IsKeyDown(Keyboard.Key.Shift));
            return TattooDrag.Press;
        }
        if (Reaching)
            return _canvas.Grab(World(at), dot, OnKnob(at)) ? TattooDrag.Haul : TattooDrag.Press;
        if (dot.X < 0 || dot.Y < 0 || dot.X >= _canvas.Dots || dot.Y >= _canvas.Dots)
            return TattooDrag.Press;
        switch (_canvas.Tool)
        {
            case TattooTool.Picker:
                if (_canvas.Picked(dot) is { } ink)
                    OnPicked?.Invoke(ink);
                else
                    OnSay?.Invoke(Loc.GetString("tattoo-say-no-ink"));
                return TattooDrag.Press;
            case TattooTool.Fill:
                _canvas.Flood(dot);
                return TattooDrag.Press;
        }
        Mark(_canvas.Touch(dot), 1);
        _last = dot;
        return _canvas.Painting ? TattooDrag.Paint : TattooDrag.Press;
    }

    private void Mark(bool hit, int steps)
    {
        Contact = hit;
        if (_canvas.Tool != TattooTool.Eraser)
            return;
        Rub = hit ? Math.Clamp(0.12f + steps * 0.05f, 0.12f, 0.4f) : 0f;
        _rubbed = 0f;
    }

    private bool OnKnob(Vector2 at)
    {
        return _canvas.Pick is { } pick && _canvas.Cage(pick) is { } cage &&
            (at - Spot(new Vector2(cage.Right, cage.Bottom))).Length() < KnobReach * UIScale;
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        _mouse = args.RelativePixelPosition;
        _stirred = true;
        switch (_drag)
        {
            case TattooDrag.Pan:
                _camera.Move(-args.Relative / _camera.Zoom);
                break;
            case TattooDrag.Paint when _canvas.Painting && Dot(args.RelativePixelPosition) is var dot && dot != _last:
                Mark(_canvas.Drag(dot), Math.Max(Math.Abs(dot.X - _last.X), Math.Abs(dot.Y - _last.Y)));
                _last = dot;
                break;
        }
    }

    public void Follow()
    {
        var shape = _canvas.Held ? CursorShape.Move : Over && Reaching && !_canvas.Busy ? CursorShape.Hand : CursorShape.Arrow;
        if (DefaultCursorShape != shape)
            DefaultCursorShape = shape;
        if (!_stirred)
            return;
        _stirred = false;
        if (_drag == TattooDrag.None)
            _canvas.Point(Over && Reaching && _mouse is { } at ? Dot(at) : null);
        else
            Haul();
    }

    private void Haul()
    {
        if (_mouse is not { } at || !_canvas.Held || _camera.Flying)
            return;
        _moved |= (at - _from).Length() > Slack * UIScale;
        if (_moved)
            _canvas.Pull(World(at));
    }

    private void Drop()
    {
        var drag = _drag;
        _drag = TattooDrag.None;
        _stirred = true;
        Contact = false;
        if (drag == TattooDrag.Paint)
            _canvas.Lift();
        if (drag != TattooDrag.Haul)
            return;
        Haul();
        _canvas.Release();
    }

    protected override void MouseExited()
    {
        base.MouseExited();
        _stirred = true;
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);
        args.Handle();
        if (args.Delta.Y != 0f)
            _camera.Magnify(args.Delta.Y > 0f ? WheelIn : WheelOut, args.RelativePosition - Size / 2f);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _camera.Update(args.DeltaSeconds);
        _rubbed += args.DeltaSeconds;
        if (_rubbed > RubFade)
            Rub = 0f;
        if (_drag != TattooDrag.None && !_input.IsKeyDown(_button))
            Drop();
        if (_swapped && !_camera.Flying)
        {
            _swapped = false;
            _stirred = true;
        }
        Brink(args.DeltaSeconds);
    }

    private void Brink(float seconds)
    {
        var step = 0;
        if (_canvas.Hauling && !_camera.Flying && _mouse is { } at)
            step = at.X < Brim * UIScale ? -1 : at.X > PixelSize.X - Brim * UIScale ? 1 : 0;
        _waited = step == 0 ? 0f : _waited + seconds;
        if (_waited < BrimWait)
            return;
        _waited = 0f;
        Next(step);
    }
}
