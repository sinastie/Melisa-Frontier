using System.Linq;
using System.Numerics;
using Content.Client.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._LuaM.UserInterface.Hud;

public static class HudParts
{
    public static readonly Color Warm = Color.FromHex("#FF9C8C");
    private static readonly Color CardBack = Color.FromHex("#0E1213");
    private static readonly Color CardLit = Color.FromHex("#121D1C");

    public static Button Press(string text, string style, Action act)
    {
        var button = new Button { Text = text, StyleClasses = { style } };
        button.OnPressed += _ => act();
        return button;
    }

    public static Button Glyph(HudIconKind kind, string hint, Action act)
    {
        var button = new Button
        {
            StyleClasses = { LobbyHudStyles.Icon },
            SetSize = new Vector2(26, 26),
            VerticalAlignment = Control.VAlignment.Center,
            ToolTip = hint,
        };
        button.AddChild(new HudIcon { Kind = kind, SetSize = new Vector2(14, 14) });
        button.OnPressed += _ => act();
        return button;
    }

    public static Label Say(string text, string style = LobbyHudStyles.Body, Color? color = null)
    {
        return new Label { Text = text, StyleClasses = { style }, FontColorOverride = color };
    }

    public static RichTextLabel Tell(string text, Color? color = null)
    {
        var label = new RichTextLabel { StyleClasses = { LobbyHudStyles.Body }, HorizontalExpand = true };
        label.SetMessage(text, color ?? HudPalette.TextDim);
        return label;
    }

    public static Control Line(Thickness margin = default)
    {
        return new PanelContainer { SetHeight = 1, Margin = margin, PanelOverride = new StyleBoxFlat(HudPalette.LineDim) };
    }

    public static BoxContainer Row(int gap = 8)
    {
        return new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = gap };
    }

    public static BoxContainer Column(int gap = 0)
    {
        return new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = gap, HorizontalExpand = true };
    }

    public static ScrollContainer Scroll(Control content, bool shrink)
    {
        content.HorizontalExpand = true;
        var scroll = new ScrollContainer
        {
            HScrollEnabled = false,
            ReturnMeasure = shrink,
            VerticalExpand = !shrink,
            HorizontalExpand = true,
        };
        scroll.AddChild(content);
        foreach (var bar in scroll.Children.OfType<ScrollBar>())
            bar.StyleClasses.Add(LobbyHudStyles.Scroll);

        return scroll;
    }

    public static StyleBoxHud Card(bool lit, bool hover)
    {
        var box = HudPalette.Box(
            lit ? CardLit : hover ? HudPalette.PanelRaised : CardBack,
            lit ? HudPalette.Fg : hover ? HudPalette.FgDim : HudPalette.LineDim,
            6);
        box.SetContentMarginOverride(StyleBox.Margin.All, 7);
        return box;
    }
}

public sealed class HudSegment : BoxContainer
{
    private readonly Button[] _buttons;

    public HudSegment(string[] titles, Action<int> picked)
    {
        HorizontalExpand = true;
        _buttons = titles.Select((title, index) =>
        {
            var button = new Button
            {
                Text = title,
                ToggleMode = true,
                HorizontalExpand = true,
                StyleClasses = { LobbyHudStyles.Button },
            };
            button.OnPressed += _ =>
            {
                Pick(index);
                picked(index);
            };
            AddChild(button);
            return button;
        }).ToArray();
    }

    public void Rename(int index, string title)
    {
        _buttons[index].Text = title;
    }

    public void Pick(int picked)
    {
        for (var i = 0; i < _buttons.Length; i++)
            _buttons[i].Pressed = i == picked;
    }
}

public sealed class HudSwitch : ContainerButton
{
    private readonly Label _caption;
    private readonly Lever _lever = new();

    public HudSwitch(string title, Action<bool> changed, string? hint = null, Color? tint = null)
    {
        _lever.Tint = tint ?? HudPalette.Fg;
        ToggleMode = true;
        StyleBoxOverride = new StyleBoxFlat
        {
            BackgroundColor = Color.Transparent,
            BorderColor = HudPalette.LineDim,
            BorderThickness = new Thickness(0, 0, 0, 1),
            ContentMarginTopOverride = 8,
            ContentMarginBottomOverride = 8,
        };
        _caption = HudParts.Say(title);
        var text = HudParts.Column(1);
        text.AddChild(_caption);
        if (hint != null)
            text.AddChild(HudParts.Tell(hint));

        var row = HudParts.Row(10);
        row.AddChild(text);
        row.AddChild(_lever);
        AddChild(row);
        OnToggled += args =>
        {
            Set(args.Pressed);
            changed(args.Pressed);
        };
    }

    public void Set(bool value)
    {
        Pressed = value;
        _lever.On = value;
        _caption.FontColorOverride = value ? HudPalette.Cream : HudPalette.Text;
    }

    private sealed class Lever : Control
    {
        public bool On;
        public Color Tint;

        public Lever()
        {
            MouseFilter = MouseFilterMode.Ignore;
            SetSize = new Vector2(36, 18);
            VerticalAlignment = VAlignment.Center;
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);
            var box = (UIBox2) PixelSizeBox;
            handle.DrawRect(box, On ? Tint.WithAlpha(0.25f) : HudPalette.Void);
            StyleBoxHud.DrawFrame(handle, box, UIScale, On ? Tint : HudPalette.Border);
            var left = (On ? 19 : 3) * UIScale;
            handle.DrawRect(new UIBox2(left, 3 * UIScale, left + 14 * UIScale, box.Bottom - 3 * UIScale), On ? Tint : HudPalette.BorderBright);
        }
    }
}

public sealed class HudMark : Control
{
    private readonly Color _color;
    public bool On;

    public HudMark(float side, Color color, bool on)
    {
        _color = color;
        On = on;
        MouseFilter = MouseFilterMode.Ignore;
        SetSize = new Vector2(side, side);
        VerticalAlignment = VAlignment.Center;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (On)
            handle.DrawRect(PixelSizeBox, _color);
        else
            StyleBoxHud.DrawFrame(handle, PixelSizeBox, UIScale, HudPalette.BorderBright);
    }
}
