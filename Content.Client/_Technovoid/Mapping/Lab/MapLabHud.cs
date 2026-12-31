using System.Linq;
using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Content.Shared._Technovoid.Mapping.Lab;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Mapping.Lab;

public sealed class MapLabHud
{
    private const float Edge = 12f;
    private const float PanelTop = 78f;
    private const float ToastGap = 14f;

    private readonly MapLabTags _tags;
    private readonly MapLabStrip _strip;
    private readonly MapLabDock _dock;

    public readonly MapLabPanel Panel;
    public readonly MapLabToast Toast;

    public MapLabHud(MapLabSystem lab)
    {
        _tags = new MapLabTags(lab);
        Panel = new MapLabPanel(lab);
        _strip = new MapLabStrip(lab);
        _dock = new MapLabDock(lab);
        Toast = new MapLabToast(lab);
        var root = IoCManager.Resolve<IUserInterfaceManager>().WindowRoot;
        foreach (var control in new Control[] { _tags, Panel, _strip, _dock, Toast })
            root.AddChild(control);

        _tags.SetPositionFirst();
        LayoutContainer.SetAnchorPreset(_tags, LayoutContainer.LayoutPreset.Wide);
        LayoutContainer.SetPosition(Panel, new Vector2(Edge, PanelTop));
    }

    public void Refresh()
    {
        Panel.Refresh();
        _strip.Refresh();
        _tags.Refresh();
    }

    public void RefreshFiles()
    {
        Panel.RefreshFiles();
    }

    public void Arrange()
    {
        _strip.Arrange();
        _dock.Arrange();
        var area = _strip.Area;
        Center(_strip, area, area.Top + Edge);
        Center(_dock, area, area.Bottom - Edge - _dock.Height);
        Center(Toast, area, area.Bottom - Edge - _dock.Height - ToastGap - Toast.Height);
        _tags.Arrange();
    }

    public void Remove()
    {
        foreach (var control in new Control[] { _tags, Panel, _strip, _dock, Toast })
            control.Orphan();
    }

    private static void Center(Control control, UIBox2 area, float top)
    {
        var left = MathF.Max(area.Left + Edge, area.Left + (area.Width - control.Width) / 2f);
        var spot = new Vector2(MathF.Round(left), MathF.Round(top));
        if (!control.Position.EqualsApprox(spot))
            LayoutContainer.SetPosition(control, spot);
    }
}

public sealed class MapLabStrip : PanelContainer
{
    private const float SlimWidth = 620f;

    private readonly MapLabSystem _lab;
    private readonly Button _name;
    private readonly LineEdit _edit = new() { MinWidth = 190, Visible = false, StyleClasses = { LobbyHudStyles.Input } };
    private readonly Label _autosave = HudParts.Say(string.Empty, color: HudPalette.TextDim);
    private readonly Button _save;
    private readonly RichTextLabel _question = HudParts.Tell(string.Empty, HudPalette.Cream);
    private readonly BoxContainer _ask = HudParts.Column(10);

    public UIBox2 Area { get; private set; }

