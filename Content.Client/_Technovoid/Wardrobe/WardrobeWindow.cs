using System.Linq;
using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared._Technovoid.Wardrobe;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Wardrobe;

public sealed class WardrobeWindow : BaseWindow
{
    private const float NavWidth = 196;
    private const float SideWidth = 268;
    private const float ViewHeight = 214;
    private const float ResizeMargin = 7;
    private const int Gap = 6;
    private static readonly string[] Layers =
        ["head", "mask", "muzzle", "back", "collar", "neck", "belt", "eyes", "outer", "feet", "hands", "under", "bra", "pants", "socks"];

    private readonly IPrototypeManager _prototypes = IoCManager.Resolve<IPrototypeManager>();
    private readonly WardrobeCatalogSystem _catalog;
    private readonly WardrobeSprites _tiles;
    private readonly WardrobeSprites _icons;
    private readonly Dictionary<WardrobeShelf, WardrobeShelfRow> _rows = new();
    private readonly Dictionary<WardrobeShelf, EntProtoId> _outfit = new();
    private readonly LineEdit _search = new() { HorizontalExpand = true, VerticalAlignment = VAlignment.Center, StyleClasses = { LobbyHudStyles.Input } };
    private readonly Label _heading = HudParts.Say(string.Empty, LobbyHudStyles.BodyBold, HudPalette.Cream);
    private readonly Label _total = HudParts.Say(string.Empty, color: HudPalette.TextDim);
    private readonly Label _none = HudParts.Say(Loc.GetString("wardrobe-nothing"), color: HudPalette.TextDim);
    private readonly ListContainer _grid = new() { SeparationOverride = Gap };
    private readonly WardrobeDoll _doll = new() { HorizontalAlignment = HAlignment.Center, VerticalAlignment = VAlignment.Center };
    private readonly SpriteView _big = new() { SetSize = new Vector2(192, 192), HorizontalAlignment = HAlignment.Center, VerticalAlignment = VAlignment.Center };
    private readonly BoxContainer _about = HudParts.Column();
    private readonly RichTextLabel _status = HudParts.Tell(string.Empty);
    private readonly Control _left;
    private readonly Control _right;
    private readonly HudSegment _sex;
    private readonly Button _take;
    private readonly Button _wear;

    private WardrobeShelf _shelf;
    private List<WardrobeCell> _cells = new();
    private WardrobeCell? _pick;
    private int _count = 1;
    private int _columns;

    public event Action<List<EntProtoId>, bool>? OnOutfit;
    public event Action<EntProtoId, int>? OnTake;

    public WardrobeWindow()
    {
        MouseFilter = MouseFilterMode.Stop;
        Resizable = true;
        MinSize = new Vector2(820, 480);
        SetSize = new Vector2(1060, 680);
        var entities = IoCManager.Resolve<IEntityManager>();
        _catalog = entities.System<WardrobeCatalogSystem>();
        _tiles = new WardrobeSprites(entities);
        _icons = new WardrobeSprites(entities);
        _shelf = _catalog.Shelves[0];

        _search.PlaceHolder = Loc.GetString("wardrobe-search");
        _search.OnTextChanged += _ => Fill();
        _grid.GenerateItem = BuildLine;
        foreach (var bar in _grid.Children.OfType<ScrollBar>())
            bar.StyleClasses.Add(LobbyHudStyles.Scroll);

        _left = Turner(HudIconKind.RotateLeft, "wardrobe-turn-left", -1, HAlignment.Left);
        _right = Turner(HudIconKind.RotateRight, "wardrobe-turn-right", 1, HAlignment.Right);
        _sex = new HudSegment([Loc.GetString("wardrobe-body-female"), Loc.GetString("wardrobe-body-male")], PickSex)
        {
            Margin = new Thickness(12, 8, 12, 0),
        };
        _take = HudParts.Press(string.Empty, LobbyHudStyles.Primary, Take);
        _wear = HudParts.Press(Loc.GetString("wardrobe-wear"), LobbyHudStyles.Button, () => Send(true));

        var main = HudParts.Row(0);
        main.VerticalExpand = true;
        main.AddChild(BuildNav());
        main.AddChild(Divider());
        main.AddChild(BuildMiddle());
        main.AddChild(Divider());
        main.AddChild(BuildSide());

        var column = HudParts.Column();
        column.AddChild(BuildHead());
        column.AddChild(HudParts.Line());
        column.AddChild(main);
        var panel = new PanelContainer { StyleClasses = { LobbyHudStyles.Window }, HorizontalExpand = true, VerticalExpand = true };
        panel.AddChild(column);
        AddChild(panel);
    }

