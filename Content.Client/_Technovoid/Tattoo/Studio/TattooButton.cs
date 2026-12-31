using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Technovoid.Tattoo.Studio;

public sealed class TattooButton : ContainerButton
{
    private readonly StyleBoxFlat _box = new() { BorderThickness = new Thickness(1) };
    private readonly Label? _label;
    private readonly HudIcon? _icon;
    private bool _on;
    private bool _main;

    private TattooButton(string? hint)
    {
        ToolTip = hint;
        MuteSounds = true;
        MinHeight = 27;
        StyleBoxOverride = _box;
        ModulateSelfOverride = Color.White;
        _box.SetContentMarginOverride(StyleBox.Margin.Horizontal, 6);
        _box.SetContentMarginOverride(StyleBox.Margin.Vertical, 3);
    }

    public TattooButton(string text, string? hint = null, bool left = false) : this(hint)
    {
        _label = new Label
        {
            Text = text,
            ClipText = true,
            HorizontalExpand = true,
            Align = left ? Label.AlignMode.Left : Label.AlignMode.Center,
            VAlign = Label.VAlignMode.Center,
            StyleClasses = { LobbyHudStyles.Body },
        };
        AddChild(_label);
        Paint();
    }

    public TattooButton(HudIconKind icon, string hint) : this(hint)
    {
        _icon = new HudIcon { Kind = icon, Stroke = 1.8f, SetSize = new System.Numerics.Vector2(18, 18) };
        AddChild(_icon);
        Paint();
    }

    public bool On
    {
        get => _on;
        set
        {
            _on = value;
            Paint();
        }
    }

    public bool Main
    {
        get => _main;
        set
        {
            _main = value;
            Paint();
        }
    }

    public bool Clip
    {
        set
        {
            if (_label != null)
                _label.ClipText = value;
        }
    }

    public HudIconKind Glyph
    {
        set
        {
            if (_icon != null)
                _icon.Kind = value;
        }
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        Paint();
    }

    private void Paint()
    {
        var hover = DrawMode is DrawModeEnum.Hover or DrawModeEnum.Pressed;
        _box.BackgroundColor = _on || _main ? HudPalette.FgFaint : hover ? HudPalette.PanelHover : HudPalette.PanelRaised;
        _box.BorderColor = _on ? HudPalette.Fg : hover || _main ? HudPalette.FgDim : HudPalette.LineDim;
        if (_label != null)
            _label.FontColorOverride = Disabled ? HudPalette.Offline : _on || _main ? HudPalette.Cream : HudPalette.Text;
        if (_icon != null)
            _icon.IconColor = _on ? HudPalette.Fg : null;
    }
}