    public MapLabStrip(MapLabSystem lab)
    {
        _lab = lab;
        MouseFilter = MouseFilterMode.Stop;
        var box = StyleBoxHud.Frame(padding: 5);
        PanelOverride = box;

        _name = HudParts.Press(string.Empty, LobbyHudStyles.Button, () => Rename(true));
        _name.ToolTip = Loc.GetString("maplab-room-rename");
        _edit.IsValid = text => text.Length <= MapLab.NameLength;
        _edit.OnTextEntered += _ => Rename(false);
        _edit.OnFocusExit += _ => Rename(false);
        _save = HudParts.Press(string.Empty, LobbyHudStyles.Accent, _lab.SaveAll);
        var exit = HudParts.Press(Loc.GetString("maplab-exit"), LobbyHudStyles.Button, () =>
        {
            if (_lab.Unsaved == 0)
                _lab.Leave(false);
            else
                _ask.Visible = !_ask.Visible;
        });

        var row = HudParts.Row(10);
        row.HorizontalAlignment = HAlignment.Center;
        row.AddChild(_name);
        row.AddChild(_edit);
        row.AddChild(_autosave);
        row.AddChild(_save);
        row.AddChild(exit);

        var answers = HudParts.Row();
        answers.HorizontalAlignment = HAlignment.Center;
        answers.AddChild(HudParts.Press(Loc.GetString("maplab-exit-save"), LobbyHudStyles.Accent, () =>
        {
            _ask.Visible = false;
            _lab.Leave(true);
        }));
        answers.AddChild(HudParts.Press(Loc.GetString("maplab-exit-anyway"), LobbyHudStyles.Danger, () => _lab.Leave(false)));
        answers.AddChild(HudParts.Press(Loc.GetString("maplab-exit-stay"), LobbyHudStyles.Button, () => _ask.Visible = false));
        _question.MaxWidth = 420;
        _question.HorizontalAlignment = HAlignment.Center;
        _ask.Margin = new Thickness(8, 10, 8, 4);
        _ask.Visible = false;
        _ask.AddChild(_question);
        _ask.AddChild(answers);

        var column = HudParts.Column();
        column.AddChild(row);
        column.AddChild(_ask);
        AddChild(column);
    }

    public void Refresh()
    {
        var unsaved = _lab.Unsaved;
        _name.Text = _lab.Room?.Label;
        _save.Text = unsaved > 0 ? Loc.GetString("maplab-save-all", ("count", unsaved)) : Loc.GetString("maplab-save-none");
        _save.Disabled = unsaved == 0;
        _question.SetMessage(Loc.GetString("maplab-exit-question", ("count", unsaved)), HudPalette.Cream);
        if (unsaved == 0)
            _ask.Visible = false;
    }

    public void Arrange()
    {
        Area = _lab.WorkArea();
        _autosave.Visible = Area.Width > SlimWidth;
        var left = (int) _lab.AutosaveIn;
        var text = Loc.GetString("maplab-autosave", ("time", $"{left / 60}:{left % 60:00}"));
        if (_autosave.Text != text)
            _autosave.Text = text;
    }

    private void Rename(bool open)
    {
        if (_edit.Visible == open)
            return;

        _edit.Visible = open;
        _name.Visible = !open;
        if (open)
        {
            _edit.SetText(_lab.Room?.Label ?? string.Empty);
            _edit.GrabKeyboardFocus();
            return;
        }

        _lab.NameRoom(_edit.Text);
        Refresh();
    }
}

public sealed class MapLabDock : PanelContainer
{
    private const float ItemWidth = 74f;
    private const float WideWidth = 8 * ItemWidth + 60f;

    private readonly MapLabSystem _lab;
    private readonly List<(ContainerButton Button, HudIcon Icon, Label Caption, Func<bool> Active)> _items = new();

    public MapLabDock(MapLabSystem lab)
    {
        _lab = lab;
        MouseFilter = MouseFilterMode.Stop;
        PanelOverride = StyleBoxHud.Frame(padding: 3);
        var row = HudParts.Row(2);
        Add(row, HudIconKind.Crate, "maplab-dock-items", () => _lab.PlacingTile == false, _lab.OpenItems);
        Add(row, HudIconKind.Tile, "maplab-dock-tiles", () => _lab.PlacingTile == true, _lab.OpenTiles);
        Add(row, HudIconKind.Decal, "maplab-dock-decals", () => false, _lab.OpenDecals);
        Add(row, HudIconKind.Picker, "maplab-dock-pick", () => _lab.Tool == MapLabTool.Pick, () => _lab.ToggleTool(MapLabTool.Pick));
        Add(row, HudIconKind.Eraser, "maplab-dock-erase", () => _lab.Erasing, _lab.ToggleEraser);
        row.AddChild(new PanelContainer { SetWidth = 1, Margin = new Thickness(6, 4), PanelOverride = new StyleBoxFlat(HudPalette.LineDim) });
        Add(row, HudIconKind.Move, "maplab-dock-move", () => _lab.Tool == MapLabTool.Move, () => _lab.ToggleTool(MapLabTool.Move));
        Add(row, HudIconKind.Sew, "maplab-dock-sew", () => false, () => _lab.Act(MapLabAction.Sew));
        Add(row, HudIconKind.Bolt, "maplab-dock-helper", () => _lab.HelperOpen, _lab.ToggleHelper);
        AddChild(row);
    }

