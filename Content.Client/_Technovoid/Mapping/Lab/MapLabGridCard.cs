using System.Linq;
using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Content.Shared._Technovoid.Mapping.Lab;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Mapping.Lab;

public sealed class MapLabNameEdit : BoxContainer
{
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(0.4);

    private readonly MapLabSystem _lab;
    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private readonly LineEdit _edit = new() { HorizontalExpand = true, StyleClasses = { LobbyHudStyles.Input } };
    private readonly Label _error = HudParts.Say(string.Empty, color: HudParts.Warm);
    private MapLabGridInfo _grid;
    private TimeSpan? _due;

    public event Action? Finished;

    public MapLabNameEdit(MapLabSystem lab, MapLabGridInfo grid)
    {
        _lab = lab;
        _grid = grid;
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 4;
        HorizontalExpand = true;
        _edit.PlaceHolder = Loc.GetString("maplab-name-placeholder");
        _edit.IsValid = text => text.Length <= MapLab.NameLength;
        _edit.SetText(grid.Label);
        _edit.OnTextChanged += _ => Check();
        _edit.OnTextEntered += _ =>
        {
            if (Commit())
                _edit.ReleaseKeyboardFocus();
        };
        _edit.OnFocusExit += _ =>
        {
            Commit();
            Finished?.Invoke();
        };
        _error.Visible = false;
        AddChild(_edit);
        AddChild(_error);
    }

    public void Refresh(MapLabGridInfo grid)
    {
        _grid = grid;
        if (_edit.HasKeyboardFocus() || _due != null || _edit.Text == grid.Label)
            return;

        _edit.SetText(grid.Label);
        _error.Visible = false;
    }

    public void Focus()
    {
        _edit.GrabKeyboardFocus();
        _edit.CursorPosition = _edit.Text.Length;
        _edit.SelectionStart = 0;
    }

    public bool Commit()
    {
        _due = null;
        if (_edit.Text == _grid.Label && _grid.Label.Length > 0)
            return true;

        if (!Check())
            return false;

        _due = null;
        _lab.Rename(_grid, _edit.Text);
        return true;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_due is { } due && due <= _timing.RealTime)
            Commit();
    }

    private bool Check()
    {
        var error = _lab.NameError(_grid.Grid, _edit.Text);
        _due = error == null ? _timing.RealTime + Pause : null;
        _error.Visible = error != null;
        if (error is { } reason)
            _error.Text = Loc.GetString(reason);

        return error == null;
    }
}

public sealed class MapLabStatusMark : Control
{
    public MapLabStatus Status;

    public MapLabStatusMark()
    {
        MouseFilter = MouseFilterMode.Ignore;
        SetSize = new Vector2(9, 9);
        VerticalAlignment = VAlignment.Center;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var color = MapLabParts.StatusColor(Status);
        if (Status == MapLabStatus.Never)
            StyleBoxHud.DrawFrame(handle, PixelSizeBox, 2 * UIScale, color);
        else
            handle.DrawRect(PixelSizeBox, color);
    }
}

public sealed class MapLabGridCard : PanelContainer
{
    private readonly MapLabSystem _lab;
    private readonly Label _name = HudParts.Say(string.Empty, LobbyHudStyles.BodyBold);
    private readonly Label _size = HudParts.Say(string.Empty, color: HudPalette.TextDim);
    private readonly Label _state = HudParts.Say(string.Empty);
    private readonly MapLabStatusMark _mark = new();
    private readonly BoxContainer _details = HudParts.Column(10);
    private readonly MapLabNameEdit _edit;
    private readonly HudSegment _kinds;
    private readonly Button _save;
    private MapLabGridInfo _grid;
    private bool _open;
    private bool _hover;

