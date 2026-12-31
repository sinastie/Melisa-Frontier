using System.Linq;
using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Content.Shared._Technovoid.Mapping.Lab;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Technovoid.Mapping.Lab;

public sealed class MapLabFinder : BoxContainer
{
    private readonly MapLabSystem _lab;
    private readonly LineEdit _search = new() { HorizontalExpand = true, StyleClasses = { LobbyHudStyles.Input } };
    private int _filter;

    public event Action? Changed;

    public MapLabFinder(MapLabSystem lab, bool wide)
    {
        _lab = lab;
        Orientation = wide ? LayoutOrientation.Horizontal : LayoutOrientation.Vertical;
        SeparationOverride = 8;
        Margin = new Thickness(12, 10);
        _search.PlaceHolder = Loc.GetString("maplab-find");
        _search.OnTextChanged += _ => Changed?.Invoke();
        var filter = new HudSegment(new[]
        {
            Loc.GetString("maplab-filter-mine"),
            Loc.GetString("maplab-filter-all"),
            Loc.GetString("maplab-filter-game"),
        }, index =>
        {
            _filter = index;
            Changed?.Invoke();
        });
        filter.Pick(0);
        filter.HorizontalExpand = !wide;
        AddChild(_search);
        AddChild(filter);
    }

    public List<MapLabFile> Found()
    {
        var text = _search.Text.Trim();
        var files = _filter == 2 ? _lab.GameFiles : _lab.Files;
        return files
            .Where(file => _filter != 0 || file.Mine)
            .Where(file => file.Label.Contains(text, StringComparison.CurrentCultureIgnoreCase))
            .ToList();
    }

    public static string When(MapLabSystem lab, MapLabFile file)
    {
        return file.Versions.Count > 0 ? MapLabParts.Ago(lab.SavedAgo(file.Versions[0])) : Loc.GetString("maplab-game-map");
    }

    public static int Newest(MapLabFile file)
    {
        return file.Versions.Count > 0 ? file.Versions[0].Number : 0;
    }

    public static Control Nothing()
    {
        var label = HudParts.Tell(Loc.GetString("maplab-find-nothing"));
        label.Margin = new Thickness(16, 24);
        return label;
    }

    public static Control More(int hidden)
    {
        var label = HudParts.Tell(Loc.GetString("maplab-find-more", ("count", hidden)));
        label.Margin = new Thickness(8, 8);
        return label;
    }
}

public sealed class MapLabFileCard : PanelContainer
{
    private readonly bool _open;

    public MapLabFileCard(MapLabSystem lab, MapLabFile file, bool open, Action toggle)
    {
        _open = open;
        Margin = new Thickness(0, 0, 0, 6);
        HorizontalExpand = true;
        MouseFilter = MouseFilterMode.Pass;
        PanelOverride = HudParts.Card(open, false);

        var head = new ContainerButton { StyleBoxOverride = new StyleBoxEmpty(), HorizontalExpand = true };
        head.OnPressed += _ => toggle();
        head.OnMouseEntered += _ => PanelOverride = HudParts.Card(_open, true);
        head.OnMouseExited += _ => PanelOverride = HudParts.Card(_open, false);

        var name = HudParts.Say(file.Label, LobbyHudStyles.BodyBold, HudPalette.Cream);
        name.ClipText = true;
        var state = HudParts.Row(12);
        state.AddChild(HudParts.Say(MapLabParts.Kind(file.Kind), color: HudPalette.TextDim));
        state.AddChild(HudParts.Say(MapLabFinder.When(lab, file), color: HudPalette.TextDim));
        if (file is { Game: false, Mine: false })
            state.AddChild(HudParts.Say(file.Author!, color: HudPalette.TextDim));

        var text = HudParts.Column(2);
        text.VerticalAlignment = VAlignment.Center;
        text.AddChild(name);
        text.AddChild(state);
        var row = HudParts.Row(12);
        row.AddChild(new MapLabPlanView(() => lab.Plan(file.Id, MapLabFinder.Newest(file))) { SetSize = new Vector2(78, 58) });
        row.AddChild(text);
        head.AddChild(row);

        var column = HudParts.Column();
        column.AddChild(head);
        AddChild(column);
        if (!open)
            return;

        var details = HudParts.Column(8);
        details.Margin = new Thickness(2, 10, 2, 4);
        details.AddChild(HudParts.Press(Loc.GetString("maplab-place"), LobbyHudStyles.Primary, () => lab.Place(file, MapLabFinder.Newest(file), false)));
        if (file.Game)
        {
            details.AddChild(HudParts.Tell(Loc.GetString("maplab-place-game")));
        }
        else
        {
            details.AddChild(HudParts.Say(Loc.GetString("maplab-versions"), color: HudPalette.TextDim));
            if (file.Versions.Count < 2)
                details.AddChild(HudParts.Say(Loc.GetString("maplab-versions-none"), color: HudPalette.TextDim));

            foreach (var version in file.Versions.Skip(1))
            {
                var line = HudParts.Row();
                var caption = HudParts.Say(Version(lab, version));
                caption.HorizontalExpand = true;
                line.AddChild(caption);
                line.AddChild(HudParts.Press(Loc.GetString("maplab-place-version"), LobbyHudStyles.Button, () => lab.Place(file, version.Number, false)));
                details.AddChild(line);
            }
        }

        column.AddChild(details);
    }

    public static string Version(MapLabSystem lab, MapLabVersion version)
    {
        var ago = MapLabParts.Ago(lab.SavedAgo(version));
        return version.Auto
            ? Loc.GetString("maplab-version-auto", ("number", version.Number), ("ago", ago))
            : Loc.GetString("maplab-version", ("number", version.Number), ("ago", ago));
    }
}