    public void Arrange()
    {
        var wide = _lab.WorkArea().Width > WideWidth;
        foreach (var (button, icon, caption, active) in _items)
        {
            var on = active();
            var hover = button.IsHovered;
            button.MinWidth = wide ? ItemWidth : 40;
            caption.Visible = wide;
            icon.IconColor = caption.FontColorOverride = on ? HudPalette.Fg : hover ? HudPalette.Cream : HudPalette.Text;
            var box = (StyleBoxFlat) button.StyleBoxOverride!;
            box.BackgroundColor = on ? HudPalette.FgFaint : hover ? HudPalette.PanelHover : Color.Transparent;
            box.BorderColor = on ? HudPalette.Fg : Color.Transparent;
        }
    }

    private void Add(Control row, HudIconKind kind, LocId title, Func<bool> active, Action pressed)
    {
        var box = new StyleBoxFlat { BorderThickness = new Thickness(1) };
        box.SetContentMarginOverride(StyleBox.Margin.All, 6);
        var text = Loc.GetString(title);
        var icon = new HudIcon { Kind = kind, SetSize = new Vector2(22, 22) };
        var caption = HudParts.Say(text);
        caption.HorizontalAlignment = HAlignment.Center;
        var column = HudParts.Column(3);
        column.AddChild(icon);
        column.AddChild(caption);
        var button = new ContainerButton { StyleBoxOverride = box, ToolTip = text };
        button.OnPressed += _ => pressed();
        button.AddChild(column);
        row.AddChild(button);
        _items.Add((button, icon, caption, active));
    }
}

public sealed class MapLabToast : PanelContainer
{
    private static readonly TimeSpan Short = TimeSpan.FromSeconds(3.6);
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(MapLab.UndoSeconds);

    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private readonly RichTextLabel _text = HudParts.Tell(string.Empty);
    private readonly Button _undo;
    private TimeSpan _until;

    public MapLabToast(MapLabSystem lab)
    {
        MouseFilter = MouseFilterMode.Stop;
        Visible = false;
        _text.MaxWidth = 460;
        _text.VerticalAlignment = VAlignment.Center;
        _undo = HudParts.Press(Loc.GetString("maplab-undo"), LobbyHudStyles.Accent, () =>
        {
            Visible = false;
            lab.Undo();
        });
        var row = HudParts.Row(14);
        row.AddChild(_text);
        row.AddChild(_undo);
        AddChild(row);
    }

    public void Say(string text, bool bad = false, bool undo = false)
    {
        PanelOverride = StyleBoxHud.Frame(frame: bad ? HudPalette.Bad : HudPalette.FgDim, padding: 7);
        _text.SetMessage(text, HudPalette.Cream);
        _undo.Visible = undo;
        _until = _timing.RealTime + (undo ? Long : Short);
        Visible = true;
        SetPositionLast();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (Visible && _timing.RealTime > _until)
            Visible = false;
    }
}

public sealed class MapLabTags : LayoutContainer
{
    private const float Gap = 6f;

    private readonly MapLabSystem _lab;
    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private readonly IEyeManager _eye = IoCManager.Resolve<IEyeManager>();
    private readonly SharedTransformSystem _transform;
    private readonly Dictionary<NetEntity, MapLabTag> _tags = new();

    public MapLabTags(MapLabSystem lab)
    {
        _lab = lab;
        _transform = _entities.System<SharedTransformSystem>();
        MouseFilter = MouseFilterMode.Ignore;
    }

    public void Refresh()
    {
        var grids = _lab.Room?.Grids ?? new List<MapLabGridInfo>();
        foreach (var gone in _tags.Keys.Where(key => grids.All(grid => grid.Grid != key)).ToArray())
        {
            _tags[gone].Orphan();
            _tags.Remove(gone);
        }

        foreach (var grid in grids)
        {
            if (!_tags.TryGetValue(grid.Grid, out var tag))
            {
                _tags[grid.Grid] = tag = new MapLabTag(_lab, grid);
                AddChild(tag);
            }

            tag.Refresh(grid);
        }
    }

