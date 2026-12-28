using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._LuaM.Roadmap;

public sealed class RoadmapColumn : BoxContainer
{
    private readonly Label _count = new() { StyleClasses = { LobbyHudStyles.Mark }, VAlign = Label.VAlignMode.Center };

    public readonly Color Accent;
    public readonly BoxContainer Cards = new()
    {
        Orientation = LayoutOrientation.Vertical,
        SeparationOverride = 6,
        Margin = new Thickness(0, 0, 6, 0),
    };

    public int Count
    {
        set => _count.Text = value.ToString("00");
    }

    public RoadmapColumn(LocId title, HudStatus status)
    {
        Accent = HudStatusColors.Of(status);
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 8;
        HorizontalExpand = true;
        VerticalExpand = true;

        var header = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 8,
        };
        header.AddChild(new HudShape { Status = status, SetSize = new Vector2(9, 9) });
        header.AddChild(new Label
        {
            Text = Loc.GetString(title).ToUpperInvariant(),
            StyleClasses = { LobbyHudStyles.Heading },
            FontColorOverride = Accent,
            VAlign = Label.VAlignMode.Center,
        });
        header.AddChild(new PanelContainer
        {
            HorizontalExpand = true,
            MinHeight = 1,
            VerticalAlignment = VAlignment.Center,
            PanelOverride = new StyleBoxFlat { BackgroundColor = HudPalette.LineDim },
        });
        header.AddChild(_count);

        var scroll = new ScrollContainer { HScrollEnabled = false, VerticalExpand = true };
        scroll.AddChild(Cards);

        var field = new PanelContainer
        {
            VerticalExpand = true,
            PanelOverride = new StyleBoxGrid
            {
                Step = 0,
                ContentMarginLeftOverride = 8,
                ContentMarginRightOverride = 4,
                ContentMarginTopOverride = 8,
                ContentMarginBottomOverride = 8,
            },
        };
        field.AddChild(scroll);

        AddChild(header);
        AddChild(field);
    }
}
