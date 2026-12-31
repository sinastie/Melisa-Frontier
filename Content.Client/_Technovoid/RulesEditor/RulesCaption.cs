using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Technovoid.RulesEditor;

public sealed class RulesCaption : BoxContainer
{
    private readonly Label _caption = new()
    {
        StyleClasses = { LobbyHudStyles.Heading },
        FontColorOverride = HudPalette.Fg,
        VAlign = Label.VAlignMode.Center,
        ClipText = true,
    };

    private readonly Label _note = new() { StyleClasses = { LobbyHudStyles.Mark }, VAlign = Label.VAlignMode.Center };

    public string Caption
    {
        set => _caption.Text = value.ToUpperInvariant();
    }

    public string Note
    {
        set => _note.Text = value;
    }

    public RulesCaption()
    {
        Orientation = LayoutOrientation.Horizontal;
        SeparationOverride = 8;
        AddChild(_caption);
        AddChild(new PanelContainer
        {
            HorizontalExpand = true,
            MinHeight = 1,
            VerticalAlignment = VAlignment.Center,
            PanelOverride = new StyleBoxFlat { BackgroundColor = HudPalette.LineDim },
        });
        AddChild(_note);
    }
}
