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

    private const float Inset = 20f;

    public static readonly StyleBoxFlat Alarm = new(Color.FromHex("#6D1F1B")) { BorderColor = Color.FromHex("#9C3A30"), BorderThickness = new Thickness(1) };
    public static readonly StyleBoxFlat Caution = new(Color.FromHex("#5E4315")) { BorderColor = Color.FromHex("#94702C"), BorderThickness = new Thickness(1) };

    private readonly RichTextLabel _label = new() { Margin = new Thickness(12, 8), HorizontalAlignment = HAlignment.Center };
    private string _shown = string.Empty;

    public SickBanner()
    {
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
        var inset = helm ? 0f : Inset;
        HorizontalAlignment = helm ? HAlignment.Center : HAlignment.Stretch;
        var margin = new Thickness(MathF.Max(0f, at.X) + inset, MathF.Max(0f, at.Y) + Drop, MathF.Max(0f, veil.Size.X - at.X - anchor.Size.X) + inset, 0f);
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
