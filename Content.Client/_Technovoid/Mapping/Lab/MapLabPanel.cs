using System.Linq;
using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Content.Shared._Technovoid.Mapping.Lab;
using Content.Shared.Maps;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Mapping.Lab;

public sealed class MapLabPanel : PanelContainer
{
    private const float PanelWidth = 392;
    private const float ScrollMinimum = 140;
    private const float Edge = 12;
    private const int FileLimit = 60;

    private readonly MapLabSystem _lab;
    private readonly BoxContainer _body = HudParts.Column();
    private readonly HudIcon _foldIcon = new() { Kind = HudIconKind.Fold, SetSize = new Vector2(14, 14) };
    private readonly List<(ContainerButton Button, Label Caption, StyleBoxFlat Box)> _tabs = new();
    private readonly List<Control> _pages = new();
    private readonly List<ScrollContainer> _scrolls = new();
    private readonly Label _count = HudParts.Say(string.Empty, LobbyHudStyles.TabTitle, HudPalette.Caution);

    private readonly Dictionary<NetEntity, MapLabGridCard> _cards = new();
    private readonly BoxContainer _grids = HudParts.Column();
    private readonly Control _empty;
    private readonly BoxContainer _files = HudParts.Column();
    private readonly MapLabFinder _finder;
    private readonly RichTextLabel _aim = HudParts.Tell(string.Empty);
    private readonly List<Button> _tools = new();
    private readonly List<(HudSwitch Switch, Func<bool> Value)> _switches = new();
    private readonly HudSegment _presets;
    private readonly Label _lightCaption = HudParts.Say(string.Empty);
    private readonly Slider _light = new() { MinValue = 0, MaxValue = 100, StyleClasses = { LobbyHudStyles.SliderClass } };

    private int _tab;
    private string? _file;
    private Vector2? _grab;

    public MapLabPanel(MapLabSystem lab)
    {
        _lab = lab;
        MouseFilter = MouseFilterMode.Stop;
        MinSize = new Vector2(PanelWidth, StyleBoxHud.WindowHeader);
        MaxWidth = PanelWidth;
        PanelOverride = StyleBoxHud.Window(padding: 0);

        var fold = new Button { StyleClasses = { LobbyHudStyles.Icon }, SetSize = new Vector2(26, 24), VerticalAlignment = VAlignment.Center };
        fold.AddChild(_foldIcon);
        fold.OnPressed += _ => Fold(_body.Visible);
        var title = HudParts.Say(Loc.GetString("maplab-title"), LobbyHudStyles.TabTitle, HudPalette.Cream);
        title.HorizontalExpand = true;
        var head = HudParts.Row();
        head.SetHeight = StyleBoxHud.WindowHeader;
        head.Margin = new Thickness(10, 0, 8, 0);
        head.AddChild(title);
        head.AddChild(fold);

        _finder = new MapLabFinder(lab, false);
        _finder.Changed += RefreshFiles;
        _empty = HudParts.Tell(Loc.GetString("maplab-grids-empty"));
        _empty.Margin = new Thickness(8, 20);
        _presets = new HudSegment(new[] { Loc.GetString("maplab-view-build"), Loc.GetString("maplab-view-play") }, index => _lab.Preset(index == 0));

        var bar = HudParts.Row(0);
        bar.Margin = new Thickness(6, 0);
        AddPage(bar, "maplab-tab-grids", BuildGrids());
        AddPage(bar, "maplab-tab-files", BuildFiles());
        AddPage(bar, "maplab-tab-tools", BuildTools());
        AddPage(bar, "maplab-tab-view", BuildView());
        _body.AddChild(bar);
        _body.AddChild(HudParts.Line());
        foreach (var page in _pages)
            _body.AddChild(page);

        var column = HudParts.Column();
        column.AddChild(head);
        column.AddChild(_body);
        AddChild(column);
        Open(0);
    }

    public void Reveal()
    {
        Fold(false);
        Open(0);
    }

    public bool Commit(NetEntity grid)
    {
        if (!_cards.TryGetValue(grid, out var card) || card.Commit())
            return true;

        Reveal();
        card.Focus();
        return false;
    }

    public void Refresh()
    {
        if (_lab.Room is not { } room)
            return;

        foreach (var gone in _cards.Keys.Where(key => room.Grids.All(grid => grid.Grid != key)).ToArray())
        {
            _cards[gone].Orphan();
            _cards.Remove(gone);
        }

        foreach (var grid in room.Grids)
        {
            if (_cards.TryGetValue(grid.Grid, out var card))
            {
                card.Refresh(grid);
                continue;
            }

            _cards[grid.Grid] = card = new MapLabGridCard(_lab, grid);
            _grids.AddChild(card);
        }

        _empty.Visible = room.Grids.Count == 0;
        _count.Text = _lab.Unsaved.ToString();
        _count.Visible = _lab.Unsaved > 0;
        if (_lab.Focused is { } focused && _cards.TryGetValue(focused, out var target))
        {
            _lab.Focused = null;
            target.Focus();
        }

        var current = _lab.Current;
        foreach (var tool in _tools)
            tool.Disabled = current == null;

        var aim = current == null
            ? Loc.GetString("maplab-aim-none")
            : Loc.GetString("maplab-aim", ("name", current.Label.Length > 0 ? current.Label : Loc.GetString("maplab-unnamed")));
        _aim.SetMessage(aim, current == null ? HudPalette.TextDim : HudPalette.Cream);
        RefreshView();
    }

