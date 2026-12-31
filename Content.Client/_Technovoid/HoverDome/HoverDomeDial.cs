using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;

namespace Content.Client._Technovoid.HoverDome;

public sealed class HoverDomeDial : BoxContainer
{
    private const float NameWidth = 104;
    private const float ValueWidth = 50;

    private readonly HoverDomeTrack _track;
    private readonly Label _value;
    private readonly Func<float, string> _print;
    private readonly Action<float> _moved;
    private readonly float _step;
    private float _known;

    public HoverDomeDial(string name, float least, float most, float step, Func<float, string> print, Action<float> moved)
    {
        _step = step;
        _print = print;
        _moved = moved;
        Orientation = LayoutOrientation.Horizontal;
        SeparationOverride = 10;
        Margin = new Thickness(0, 5);
        _track = new HoverDomeTrack { MinValue = least, MaxValue = most, HorizontalExpand = true };
        _track.OnValueChanged += _ => Move();
        _value = new Label
        {
            SetWidth = ValueWidth,
            Align = Label.AlignMode.Right,
            StyleClasses = { LobbyHudStyles.Body },
            FontColorOverride = HudPalette.Cream,
        };
        AddChild(new Label { Text = name, SetWidth = NameWidth, ClipText = true, StyleClasses = { LobbyHudStyles.Body } });
        AddChild(_track);
        AddChild(_value);
        Set(least);
    }

    public void Set(float value)
    {
        _known = value;
        _value.Text = _print(value);
        _track.SetValueWithoutEvent(value);
    }

    private void Move()
    {
        var value = MathF.Round(_track.Value / _step) * _step;
        if (MathHelper.CloseTo(value, _known, _step / 10f))
            return;

        _known = value;
        _value.Text = _print(value);
        _moved(value);
    }
}

public sealed class HoverDomeTrack : Robust.Client.UserInterface.Controls.Range
{
    private const float LineHeight = 4;
    private const float ThumbWidth = 10;
    private const float ThumbHeight = 16;

    private bool _grabbed;

    public HoverDomeTrack()
    {
        MouseFilter = MouseFilterMode.Stop;
        MinSize = new Vector2(80, ThumbHeight + 4);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var thumb = ThumbWidth * UIScale;
        var middle = MathF.Round(PixelSize.Y / 2f);
        var line = LineHeight * UIScale / 2f;
        var spot = MathF.Round((PixelSize.X - thumb) * GetAsRatio());
        handle.DrawRect(new UIBox2(0f, middle - line, PixelSize.X, middle + line), HudPalette.Border);
        handle.DrawRect(new UIBox2(0f, middle - line, spot + thumb / 2f, middle + line), HudPalette.Fg);
        var half = ThumbHeight * UIScale / 2f;
        handle.DrawRect(new UIBox2(spot, middle - half, spot + thumb, middle + half), _grabbed ? HudPalette.Fg : HudPalette.Cream);
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        _grabbed = true;
        Seek(args.RelativePixelPosition.X);
        args.Handle();
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function == EngineKeyFunctions.UIClick)
            _grabbed = false;
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        if (_grabbed)
            Seek(args.RelativePixelPosition.X);
    }

    private void Seek(float pixel)
    {
        var thumb = ThumbWidth * UIScale;
        var span = PixelSize.X - thumb;
        if (span > 0f)
            SetAsRatio(Math.Clamp((pixel - thumb / 2f) / span, 0f, 1f));
    }
}