    public void Arrange()
    {
        Visible = _lab.ShowNames;
        if (!Visible)
            return;

        var view = _eye.MainViewport is Control viewport ? viewport.GlobalRect : GlobalRect;
        foreach (var (net, tag) in _tags)
        {
            if (Spot(net) is not { } spot || !view.Contains(spot))
            {
                tag.Modulate = Color.Transparent;
                tag.MouseFilter = MouseFilterMode.Ignore;
                SetPosition(tag, new Vector2(-9999, -9999));
                continue;
            }

            tag.Modulate = Color.White;
            tag.MouseFilter = MouseFilterMode.Stop;
            var place = spot - GlobalPosition - new Vector2(tag.Width / 2f, tag.Height + Gap);
            SetPosition(tag, new Vector2(MathF.Round(place.X), MathF.Round(place.Y)));
        }
    }

    private Vector2? Spot(NetEntity net)
    {
        if (!_entities.TryGetEntity(net, out var uid) ||
            !_entities.TryGetComponent(uid, out MapGridComponent? grid) ||
            !_entities.TryGetComponent(uid, out TransformComponent? xform) ||
            xform.MapID != _eye.CurrentEye.Position.MapId)
            return null;

        var matrix = _transform.GetWorldMatrix(uid.Value);
        var box = grid.LocalAABB;
        var low = new Vector2(float.MaxValue);
        var high = new Vector2(float.MinValue);
        foreach (var corner in new[] { box.BottomLeft, box.BottomRight, box.TopLeft, box.TopRight })
        {
            var point = _eye.WorldToScreen(Vector2.Transform(corner, matrix)) / UIScale;
            low = Vector2.Min(low, point);
            high = Vector2.Max(high, point);
        }

        return new Vector2((low.X + high.X) / 2f, low.Y);
    }
}

public sealed class MapLabTag : ContainerButton
{
    private readonly MapLabSystem _lab;
    private readonly MapLabStatusMark _mark = new();
    private readonly Label _name = HudParts.Say(string.Empty, LobbyHudStyles.TabTitle);
    private readonly BoxContainer _row = HudParts.Row();
    private MapLabNameEdit? _edit;
    private MapLabGridInfo _grid;

    public MapLabTag(MapLabSystem lab, MapLabGridInfo grid)
    {
        _lab = lab;
        _grid = grid;
        ToolTip = Loc.GetString("maplab-tag-hint");
        _row.AddChild(_mark);
        _row.AddChild(_name);
        AddChild(_row);
        OnPressed += _ => Edit();
        OnMouseEntered += _ => Paint(true);
        OnMouseExited += _ => Paint(false);
    }

    public void Refresh(MapLabGridInfo grid)
    {
        _grid = grid;
        _mark.Status = grid.Status;
        _name.Text = grid.Label.Length > 0 ? grid.Label : Loc.GetString("maplab-tag-unnamed");
        _name.FontColorOverride = grid.Label.Length > 0 ? HudPalette.Cream : HudParts.Warm;
        _edit?.Refresh(grid);
        Paint(false);
    }

    private void Edit()
    {
        _lab.Select(_grid.Grid);
        if (_edit != null)
            return;

        _edit = new MapLabNameEdit(_lab, _grid) { MinWidth = 190 };
        _edit.Finished += Finish;
        _name.Visible = false;
        _row.AddChild(_edit);
        _edit.Focus();
    }

    private void Finish()
    {
        _edit?.Orphan();
        _edit = null;
        _name.Visible = true;
        Refresh(_grid);
    }

    private void Paint(bool hover)
    {
        var lit = _lab.Selected == _grid.Grid;
        var box = HudPalette.Box(lit ? HudPalette.FgFaint : HudPalette.Panel, lit || hover ? HudPalette.Fg : HudPalette.Border, 5);
        box.SetContentMarginOverride(StyleBox.Margin.Vertical, 4);
        box.SetContentMarginOverride(StyleBox.Margin.Horizontal, 10);
        StyleBoxOverride = box;
    }
}