    public MapLabGridCard(MapLabSystem lab, MapLabGridInfo grid)
    {
        _lab = lab;
        _grid = grid;
        Margin = new Thickness(0, 0, 0, 6);
        HorizontalExpand = true;
        MouseFilter = MouseFilterMode.Pass;
        _name.ClipText = true;

        var head = new ContainerButton { StyleBoxOverride = new StyleBoxEmpty(), HorizontalExpand = true };
        head.OnPressed += _ => _lab.Select(_open ? null : _grid.Grid);
        head.OnMouseEntered += _ => Paint(true);
        head.OnMouseExited += _ => Paint(false);

        var state = HudParts.Row(6);
        state.AddChild(_size);
        state.AddChild(new Control { MinWidth = 4 });
        state.AddChild(_mark);
        state.AddChild(_state);
        var text = HudParts.Column(2);
        text.VerticalAlignment = VAlignment.Center;
        text.AddChild(_name);
        text.AddChild(state);
        var row = HudParts.Row(12);
        row.AddChild(new MapLabPlanView(() => _lab.Plan(_grid.Grid)) { SetSize = new Vector2(78, 58) });
        row.AddChild(text);
        head.AddChild(row);

        _edit = new MapLabNameEdit(lab, grid);
        _kinds = new HudSegment(MapLabParts.Kinds.Select(kind => Loc.GetString(kind)).ToArray(), index => _lab.SetKind(_grid, (MapLabKind) index));
        _save = HudParts.Press(string.Empty, LobbyHudStyles.Primary, () => _lab.Act(MapLabAction.Save));
        var name = HudParts.Column(4);
        name.AddChild(HudParts.Say(Loc.GetString("maplab-name-title"), color: HudPalette.TextDim));
        name.AddChild(_edit);

        var actions = HudParts.Row(6);
        actions.AddChild(Action("maplab-action-fly", MapLabAction.Fly));
        actions.AddChild(Action("maplab-action-rotate", MapLabAction.Rotate));
        actions.AddChild(Action("maplab-action-copy", MapLabAction.Copy));
        actions.AddChild(BuildDelete());

        _details.Margin = new Thickness(2, 10, 2, 4);
        _details.AddChild(name);
        _details.AddChild(_kinds);
        _details.AddChild(_save);
        _details.AddChild(actions);

        var column = HudParts.Column();
        column.AddChild(head);
        column.AddChild(_details);
        AddChild(column);
        Refresh(grid);
    }

    public bool Commit()
    {
        return _edit.Commit();
    }

    public void Focus()
    {
        _edit.Focus();
    }

    public void Refresh(MapLabGridInfo grid)
    {
        _grid = grid;
        _open = _lab.Selected == grid.Grid;
        _details.Visible = _open;
        _name.Text = grid.Label.Length > 0 ? grid.Label : Loc.GetString("maplab-unnamed");
        _name.FontColorOverride = grid.Label.Length > 0 ? HudPalette.Cream : HudParts.Warm;
        _mark.Status = grid.Status;
        _kinds.Pick((int) grid.Kind);
        _save.Text = Loc.GetString(grid.Status == MapLabStatus.Saved ? "maplab-saved" : "maplab-save");
        _save.Disabled = grid.Status == MapLabStatus.Saved;
        _edit.Refresh(grid);
        Paint(_hover);
        Tick();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Tick();
    }

    private void Tick()
    {
        var tiles = _lab.Plan(_grid.Grid)?.Tiles ?? Vector2i.Zero;
        Put(_size, Loc.GetString("maplab-size", ("width", tiles.X), ("height", tiles.Y)));
        Put(_state, _grid.Status switch
        {
            MapLabStatus.Saved => Loc.GetString("maplab-state-saved", ("ago", MapLabParts.Ago(_lab.SavedAgo(_grid)))),
            MapLabStatus.Dirty => Loc.GetString("maplab-state-dirty"),
            MapLabStatus.Never => Loc.GetString("maplab-state-never"),
            _ => _grid.Author ?? Loc.GetString("maplab-game-map"),
        });
        _state.FontColorOverride = _grid.Status switch
        {
            MapLabStatus.Dirty => HudPalette.Caution,
            MapLabStatus.Never => HudParts.Warm,
            _ => HudPalette.TextDim,
        };
    }

    private static void Put(Label label, string text)
    {
        if (label.Text != text)
            label.Text = text;
    }

    private void Paint(bool hover)
    {
        _hover = hover;
        PanelOverride = HudParts.Card(_open, hover);
    }

    private Button Action(LocId title, MapLabAction action)
    {
        var button = HudParts.Press(Loc.GetString(title), LobbyHudStyles.Button, () => _lab.Act(action));
        button.HorizontalExpand = true;
        return button;
    }

    private Button BuildDelete()
    {
        var asked = false;
        var button = new Button { StyleClasses = { LobbyHudStyles.Danger }, HorizontalExpand = true };
        Ask(false);
        button.OnMouseExited += _ => Ask(false);
        button.OnPressed += _ =>
        {
            if (asked)
                _lab.Act(MapLabAction.Delete);

            Ask(!asked);
        };
        return button;

        void Ask(bool value)
        {
            asked = value;
            button.Text = Loc.GetString(value ? "maplab-sure" : "maplab-action-delete");
        }
    }
}