    public void RefreshFiles()
    {
        _files.RemoveAllChildren();
        var found = _finder.Found();
        if (found.Count == 0)
            _files.AddChild(MapLabFinder.Nothing());

        foreach (var file in found.Take(FileLimit))
        {
            _files.AddChild(new MapLabFileCard(_lab, file, file.Id == _file, () =>
            {
                _file = _file == file.Id ? null : file.Id;
                RefreshFiles();
            }));
        }

        if (found.Count > FileLimit)
            _files.AddChild(MapLabFinder.More(found.Count - FileLimit));
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (Parent == null || !_body.Visible)
            return;

        var scroll = _scrolls[_tab];
        var limit = MathF.Max(ScrollMinimum, Parent.Height - Position.Y - Edge - (Height - scroll.Height));
        if (!MathHelper.CloseTo(scroll.MaxHeight, limit))
            scroll.MaxHeight = limit;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick || args.RelativePosition.Y > StyleBoxHud.WindowHeader)
            return;

        _grab = args.PointerLocation.Position / UIScale - Position;
        args.Handle();
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function == EngineKeyFunctions.UIClick)
            _grab = null;
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        if (_grab is { } grab && Parent != null)
            LayoutContainer.SetPosition(this, Vector2.Clamp(args.GlobalPosition, Vector2.Zero, Parent.Size) - grab);
    }

    private void Fold(bool folded)
    {
        _body.Visible = !folded;
        _foldIcon.Kind = folded ? HudIconKind.Unfold : HudIconKind.Fold;
    }

    private void Open(int tab)
    {
        _tab = tab;
        for (var i = 0; i < _pages.Count; i++)
        {
            var active = i == tab;
            _pages[i].Visible = active;
            _tabs[i].Caption.FontColorOverride = active ? HudPalette.Cream : HudPalette.TextDim;
            _tabs[i].Box.BorderColor = active ? HudPalette.Fg : Color.Transparent;
        }

        if (tab == 1)
            RefreshFiles();
    }

    private void AddPage(Control bar, LocId title, Control page)
    {
        var index = _pages.Count;
        var box = new StyleBoxFlat
        {
            BackgroundColor = Color.Transparent,
            BorderThickness = new Thickness(0, 0, 0, 2),
            ContentMarginTopOverride = 7,
            ContentMarginBottomOverride = 9,
        };
        var caption = HudParts.Say(Loc.GetString(title), LobbyHudStyles.TabTitle);
        var row = HudParts.Row(6);
        row.HorizontalAlignment = HAlignment.Center;
        row.AddChild(caption);
        if (index == 0)
        {
            _count.ToolTip = Loc.GetString("maplab-unsaved-hint");
            row.AddChild(_count);
        }

        var button = new ContainerButton { StyleBoxOverride = box, HorizontalExpand = true };
        button.OnPressed += _ => Open(index);
        button.AddChild(row);
        bar.AddChild(button);
        _tabs.Add((button, caption, box));
        _pages.Add(page);
    }

    private ScrollContainer AddScroll(Control content)
    {
        var scroll = HudParts.Scroll(content, true);
        _scrolls.Add(scroll);
        return scroll;
    }

    private Control BuildGrids()
    {
        var list = HudParts.Column();
        list.Margin = new Thickness(12, 10);
        list.AddChild(_empty);
        list.AddChild(_grids);

        var fresh = HudParts.Press(Loc.GetString("maplab-new-grid"), LobbyHudStyles.Accent, _lab.NewGrid);
        var files = HudParts.Press(Loc.GetString("maplab-from-files"), LobbyHudStyles.Button, () => Open(1));
        fresh.HorizontalExpand = true;
        files.HorizontalExpand = true;
        var foot = HudParts.Row();
        foot.Margin = new Thickness(12, 10, 12, 12);
        foot.AddChild(fresh);
        foot.AddChild(files);

        var page = HudParts.Column();
        page.AddChild(AddScroll(list));
        page.AddChild(HudParts.Line());
        page.AddChild(foot);
        return page;
    }

    private Control BuildFiles()
    {
        _files.Margin = new Thickness(12, 10);
        var page = HudParts.Column();
        page.AddChild(_finder);
        page.AddChild(HudParts.Line());
        page.AddChild(AddScroll(_files));
        return page;
    }

    private Control BuildTools()
    {
        _aim.Margin = new Thickness(12, 9);
        var list = HudParts.Column();
        list.Margin = new Thickness(12, 2, 12, 10);
        AddTool(list, HudIconKind.Wall, "maplab-tool-walls", MapLabAction.TileWalls);
        AddTool(list, HudIconKind.RotateRight, "maplab-tool-rotations", MapLabAction.FixRotations);
        AddTool(list, HudIconKind.Mix, "maplab-tool-variants", MapLabAction.Variantize);
        AddTool(list, HudIconKind.Sew, "maplab-tool-sew", MapLabAction.Sew);
        list.AddChild(BuildSwap());

        var page = HudParts.Column();
        page.AddChild(_aim);
        page.AddChild(HudParts.Line());
        page.AddChild(AddScroll(list));
        return page;
    }

    private void AddTool(Control list, HudIconKind icon, string key, MapLabAction action)
    {
        list.AddChild(BuildTool(icon, key, Loc.GetString("maplab-tool-do"), () => _lab.Act(action)));
        list.AddChild(HudParts.Line());
    }

    private Control BuildTool(HudIconKind icon, string key, string act, Action pressed)
    {
        var text = HudParts.Column(1);
        text.AddChild(HudParts.Say(Loc.GetString(key), LobbyHudStyles.TabTitle, HudPalette.Cream));
        text.AddChild(HudParts.Tell(Loc.GetString($"{key}-hint")));
        var button = HudParts.Press(act, LobbyHudStyles.Accent, pressed);
        button.VerticalAlignment = VAlignment.Center;
        _tools.Add(button);

        var row = HudParts.Row(12);
        row.Margin = new Thickness(0, 9);
        row.AddChild(new HudIcon { Kind = icon, SetSize = new Vector2(22, 22), IconColor = HudPalette.Fg });
        row.AddChild(text);
        row.AddChild(button);
        return row;
    }

    private Control BuildSwap()
    {
        var tiles = IoCManager.Resolve<ITileDefinitionManager>()
            .OfType<ContentTileDefinition>()
            .Where(tile => tile.ID != ContentTileDefinition.SpaceID)
            .Select(tile => (tile.ID, Name: Loc.GetString(tile.Name)))
            .OrderBy(tile => tile.Name)
            .ToArray();
        var from = Choice(tiles, "FloorSteel");
        var to = Choice(tiles, "Plating");
        var pair = HudParts.Row(6);
        pair.AddChild(from);
        pair.AddChild(HudParts.Say(Loc.GetString("maplab-tool-swap-to"), color: HudPalette.TextDim));
        pair.AddChild(to);

        var column = HudParts.Column();
        column.AddChild(BuildTool(HudIconKind.Swap, "maplab-tool-swap", Loc.GetString("maplab-tool-swap-do"), () => _lab.Swap(tiles[from.SelectedId].ID, tiles[to.SelectedId].ID)));
        column.AddChild(pair);
        return column;
    }

    private static OptionButton Choice((string ID, string Name)[] tiles, string first)
    {
        var choice = new OptionButton { SetWidth = 160, Filterable = true, RectClipContent = true, StyleClasses = { LobbyHudStyles.Option } };
        for (var i = 0; i < tiles.Length; i++)
            choice.AddItem(tiles[i].Name, i);

        choice.OnItemSelected += args => choice.SelectId(args.Id);
        choice.SelectId(Math.Max(0, Array.FindIndex(tiles, tile => tile.ID == first)));
        return choice;
    }

    private Control BuildView()
    {
        var list = HudParts.Column();
        list.Margin = new Thickness(12, 10, 12, 12);
        list.AddChild(_presets);
        AddSwitch(list, "maplab-view-names", () => _lab.ShowNames, value => _lab.ShowNames = value);
        AddSwitch(list, "maplab-view-markers", () => _lab.ShowMarkers, value => _lab.ShowMarkers = value);
        AddSwitch(list, "maplab-view-pipes", () => _lab.ShowPipes, value => _lab.ShowPipes = value);
        AddSwitch(list, "maplab-view-light", () => _lab.ShowLight, value => _lab.ShowLight = value);
        AddSwitch(list, "maplab-view-mesh", () => _lab.ShowMesh, value => _lab.ShowMesh = value);
        _lightCaption.Margin = new Thickness(0, 12, 0, 6);
        _light.OnValueChanged += _ => _lightCaption.Text = Loc.GetString("maplab-view-space", ("light", (int) _light.Value));
        _light.OnReleased += _ => _lab.SetSpaceLight((int) _light.Value);
        list.AddChild(_lightCaption);
        list.AddChild(_light);

        var page = HudParts.Column();
        page.AddChild(AddScroll(list));
        return page;
    }

    private void AddSwitch(Control list, LocId title, Func<bool> value, Action<bool> changed)
    {
        var toggle = new HudSwitch(Loc.GetString(title), on =>
        {
            changed(on);
            RefreshView();
        });
        _switches.Add((toggle, value));
        list.AddChild(toggle);
    }

    private void RefreshView()
    {
        foreach (var (toggle, value) in _switches)
            toggle.Set(value());

        _presets.Pick(!_lab.ShowLight && _lab.ShowMarkers ? 0
            : _lab is { ShowLight: true, ShowMarkers: false, ShowPipes: false, ShowMesh: false } ? 1
            : -1);
        if (_light.Grabbed || _lab.Room is not { } room)
            return;

        _light.SetValueWithoutEvent(room.Light);
        _lightCaption.Text = Loc.GetString("maplab-view-space", ("light", room.Light));
    }
}
