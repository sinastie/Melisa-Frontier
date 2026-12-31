using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Technovoid.Tattoo.Studio;

public sealed class TattooSlider : BoxContainer
{
    private readonly HudVerticalSlider _slider;
    private readonly Label _value;
    private readonly Func<float, string> _print;
    private readonly float _step;
    private float _known;

    public event Action<float>? Moved;

    public TattooSlider(string name, float least, float most, float step, Func<float, string> print)
    {
        _step = step;
        _print = print;
        Orientation = LayoutOrientation.Vertical;
        _value = new Label { StyleClasses = { LobbyHudStyles.Mono } };
        AddChild(new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            Children =
            {
                new Label { Text = name, HorizontalExpand = true, ClipText = true, StyleClasses = { LobbyHudStyles.Body } },
                _value,
            },
        });
        _slider = new HudVerticalSlider { Horizontal = true, MinValue = least, MaxValue = most, HorizontalExpand = true };
        _slider.OnValueChanged += _ => Move();
        AddChild(_slider);
        Set(least);
    }

    public void Set(float value)
    {
        _known = value;
        _value.Text = _print(value);
        _slider.SetValueWithoutEvent(value);
    }

    private void Move()
    {
        var value = MathF.Round(_slider.Value / _step) * _step;
        if (MathHelper.CloseTo(value, _known, _step / 10f))
            return;
        _known = value;
        _value.Text = _print(value);
        Moved?.Invoke(value);
    }
}
