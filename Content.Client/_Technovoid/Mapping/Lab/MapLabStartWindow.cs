using System.Linq;
using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Content.Shared._Technovoid.Mapping.Lab;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Mapping.Lab;

public sealed class MapLabStartWindow : BaseWindow
{
    private const float ResizeMargin = 6;
    private const float SideWidth = 290;
    private const float TileWidth = 196;
    private const int TileLimit = 90;

    private readonly MapLabSystem _lab;
    private readonly LineEdit _name = new() { StyleClasses = { LobbyHudStyles.Input } };
    private readonly RichTextLabel _notice = HudParts.Tell(string.Empty, HudParts.Warm);
    private readonly BoxContainer _rooms = HudParts.Column();
    private readonly MapLabFinder _finder;
    private readonly GridContainer _tiles = new() { Columns = 3, HorizontalExpand = true };
    private readonly BoxContainer _extra = HudParts.Column();
    private readonly BoxContainer _open = HudParts.Row(10);
    private readonly ScrollContainer _scroll;
    private string? _file;
    private int _version;

    public MapLabStartWindow(MapLabSystem lab)
    {
        _lab = lab;
        MouseFilter = MouseFilterMode.Stop;
        MinSize = new Vector2(760, 440);
        SetSize = new Vector2(1020, 620);

        var header = new HudHeader { Title = Loc.GetString("maplab-start-title") };
        var head = HudParts.Row();
        head.AddChild(header);
        head.AddChild(HudParts.Glyph(HudIconKind.Close, Loc.GetString("maplab-close"), Close));

        _name.PlaceHolder = Loc.GetString("maplab-start-name");
        _name.IsValid = text => text.Length <= MapLab.NameLength;
        _name.OnTextEntered += _ => Create();
        _notice.Visible = false;
        var side = HudParts.Column(10);
        side.Margin = new Thickness(6, 8, 14, 8);
        side.AddChild(HudParts.Say(Loc.GetString("maplab-start-new"), LobbyHudStyles.BodyBold, HudPalette.Cream));
        side.AddChild(_name);
        side.AddChild(HudParts.Press(Loc.GetString("maplab-start-create"), LobbyHudStyles.Primary, Create));
        side.AddChild(_notice);
        side.AddChild(HudParts.Tell(Loc.GetString("maplab-start-hint")));
        var live = HudParts.Say(Loc.GetString("maplab-start-rooms"), LobbyHudStyles.BodyBold, HudPalette.Cream);
        live.Margin = new Thickness(0, 14, 0, 0);
        side.AddChild(live);
        side.AddChild(_rooms);
        var left = HudParts.Scroll(side, false);
        left.HorizontalExpand = false;
        left.SetWidth = SideWidth;

        _finder = new MapLabFinder(lab, true);
        _finder.Changed += RefreshFiles;
        var list = HudParts.Column();
        list.Margin = new Thickness(12, 0, 12, 12);
        list.AddChild(_tiles);
        list.AddChild(_extra);
        _scroll = HudParts.Scroll(list, false);
        _open.Margin = new Thickness(14, 11, 14, 11);
        _open.MinHeight = 34;
        var right = HudParts.Column();
        right.VerticalExpand = true;
        right.AddChild(_finder);
        right.AddChild(_scroll);
        right.AddChild(HudParts.Line());
        right.AddChild(_open);

        var columns = HudParts.Row(0);
        columns.VerticalExpand = true;
        columns.AddChild(left);
        columns.AddChild(new PanelContainer { SetWidth = 1, PanelOverride = new Robust.Client.Graphics.StyleBoxFlat(HudPalette.LineDim) });
        columns.AddChild(right);
        var column = HudParts.Column();
        column.AddChild(head);
        column.AddChild(columns);
        var panel = new PanelContainer { StyleClasses = { LobbyHudStyles.Window }, HorizontalExpand = true, VerticalExpand = true };
        panel.AddChild(column);
        AddChild(panel);
        Refresh();
        RefreshFiles();
    }

    public void Say(string text)
    {
        _notice.SetMessage(text, HudParts.Warm);
        _notice.Visible = true;
    }

    public void Refresh()
    {
        _rooms.RemoveAllChildren();
        if (_lab.Rooms.Count == 0)
            _rooms.AddChild(HudParts.Tell(Loc.GetString("maplab-start-rooms-none")));

        foreach (var room in _lab.Rooms)
        {
            var name = HudParts.Say(room.Name, LobbyHudStyles.TabTitle, HudPalette.Cream);
            name.ClipText = true;
            var text = HudParts.Column(1);
            text.AddChild(name);
            text.AddChild(HudParts.Say(room.Owner == null
                ? Loc.GetString("maplab-start-room", ("count", room.Grids))
                : Loc.GetString("maplab-start-room-owner", ("owner", room.Owner), ("count", room.Grids)), color: HudPalette.TextDim));
            var enter = HudParts.Press(Loc.GetString("maplab-start-enter"), LobbyHudStyles.Accent, () => _lab.Visit(room.Map));
            enter.VerticalAlignment = VAlignment.Center;
            var row = HudParts.Row();
            row.Margin = new Thickness(0, 8);
            row.AddChild(text);
            row.AddChild(enter);
            _rooms.AddChild(HudParts.Line());
            _rooms.AddChild(row);
        }
    }

