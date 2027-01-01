using Content.Client._LuaM.UserInterface.Hud;
using Content.Shared._Technovoid.Diseases;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._Technovoid.Diseases.Screens;

public sealed class SickBanner : PanelContainer
{
    private const float Drop = 48f;

    private static readonly StyleBoxFlat Alarm = new(Color.Red) { BorderColor = Color.DarkRed, BorderThickness = new Thickness(2) };
    private static readonly StyleBoxFlat Caution = new(Color.Orange) { BorderColor = Color.DarkOrange, BorderThickness = new Thickness(2) };

    private readonly RichTextLabel _label = new() { Margin = new Thickness(12, 8) };
    private string _shown = string.Empty;

    public SickBanner()
    {
        HorizontalAlignment = HAlignment.Center;
        VerticalAlignment = VAlignment.Top;
        MouseFilter = MouseFilterMode.Ignore;
        Visible = false;
        AddChild(_label);
    }

    public void Show(in ScreenSickness sick, Control anchor, Control veil, bool helm, bool busy)
    {
        var turn = sick.Beat >> 5;
        var text = sick switch
        {
            { Taken: true } => helm ? "technovoid-screen-helm-hands" : "technovoid-screen-helm-taken",
            { Look: StrainLook.Leech, Force: > 0.5f } when helm => "technovoid-screen-helm-weak",
            { Look: StrainLook.Mirage } when helm && BlightNoise.Hash(turn, 1, 86) < sick.Force * 0.7f => "technovoid-screen-helm-crash",
            { Look: StrainLook.Mirage } when !helm && BlightNoise.Hash(turn, 4, 67) < sick.Force * 0.7f => "power-monitoring-window-power-net-abnormalities",
            _ => string.Empty,
        };
        Visible = !busy && text != string.Empty && anchor.VisibleInTree;
        if (!Visible)
            return;

        var at = anchor.GlobalPosition - veil.GlobalPosition;
        var margin = new Thickness(MathF.Max(0f, at.X), MathF.Max(0f, at.Y) + Drop, MathF.Max(0f, veil.Size.X - at.X - anchor.Size.X), 0f);
        if (!Margin.Equals(margin))
            Margin = margin;

        Modulate = sick.Pulse(6, 3) ? Color.White : new Color(178, 178, 178);
        if (_shown == text)
            return;

        _shown = text;
        PanelOverride = helm ? HudPalette.Box(HudPalette.Panel, HudPalette.Bad) : sick.Look == StrainLook.Mirage ? Caution : Alarm;
        _label.SetMessage(FormattedMessage.FromMarkupPermissive(Loc.GetString(text)));
    }
}
