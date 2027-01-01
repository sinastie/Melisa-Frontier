using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client._Technovoid.WarpMap;
using Content.Client.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Technovoid.RescueCar;

public sealed class RescueCarNavRow : WarpMapRow
{
    private readonly PanelContainer _mark = new() { SetSize = new Vector2(9, 9), VerticalAlignment = VAlignment.Center };
    private readonly Label _label = HudParts.Say(string.Empty);
    private readonly Label _far = HudParts.Say(string.Empty, color: HudPalette.TextDim);

    public RescueCarNavRow() : base(false)
    {
        _label.HorizontalExpand = true;
        _label.ClipText = true;
        _far.FontOverride = LobbyHudStyles.MonoFont(IoCManager.Resolve<IResourceCache>(), 12);
        var row = HudParts.Row(10);
        row.AddChild(_mark);
        row.AddChild(_label);
        row.AddChild(_far);
        AddChild(row);
    }

    public void Set(string label, string far, Color color, bool on)
    {
        On = on;
        _label.Text = label;
        _label.FontColorOverride = on ? HudPalette.Cream : HudPalette.Text;
        _far.Text = far;
        _mark.PanelOverride = new StyleBoxFlat(color);
    }
}

public sealed class RescueCarNavGoal : ContainerButton
{
    private readonly Label _label = HudParts.Say(string.Empty, LobbyHudStyles.BodyBold, HudPalette.Cream);
    private readonly Label _far = HudParts.Say(string.Empty, color: HudPalette.Cream);
    private readonly Label _note = HudParts.Say(string.Empty);
    private bool _hover;
    private bool _on;

    public RescueCarNavGoal()
    {
        HorizontalExpand = true;
        _label.HorizontalExpand = true;
        _label.ClipText = true;
        _note.ClipText = true;
        _far.FontOverride = LobbyHudStyles.MonoFont(IoCManager.Resolve<IResourceCache>(), 13);
        var row = HudParts.Row(12);
        row.AddChild(_label);
        row.AddChild(_far);
        var column = HudParts.Column(1);
        column.AddChild(row);
        column.AddChild(_note);
        AddChild(column);
        OnMouseEntered += _ => Paint(true, _on);
        OnMouseExited += _ => Paint(false, _on);
        Paint(false, false);
    }

    public bool On
    {
        set => Paint(_hover, value);
    }

    public void Set(string label, string far, string note, bool warn)
    {
        _label.Text = label;
        _far.Text = far;
        _note.Text = note;
        _note.FontColorOverride = warn ? HudPalette.Caution : HudPalette.TextDim;
    }

    private void Paint(bool hover, bool on)
    {
        _hover = hover;
        _on = on;
        StyleBoxOverride = new StyleBoxFlat
        {
            BackgroundColor = hover ? HudPalette.PanelHover : HudPalette.Void,
            BorderColor = on ? HudPalette.Fg : hover ? HudPalette.FgDim : HudPalette.LineDim,
            BorderThickness = new Thickness(1),
            ContentMarginLeftOverride = 10,
            ContentMarginRightOverride = 10,
            ContentMarginTopOverride = 6,
            ContentMarginBottomOverride = 6,
        };
    }
}