    public void RefreshFiles()
    {
        _tiles.RemoveAllChildren();
        _extra.RemoveAllChildren();
        var found = _finder.Found();
        if (found.Count == 0)
            _extra.AddChild(MapLabFinder.Nothing());

        foreach (var file in found.Take(TileLimit))
            _tiles.AddChild(BuildTile(file));

        if (found.Count > TileLimit)
            _extra.AddChild(MapLabFinder.More(found.Count - TileLimit));

        RefreshOpen(found.Find(file => file.Id == _file));
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        var columns = Math.Max(1, (int) (_scroll.Width / TileWidth));
        if (_scroll.Width > 0 && _tiles.Columns != columns)
            _tiles.Columns = columns;
    }

    protected override DragMode GetDragModeFor(Vector2 relativeMousePos)
    {
        var mode = DragMode.None;
        if (relativeMousePos.Y < ResizeMargin)
            mode = DragMode.Top;
        else if (relativeMousePos.Y > Size.Y - ResizeMargin)
            mode = DragMode.Bottom;

        if (relativeMousePos.X < ResizeMargin)
            mode |= DragMode.Left;
        else if (relativeMousePos.X > Size.X - ResizeMargin)
            mode |= DragMode.Right;

        return mode == DragMode.None && relativeMousePos.Y < StyleBoxHud.WindowHeader ? DragMode.Move : mode;
    }

    private void Create()
    {
        if (MapLab.CleanName(_name.Text).Length > 0)
        {
            _lab.Create(_name.Text);
            return;
        }

        Say(Loc.GetString("maplab-start-name-first"));
        _name.GrabKeyboardFocus();
    }

    private Control BuildTile(MapLabFile file)
    {
        var lit = file.Id == _file;
        var tile = new ContainerButton { StyleBoxOverride = HudParts.Card(lit, false), HorizontalExpand = true, Margin = new Thickness(0, 0, 8, 8) };
        tile.OnMouseEntered += _ => tile.StyleBoxOverride = HudParts.Card(lit, true);
        tile.OnMouseExited += _ => tile.StyleBoxOverride = HudParts.Card(lit, false);
        tile.OnPressed += _ =>
        {
            _file = file.Id;
            _version = 0;
            RefreshFiles();
        };

        var name = HudParts.Say(file.Label, LobbyHudStyles.BodyBold, HudPalette.Cream);
        name.ClipText = true;
        name.Margin = new Thickness(4, 0);
        var about = HudParts.Say(file is { Game: false, Mine: false } ? file.Author! : MapLabParts.Kind(file.Kind), color: HudPalette.TextDim);
        about.HorizontalExpand = true;
        about.ClipText = true;
        var state = HudParts.Row();
        state.Margin = new Thickness(4, 0);
        state.AddChild(about);
        state.AddChild(HudParts.Say(MapLabFinder.When(_lab, file), color: HudPalette.TextDim));
        var column = HudParts.Column(4);
        column.AddChild(new MapLabPlanView(() => _lab.Plan(file.Id, MapLabFinder.Newest(file))) { SetHeight = 118, HorizontalExpand = true });
        column.AddChild(name);
        column.AddChild(state);
        tile.AddChild(column);
        return tile;
    }

    private void RefreshOpen(MapLabFile? file)
    {
        _open.RemoveAllChildren();
        if (file == null)
        {
            _open.AddChild(HudParts.Say(Loc.GetString("maplab-start-pick"), color: HudPalette.TextDim));
            return;
        }

        var name = HudParts.Say(file.Label, LobbyHudStyles.BodyBold, HudPalette.Cream);
        name.ClipText = true;
        name.HorizontalExpand = true;
        _open.AddChild(name);
        if (file.Versions.Count > 1)
        {
            var versions = new OptionButton { StyleClasses = { LobbyHudStyles.Option } };
            for (var i = 0; i < file.Versions.Count; i++)
            {
                versions.AddItem(i == 0
                    ? Loc.GetString("maplab-version-newest", ("ago", MapLabParts.Ago(_lab.SavedAgo(file.Versions[0]))))
                    : MapLabFileCard.Version(_lab, file.Versions[i]), i);
            }

            _version = Math.Clamp(_version, 0, file.Versions.Count - 1);
            versions.SelectId(_version);
            versions.OnItemSelected += args =>
            {
                versions.SelectId(args.Id);
                _version = args.Id;
            };
            _open.AddChild(versions);
        }
        else
        {
            _version = 0;
        }

        _open.AddChild(HudParts.Press(Loc.GetString("maplab-start-open"), LobbyHudStyles.Primary, () =>
            _lab.Place(file, file.Versions.Count > 0 ? file.Versions[_version].Number : 0, true)));
    }
}
