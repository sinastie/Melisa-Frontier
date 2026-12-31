using System.Linq;
using System.Numerics;
using Content.Client._Technovoid.Tattoo.Canvas;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Content.Shared._Technovoid.Tattoo;
using Content.Shared.Humanoid;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Tattoo.Studio;

public sealed class TattooWindow : BaseWindow, IWindowPopoutExcluded
{
    private const float ResizeMargin = 6f;
    private const float LeftWidth = 196f;
    private const float RightWidth = 244f;
    private const float ThumbSide = 64f;
    private const float SayTime = 1.6f;

    private static readonly Vector2 Best = new(1180f, 740f);
    private static readonly Vector2 Least = new(860f, 540f);
    private static readonly Vector2 Around = new(24f, 24f);
    private static readonly Color Side = Color.FromHex("#0E1213");
    private static readonly Color OwnInk = Color.FromHex("#2F8F88");

    private static readonly LocId[] SideNames = { "tattoo-side-front", "tattoo-side-right", "tattoo-side-back", "tattoo-side-left" };

    private readonly IInputManager _input = IoCManager.Resolve<IInputManager>();
    private readonly IConfigurationManager _config = IoCManager.Resolve<IConfigurationManager>();
    private readonly TattooDoll _doll;
    private readonly TattooCanvas _canvas;
    private readonly TattooTones _tones;
    private readonly TattooStage _stage;
    private readonly TattooTools _tools;
    private readonly TattooShelf _shelf;
    private readonly TattooThumb _thumb;
    private readonly TattooMeter _meter = new();
    private readonly TattooButton _mute;
    private readonly HudVerticalSlider _volume;
    private readonly TattooButton _undo;
    private readonly TattooButton _redo;
    private readonly List<(TattooSide Side, TattooButton Button)> _sides = new();
    private readonly Label _state = new() { StyleClasses = { LobbyHudStyles.Mark }, VAlign = Label.VAlignMode.Center, HorizontalExpand = true, ClipText = true };
    private readonly Label _say = new() { StyleClasses = { LobbyHudStyles.Body }, FontColorOverride = HudPalette.Caution };
    private readonly PanelContainer _sayBox;
    private float _sayLeft;
    private int _seen = -1;

    public event Action<string>? OnSaved;

