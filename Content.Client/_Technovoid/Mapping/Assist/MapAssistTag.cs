using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using System.Numerics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Technovoid.Mapping.Assist;

public sealed class MapAssistTag : PanelContainer
{
    private readonly Label _title = new() { StyleClasses = { LobbyHudStyles.TabTitle } };
    private readonly HudSquare _mark = new() { SetSize = new Vector2(7, 7) };
    private readonly BoxContainer _lines = new() { Orientation = BoxContainer.LayoutOrientation.Vertical };

    public MapAssistTag()
    {
        MouseFilter = MouseFilterMode.Ignore;
        var column = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 2 };
        column.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            Children = { _mark, _title },
        });
        column.AddChild(_lines);
        AddChild(column);
    }

    public void Fill(MapAssistHint hint)
    {
        PanelOverride = HudPalette.Box(HudPalette.Background, HudPalette.Border);
        _mark.ColorOverride = hint.Color;
        _title.Text = hint.Title;
        _lines.RemoveAllChildren();
        for (var i = 0; i < hint.Lines.Length; i++)
        {
            _lines.AddChild(new Label
            {
                Text = hint.Lines[i],
                StyleClasses = { LobbyHudStyles.Body },
                FontColorOverride = i == 0 && hint.Mood != MapAssistMood.Plain ? hint.Color : HudPalette.Text,
            });
        }
    }
}