    public void Tell(WardrobeResultMessage message)
    {
        var key = message.Result switch
        {
            WardrobeResult.Bag => "wardrobe-said-bag",
            WardrobeResult.BagOnFloor => "wardrobe-said-floor",
            WardrobeResult.Worn => "wardrobe-said-worn",
            WardrobeResult.WornAndBag => "wardrobe-said-worn-bag",
            _ => message.Count > 1 ? "wardrobe-said-taken-many" : "wardrobe-said-taken",
        };
        Say(Loc.GetString(key, ("count", message.Count)));
    }

    private void Say(string text)
    {
        _status.SetMessage(text, HudPalette.Fg);
        _status.Visible = text.Length > 0;
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _doll.Build();
        Fill();
        Refresh();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _grid.PopulateList(Array.Empty<ListData>());
        _about.RemoveAllChildren();
        _big.SetEntity(null);
        _doll.Clear();
        _tiles.Clear();
        _icons.Clear();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (Columns() != _columns)
            Lay();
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

    private int Columns()
    {
        return Math.Max(1, (int) ((_grid.Size.X + Gap) / (WardrobeTile.Side + Gap)));
    }

    private void Open(WardrobeShelf shelf)
    {
        _shelf = shelf;
        _search.Text = string.Empty;
        if (shelf.Worn)
            _pick = null;

        Fill();
        Refresh();
    }

    private void Fill()
    {
        var query = _search.Text.Trim();
        var searching = query.Length > 0;
        IEnumerable<WardrobeShelf> found = searching ? _catalog.Shelves : _catalog.Shelves.Where(shelf => shelf == _shelf);
        _cells = found
            .SelectMany(shelf => shelf.Items.Select(id => new WardrobeCell(shelf, id, _prototypes.Index(id).Name)))
            .Where(cell => !searching
                || cell.Label.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                || cell.Id.Id.Contains(query, StringComparison.OrdinalIgnoreCase))
            .ToList();
        foreach (var (shelf, row) in _rows)
            row.Set(shelf == _shelf && !searching);

        _heading.Text = Loc.GetString(searching ? "wardrobe-found" : _shelf.Title);
        _total.Text = Loc.GetString("wardrobe-total", ("count", _cells.Count));
        _none.Visible = _cells.Count == 0;
        Lay();
        _grid.Children.OfType<VScrollBar>().First().Value = 0;
    }

    private void Lay()
    {
        _columns = Columns();
        _grid.PopulateList(Array.Empty<ListData>());
        _tiles.Clear();
        var lines = _cells.Chunk(_columns).Select((cells, index) => new WardrobeLine(index, cells)).ToList();
        _grid.PopulateList(lines);
    }

    private void BuildLine(ListData data, ListContainerButton button)
    {
        if (data is not WardrobeLine line)
            return;

        button.StyleBoxOverride = new StyleBoxEmpty();
        button.MuteSounds = true;
        var row = HudParts.Row(Gap);
        foreach (var cell in line.Cells)
        {
            var tile = new WardrobeTile(cell, _tiles, () => IsLit(cell));
            tile.OnPressed += _ => Click(cell);
            row.AddChild(tile);
        }

        for (var i = line.Cells.Length; i < _columns; i++)
            row.AddChild(new Control { HorizontalExpand = true });

        button.AddChild(row);
    }

    private bool IsLit(WardrobeCell cell)
    {
        return cell.Shelf.Worn
            ? _outfit.TryGetValue(cell.Shelf, out var worn) && worn == cell.Id
            : _pick is { } pick && pick.Id == cell.Id;
    }

    private void Click(WardrobeCell cell)
    {
        if (!cell.Shelf.Worn)
        {
            _pick = cell;
            _count = 1;
        }
        else
        {
            _pick = null;
            if (IsLit(cell))
                _outfit.Remove(cell.Shelf);
            else
                Pick(cell);

            _doll.Dress(_outfit);
        }

        Say(string.Empty);
        Refresh();
    }

    private void Pick(WardrobeCell cell)
    {
        foreach (var worn in _outfit.Keys.Where(shelf => shelf.Slots[0] == cell.Shelf.Slots[0]).ToList())
            _outfit.Remove(worn);

        _outfit[cell.Shelf] = cell.Id;
    }

    private void PickSex(int index)
    {
        if (_doll.Female == (index == 0))
            return;

        _doll.SwapSex();
        _doll.Dress(_outfit);
        Refresh();
    }

    private void Take()
    {
        if (_pick is { } pick)
            OnTake?.Invoke(pick.Id, _count);
        else
            Send(false);
    }

    private void Send(bool wear)
    {
        if (_outfit.Count > 0)
            OnOutfit?.Invoke(_outfit.Values.ToList(), wear);
    }

    private void Refresh()
    {
        var picked = _pick != null;
        _doll.Visible = !picked;
        _left.Visible = !picked;
        _right.Visible = !picked;
        _sex.Visible = !picked && _doll.BothSexes;
        _sex.Pick(_doll.Female ? 0 : 1);
        _big.Visible = picked;
        _wear.Visible = !picked;
        _wear.Disabled = _outfit.Count == 0;
        _take.Disabled = !picked && _outfit.Count == 0;
        _take.Text = Loc.GetString(picked ? "wardrobe-take" : "wardrobe-take-bag");

        _about.RemoveAllChildren();
        if (_pick is { } pick)
            ShowPick(pick);
        else if (_outfit.Count == 0)
            _about.AddChild(HudParts.Tell(Loc.GetString("wardrobe-empty")));
        else
            ShowOutfit();
    }

    private void ShowPick(WardrobeCell pick)
    {
        _icons.Show(_big, pick.Id, 192f, 48f);
        _about.AddChild(HudParts.Tell(pick.Label, HudPalette.Cream));
        var hint = pick.Shelf.Id == WardrobeCatalogSystem.LeashShelf
            ? "wardrobe-about-leash"
            : _catalog.IsPlaced(pick.Id) ? "wardrobe-about-parcel" : "wardrobe-about-hand";
        var about = HudParts.Tell(Loc.GetString(hint));
        about.Margin = new Thickness(0, 6, 0, 0);
        _about.AddChild(about);

        var number = HudParts.Say(_count.ToString(), color: HudPalette.Cream);
        number.MinWidth = 22;
        number.Align = Label.AlignMode.Center;
        var row = HudParts.Row(10);
        row.Margin = new Thickness(0, 10, 0, 0);
        row.AddChild(Stepper("-", -1, number));
        row.AddChild(number);
        row.AddChild(Stepper("+", 1, number));
        _about.AddChild(row);
    }

    private Control Stepper(string sign, int step, Label number)
    {
        var button = HudParts.Press(sign, LobbyHudStyles.Button, () =>
        {
            _count = Math.Clamp(_count + step, 1, WardrobeLimits.MaxCount);
            number.Text = _count.ToString();
        });
        button.SetSize = new Vector2(30, 28);
        return button;
    }

    private void ShowOutfit()
    {
        foreach (var (shelf, id) in _outfit.OrderBy(worn => Array.IndexOf(Layers, worn.Key.Id)))
        {
            var icon = new SpriteView { SetSize = new Vector2(32, 32) };
            _icons.Show(icon, id, 32f, 32f);
            var label = HudParts.Say(_prototypes.Index(id).Name);
            label.HorizontalExpand = true;
            label.ClipText = true;
            label.ToolTip = label.Text;
            label.MouseFilter = MouseFilterMode.Pass;
            var row = HudParts.Row();
            row.Margin = new Thickness(0, 3);
            row.AddChild(icon);
            row.AddChild(label);
            row.AddChild(HudParts.Glyph(HudIconKind.Close, Loc.GetString("wardrobe-take-off"), () =>
            {
                _outfit.Remove(shelf);
                _doll.Dress(_outfit);
                Refresh();
            }));
            _about.AddChild(row);
        }
    }

    private Control Turner(HudIconKind kind, string hint, int step, HAlignment side)
    {
        var button = HudParts.Glyph(kind, Loc.GetString(hint), () => _doll.Turn(step));
        button.HorizontalAlignment = side;
        button.Margin = new Thickness(6, 0);
        return button;
    }

    private static Control Divider()
    {
        return new PanelContainer { SetWidth = 1, VerticalExpand = true, PanelOverride = new StyleBoxFlat(HudPalette.LineDim) };
    }

    private Control BuildHead()
    {
        var row = HudParts.Row(12);
        row.Margin = new Thickness(8, 4, 8, 4);
        row.AddChild(new HudHeader { Title = Loc.GetString("wardrobe-title"), HorizontalExpand = false, SetWidth = NavWidth - 16 });
        row.AddChild(_search);
        row.AddChild(HudParts.Glyph(HudIconKind.Close, Loc.GetString("wardrobe-close"), Close));
        return row;
    }

    private Control BuildNav()
    {
        var column = HudParts.Column();
        column.Margin = new Thickness(8, 8, 8, 12);
        string? group = null;
        foreach (var shelf in _catalog.Shelves)
        {
            if (shelf.Items.Count == 0)
                continue;

            if (shelf.Group != group)
            {
                var caption = HudParts.Say(Loc.GetString(shelf.Group), LobbyHudStyles.BodyBold, HudPalette.TextDim);
                caption.Margin = new Thickness(8, group == null ? 4 : 12, 8, 4);
                column.AddChild(caption);
                group = shelf.Group;
            }

            var row = new WardrobeShelfRow(Loc.GetString(shelf.Title), shelf.Items.Count, () => Open(shelf));
            _rows[shelf] = row;
            column.AddChild(row);
        }

        var scroll = HudParts.Scroll(column, false);
        scroll.HorizontalExpand = false;
        scroll.SetWidth = NavWidth;
        return scroll;
    }

    private Control BuildMiddle()
    {
        _heading.HorizontalExpand = true;
        _none.HorizontalAlignment = HAlignment.Center;
        _none.VerticalAlignment = VAlignment.Top;
        _none.Margin = new Thickness(0, 40, 0, 0);
        var caption = HudParts.Row(12);
        caption.Margin = new Thickness(14, 10, 14, 6);
        caption.AddChild(_heading);
        caption.AddChild(_total);
        var field = new Control { VerticalExpand = true, HorizontalExpand = true, Margin = new Thickness(12, 4, 8, 12) };
        field.AddChild(_grid);
        field.AddChild(_none);
        var column = HudParts.Column();
        column.AddChild(caption);
        column.AddChild(field);
        return column;
    }

    private Control BuildSide()
    {
        var view = new PanelContainer { SetHeight = ViewHeight, PanelOverride = new StyleBoxFlat(HudPalette.Void) };
        view.AddChild(_doll);
        view.AddChild(_big);
        view.AddChild(_left);
        view.AddChild(_right);

        _about.Margin = new Thickness(14, 8, 10, 8);
        _status.Margin = new Thickness(14, 6);
        _status.Visible = false;
        _take.HorizontalExpand = true;
        _wear.HorizontalExpand = true;
        var foot = HudParts.Row();
        foot.Margin = new Thickness(12, 11, 12, 13);
        foot.AddChild(_take);
        foot.AddChild(_wear);

        var column = HudParts.Column();
        column.HorizontalExpand = false;
        column.SetWidth = SideWidth;
        column.AddChild(view);
        column.AddChild(HudParts.Line());
        column.AddChild(_sex);
        column.AddChild(HudParts.Scroll(_about, false));
        column.AddChild(_status);
        column.AddChild(HudParts.Line());
        column.AddChild(foot);
        return column;
    }
}
