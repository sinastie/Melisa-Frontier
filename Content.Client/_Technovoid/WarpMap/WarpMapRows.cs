using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Content.Shared.Mobs;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Technovoid.WarpMap;

public abstract class WarpMapRow : ContainerButton
{
    private static readonly Color Lit = Color.FromHex("#121D1C");
    private static readonly Color Edge = Color.FromHex("#1B2124");
    private readonly bool _lined;
    private bool _on;

    protected WarpMapRow(bool lined)
    {
        _lined = lined;
        HorizontalExpand = true;
        OnMouseEntered += _ => Paint(true);
        OnMouseExited += _ => Paint(false);
        Paint(false);
    }

    public bool On
    {
        set
        {
            if (_on == value)
                return;

            _on = value;
            Paint(false);
        }
    }

    private void Paint(bool hover)
    {
        StyleBoxOverride = new StyleBoxFlat
        {
            BackgroundColor = _on ? Lit : hover ? HudPalette.PanelRaised : Color.Transparent,
            BorderColor = _on ? HudPalette.Fg : _lined ? Edge : Color.Transparent,
            BorderThickness = _on || !_lined ? new Thickness(1) : new Thickness(0, 0, 0, 1),
            ContentMarginLeftOverride = 8,
            ContentMarginRightOverride = 8,
            ContentMarginTopOverride = 7,
            ContentMarginBottomOverride = 7,
        };
    }
}

public sealed class WarpMapWorldRow : WarpMapRow
{
    private readonly Label _label = HudParts.Say(string.Empty);
    private readonly Label _count = HudParts.Say(string.Empty, color: HudPalette.TextDim);

    public WarpMapWorldRow() : base(false)
    {
        _label.HorizontalExpand = true;
        _label.ClipText = true;
        var row = HudParts.Row();
        row.AddChild(_label);
        row.AddChild(_count);
        AddChild(row);
    }

    public void Set(string label, int count, bool on)
    {
        On = on;
        _label.Text = label;
        _label.FontColorOverride = on ? HudPalette.Cream : HudPalette.Text;
        _count.Text = count > 0 ? count.ToString() : string.Empty;
    }
}

public sealed class WarpMapPersonRow : WarpMapRow
{
    private static readonly Color DeadText = Color.FromHex("#FF9C8C");
    private readonly PanelContainer _mark = new() { SetSize = new Vector2(8, 8), VerticalAlignment = VAlignment.Center };
    private readonly Label _label = HudParts.Say(string.Empty, LobbyHudStyles.TabTitle, HudPalette.Cream);
    private readonly Label _place = HudParts.Say(string.Empty, color: HudPalette.TextDim);
    private readonly Label _state = HudParts.Say(string.Empty);

    public WarpMapPersonRow() : base(true)
    {
        _label.ClipText = true;
        _place.ClipText = true;
        _state.VerticalAlignment = VAlignment.Center;
        var text = HudParts.Column();
        text.AddChild(_label);
        text.AddChild(_place);
        var row = HudParts.Row(9);
        row.AddChild(_mark);
        row.AddChild(text);
        row.AddChild(_state);
        AddChild(row);
    }

    public void Set(string label, string place, MobState state, bool flying, bool on)
    {
        On = on;
        _label.Text = label;
        _place.Text = place;
        _mark.PanelOverride = new StyleBoxFlat(WarpMapView.StateColor(state));
        _state.Text = state switch
        {
            MobState.Dead => Loc.GetString("warp-map-dead"),
            MobState.Critical => Loc.GetString("warp-map-crit"),
            _ => flying ? Loc.GetString("warp-map-flying") : string.Empty,
        };
        _state.FontColorOverride = state switch
        {
            MobState.Dead => DeadText,
            MobState.Critical => HudPalette.Caution,
            _ => HudPalette.TextDim,
        };
    }
}