    public TattooWindow(TattooDoll doll, TattooMask mask, string ink)
    {
        var proto = IoCManager.Resolve<IPrototypeManager>();
        var limits = proto.Index(TattooRulesPrototype.Default).Limits;
        var studio = proto.Index(TattooStudioPrototype.Default);
        _doll = doll;
        _canvas = new TattooCanvas(mask, limits, studio.Parts[0], TattooCode.TryRead(ink, limits, out var sheet) ? sheet : null) { Ink = studio.Inks[0] };
        _tones = new TattooTones(IoCManager.Resolve<IEntityManager>())
        {
            Volume = _config.GetCVar(TattooCVars.Volume),
            Muted = _config.GetCVar(TattooCVars.Muted),
        };
        _stage = new TattooStage(_canvas, doll) { HorizontalExpand = true, VerticalExpand = true };
        _tools = new TattooTools(_canvas, studio);
        _shelf = new TattooShelf(_canvas, studio, OwnInk) { VerticalExpand = true };
        _thumb = new TattooThumb(doll) { SetSize = new Vector2(ThumbSide, ThumbSide) };
        MouseFilter = MouseFilterMode.Stop;
        MinSize = Least;
        SetSize = Vector2.Clamp(UserInterfaceManager.RootControl.Size - Around, Least, Best);

        var header = new HudHeader { Title = Loc.GetString("tattoo-title"), Id = "TAT-04" };
        _mute = new TattooButton(HudIconKind.Sound, Loc.GetString("tattoo-mute")) { VerticalAlignment = VAlignment.Center };
        _mute.OnPressed += _ => Mute();
        _volume = new HudVerticalSlider { Horizontal = true, MinValue = 0f, MaxValue = 1f, VerticalAlignment = VAlignment.Center, ToolTip = Loc.GetString("tattoo-volume") };
        _volume.SetValueWithoutEvent(_tones.Volume);
        _volume.OnValueChanged += _ => Tune(_volume.Value, false);
        var close = new Button { StyleClasses = { LobbyHudStyles.Icon }, SetSize = new Vector2(26, 26), VerticalAlignment = VAlignment.Center, ToolTip = Loc.GetString("tattoo-close") };
        close.AddChild(new HudIcon { Kind = HudIconKind.Close, SetSize = new Vector2(14, 14) });
        close.OnPressed += _ => Close();
        var top = Line(new Thickness(12, 0, 10, 0), header, _meter, _mute, _volume, close);
        top.SetHeight = StyleBoxHud.WindowHeader;

        var turns = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 4,
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 12),
        };
        for (var i = 0; i < SideNames.Length; i++)
        {
            var side = TattooStage.Around[i];
            var button = new TattooButton(Loc.GetString(SideNames[i])) { MinWidth = 78 };
            button.OnPressed += _ => Turn(side);
            _sides.Add((side, button));
            turns.AddChild(button);
        }
        var mini = new PanelContainer
        {
            PanelOverride = HudPalette.Box(HudPalette.Panel.WithAlpha(0.9f), HudPalette.LineDim),
            HorizontalAlignment = HAlignment.Right,
            VerticalAlignment = VAlignment.Top,
            Margin = new Thickness(0, 10, 10, 0),
        };
        mini.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Children = { _thumb, new Label { Text = Loc.GetString("tattoo-mini"), StyleClasses = { LobbyHudStyles.Mark }, Align = Label.AlignMode.Center } },
        });
        _sayBox = new PanelContainer
        {
            PanelOverride = HudPalette.Box(Side.WithAlpha(0.95f), HudPalette.Caution),
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 54),
            Visible = false,
            Children = { _say },
        };
        var middle = new Control { HorizontalExpand = true, VerticalExpand = true, Children = { _stage, mini, _sayBox, turns } };
        var body = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            VerticalExpand = true,
            Children =
            {
                Column(LeftWidth, new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, HorizontalExpand = true, Children = { _tools } }),
                middle,
                Column(RightWidth, _shelf),
            },
        };

        _undo = Act("tattoo-undo", "tattoo-undo-hint", () => _canvas.Undo());
        _redo = Act("tattoo-redo", "tattoo-redo-hint", () => _canvas.Redo());
        var wipe = Act("tattoo-wipe", null, () => _canvas.Wipe());
        var cancel = Act("tattoo-cancel", null, Close);
        var done = Act("tattoo-done", null, Save);
        done.Main = true;
        var bottom = Line(new Thickness(12, 8, 12, 10), _undo, _redo, wipe, _state, cancel, done);

        AddChild(new PanelContainer
        {
            PanelOverride = StyleBoxHud.Window(padding: 0),
            Children = { new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, Children = { top, body, bottom } } },
        });

        _canvas.OnSay += Say;
        _canvas.OnNoise += _tones.Play;
        _stage.OnSay += Say;
        _stage.OnPicked += Picked;
        _tools.OnTouched += () => Touched(TattooNoise.Click);
        _tools.OnPart += Choose;
        _shelf.OnTouched += Touched;
        Glyph();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _input.FirstChanceOnKeyEvent += OnKey;
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _input.FirstChanceOnKeyEvent -= OnKey;
        _tones.Dispose();
        _doll.Dispose();
    }

    protected override DragMode GetDragModeFor(Vector2 relativeMousePos)
    {
        var mode = DragMode.None;
        if (relativeMousePos.Y < ResizeMargin)
            mode = DragMode.Top;
        else if (relativeMousePos.Y > Size.Y - ResizeMargin)
            mode = DragMode.Bottom;
        if (relativeMousePos.X < ResizeMargin)
            mode |= DragMode.Left;
        else if (relativeMousePos.X > Size.X - ResizeMargin)
            mode |= DragMode.Right;
        return mode == DragMode.None && relativeMousePos.Y < StyleBoxHud.WindowHeader ? DragMode.Move : mode;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _stage.Follow();
        _canvas.Work(args.DeltaSeconds);
        if (_canvas.Changed.Count > 0)
        {
            _doll.Show(_canvas.Sheet, _canvas.Changed);
            _canvas.Changed.Clear();
        }
        _tones.Update(args.DeltaSeconds, _stage.Buzzing, _canvas.Working || _stage.Contact, _canvas.Thickness, _stage.Rub);
        _meter.Level = _tones.Level;
        _thumb.Side = _canvas.Side;
        _sayLeft -= args.DeltaSeconds;
        _sayBox.Visible = _sayLeft > 0f;
        if (_seen != _canvas.Revision)
            Refresh();
    }

    private void Refresh()
    {
        _seen = _canvas.Revision;
        _tools.Refresh();
        _shelf.Refresh();
        foreach (var (side, button) in _sides)
            button.On = _canvas.Side == side;
        _undo.Disabled = !_canvas.CanUndo;
        _redo.Disabled = !_canvas.CanRedo;
        _state.Text = Loc.GetString("tattoo-state",
            ("inks", _canvas.Inks), ("most", _canvas.MostInks), ("points", _canvas.Points), ("limit", _canvas.MostPoints));
    }

    private void Touched(TattooNoise noise)
    {
        _tones.Play(noise);
        Refresh();
    }

    private void Picked(Color ink)
    {
        _shelf.Take(ink);
        _canvas.Choose(TattooTool.Brush);
        Touched(TattooNoise.Drop);
    }

    private void Choose(TattooPart part)
    {
        _canvas.Part = part;
        if (part.Side is { } own)
            _stage.Turn(own);
        else if (Far(part, _canvas.Side))
            _stage.Turn(TattooSide.South);
        else
            _stage.Focus(false);
    }

    private static bool Far(TattooPart part, TattooSide side)
    {
        return TattooBody.Profile(side) && part.Layers.All(layer => layer switch
        {
            HumanoidVisualLayers.LArm or HumanoidVisualLayers.LHand or HumanoidVisualLayers.LLeg or HumanoidVisualLayers.LFoot => side == TattooSide.East,
            HumanoidVisualLayers.RArm or HumanoidVisualLayers.RHand or HumanoidVisualLayers.RLeg or HumanoidVisualLayers.RFoot => side == TattooSide.West,
            _ => false,
        });
    }

    private void Turn(TattooSide side)
    {
        _stage.Turn(side);
        Touched(TattooNoise.Click);
    }

    private void Say(string text)
    {
        _say.Text = text;
        _sayLeft = SayTime;
    }

    private void Save()
    {
        if (!_canvas.Finish())
            return;
        _tones.Play(TattooNoise.Spray);
        OnSaved?.Invoke(TattooCode.Write(_canvas.Sheet));
        Close();
    }

    private void Mute() => Tune(_tones.Volume, !_tones.Muted);

    private void Tune(float volume, bool muted)
    {
        _tones.Volume = volume;
        _tones.Muted = muted;
        _config.SetCVar(TattooCVars.Volume, volume);
        _config.SetCVar(TattooCVars.Muted, muted);
        Glyph();
    }

    private void Glyph() => _mute.Glyph = _tones.Muted || _tones.Volume <= 0f ? HudIconKind.Muted : HudIconKind.Sound;

    private void OnKey(KeyEventArgs args, KeyEventType type)
    {
        if (type == KeyEventType.Up || !VisibleInTree || !IsAtFront() || _shelf.Mixing || UserInterfaceManager.KeyboardFocused is LineEdit or TextEdit)
            return;
        if (args.Control || args.System ? Command(args.Key, args.Shift) : args.Alt ? false : Press(args.Key, type == KeyEventType.Repeat))
            args.Handle();
    }

    private bool Command(Keyboard.Key key, bool shift)
    {
        switch (key)
        {
            case Keyboard.Key.Z when !shift:
                _canvas.Undo();
                return true;
            case Keyboard.Key.Z:
            case Keyboard.Key.Y:
                _canvas.Redo();
                return true;
            default:
                return false;
        }
    }

    private bool Press(Keyboard.Key key, bool again)
    {
        TattooTool? tool = key switch
        {
            Keyboard.Key.H => TattooTool.Hand,
            Keyboard.Key.B => TattooTool.Brush,
            Keyboard.Key.X => TattooTool.Eraser,
            Keyboard.Key.G => TattooTool.Fill,
            Keyboard.Key.I => TattooTool.Picker,
            _ => null,
        };
        if (tool is { } chosen)
        {
            if (!again && _canvas is { Busy: false, Painting: false, Held: false })
                _canvas.Choose(chosen);
            return true;
        }
        switch (key)
        {
            case Keyboard.Key.V:
                if (!again && _canvas is { Busy: false, Painting: false })
                    _canvas.Cell = TattooCanvas.Coarse + TattooCanvas.Fine - _canvas.Cell;
                break;
            case Keyboard.Key.M:
                if (!again)
                    Mute();
                break;
            case Keyboard.Key.Left:
                _stage.Next(-1);
                break;
            case Keyboard.Key.Right:
                _stage.Next(1);
                break;
            case Keyboard.Key.Q:
                Spin(-TattooCanvas.Notch);
                break;
            case Keyboard.Key.E:
                Spin(TattooCanvas.Notch);
                break;
            case Keyboard.Key.LBracket:
                _canvas.Thickness = Math.Max(1, _canvas.Thickness - 1);
                break;
            case Keyboard.Key.RBracket:
                _canvas.Thickness = Math.Min(TattooCanvas.Thickest, _canvas.Thickness + 1);
                break;
            case Keyboard.Key.Delete:
            case Keyboard.Key.BackSpace:
                _canvas.Kill();
                break;
            case Keyboard.Key.Escape when _canvas.Stamp != null:
                _canvas.Take(null);
                break;
            case Keyboard.Key.Escape when _canvas is { Pick: not null, Held: false }:
                _canvas.Unpick();
                break;
            case Keyboard.Key.Escape when _canvas.CanUndo:
                Say(Loc.GetString("tattoo-say-unsaved"));
                break;
            default:
                return false;
        }
        Refresh();
        return true;
    }

    private void Spin(int degrees)
    {
        if (_canvas.Stamp != null)
            _canvas.StampTurn = TattooCanvas.Wound(_canvas.StampTurn + degrees);
        else
            _canvas.Spin(degrees);
    }

    private TattooButton Act(string name, string? hint, Action change)
    {
        var button = new TattooButton(Loc.GetString(name), hint == null ? null : Loc.GetString(hint)) { MinWidth = 86, MinHeight = 30, Clip = false };
        button.OnPressed += _ => change();
        return button;
    }

    private static BoxContainer Line(Thickness margin, params Control[] parts)
    {
        var line = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6, Margin = margin };
        foreach (var part in parts)
            line.AddChild(part);
        return line;
    }

    private static PanelContainer Column(float width, Control content)
    {
        var box = new StyleBoxFlat { BackgroundColor = Side, BorderColor = HudPalette.LineDim, BorderThickness = new Thickness(0, 0, 0, 1) };
        box.SetContentMarginOverride(StyleBox.Margin.All, 10);
        return new PanelContainer { SetWidth = width, PanelOverride = box, Children = { content } };
    }
}
