using Content.Client._LuaM.UserInterface.Hud;
using Content.Shared._Technovoid.Command;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.Client._Technovoid.Command;

public sealed class CommandHelp : PanelContainer
{
    private static readonly string[] Rows =
    {
        "pick", "box", "double", "faction", "toggle", "add", "cut", "all", "smart", "line", "queue", "save", "call", "tab", "camera",
    };

    private readonly List<Control> _keys = new();

    public CommandHelp(TechnovoidCommandViewSystem view, IConfigurationManager cfg, CommandLook look)
    {
        PanelOverride = CommandDock.Panel();
        MouseFilter = MouseFilterMode.Stop;
        SetWidth = look.Px(372);

        var title = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
        title.AddChild(new CommandText(look.Strong, words: Loc.GetString("mobcommand-help"), ink: HudPalette.Cream) { HorizontalExpand = true });
        title.AddChild(new CommandText(look.Mono, words: "H", ink: HudPalette.TextDim));
        var head = new CommandPlate(look.Px(12), look.Px(4), view.ToggleHelp)
        {
            MinHeight = look.Px(32),
            Bare = true,
        };
        head.AddChild(title);

        var body = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = (int) look.Px(4),
            Margin = new Thickness(look.Px(12), look.Px(2), look.Px(12), look.Px(10)),
        };
        foreach (var id in Rows)
        {
            var row = new BoxContainer
            {
                Orientation = BoxContainer.LayoutOrientation.Horizontal,
                SeparationOverride = (int) look.Px(10),
            };
            var key = new CommandText(look.Body, words: Loc.GetString($"mobcommand-help-{id}"), ink: HudPalette.Fg) { VerticalAlignment = VAlignment.Top };
            _keys.Add(key);
            row.AddChild(key);
            row.AddChild(new CommandText(look.Body, CommandFit.Wrap, Loc.GetString($"mobcommand-help-{id}-text")) { HorizontalExpand = true });
            body.AddChild(row);
        }

        var scale = cfg.GetCVar(CommandCVars.PanelScale);
        var size = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = (int) look.Px(10),
            Margin = new Thickness(0, look.Px(6), 0, 0),
        };
        var slider = new Slider
        {
            MinValue = CommandLayer.LeastScale,
            MaxValue = CommandLayer.MostScale,
            Value = scale,
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
            MinHeight = look.Px(16),
        };
        slider.OnReleased += _ =>
        {
            cfg.SetCVar(CommandCVars.PanelScale, (int) MathF.Round(slider.Value / 5f) * 5);
            cfg.SaveToFile();
        };
        size.AddChild(new CommandText(look.Body, words: Loc.GetString("mobcommand-size"), ink: HudPalette.TextDim));
        size.AddChild(slider);
        size.AddChild(new CommandText(look.Mono, words: $"{scale}%", ink: HudPalette.TextDim));
        body.AddChild(size);

        var column = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        column.AddChild(head);
        column.AddChild(body);
        AddChild(column);
        body.Visible = view.HelpOpen == true;
    }

    public void Even()
    {
        CommandDock.Even(_keys);
    }
}
