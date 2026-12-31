using System.Linq;
using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Content.Shared._Technovoid.WarpMap;
using Content.Shared.Mobs;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.WarpMap;

public sealed class WarpMapWindow : BaseWindow
{
    private const float ResizeMargin = 6;
    private const float WorldsWidth = 190;
    private const float PeopleWidth = 270;
    private const float FootHeight = 54;
    private const float Step = 1.4f;
    private static readonly TimeSpan DoubleClick = TimeSpan.FromMilliseconds(300);

    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private readonly WarpMapView _view = new();
    private readonly LineEdit _find = new() { StyleClasses = { LobbyHudStyles.Input } };
    private readonly BoxContainer _worldList = HudParts.Column();
    private readonly BoxContainer _peopleList = HudParts.Column();
    private readonly Label _nobody = HudParts.Say(string.Empty, color: HudPalette.TextDim);
    private readonly Label _lead = HudParts.Say(string.Empty, LobbyHudStyles.BodyBold, HudPalette.Cream);
    private readonly Label _about = HudParts.Say(string.Empty, color: HudPalette.TextDim);
    private readonly Button _back;
    private readonly Button _go;

    private readonly Dictionary<NetEntity, WarpMapWorldRow> _worldRows = new();
    private readonly Dictionary<NetEntity, WarpMapPersonRow> _peopleRows = new();
    private readonly Dictionary<NetEntity, WarpMapPlanet> _planets = new();
    private List<WarpMapWorld> _worlds = new();
    private List<NetEntity> _worldOrder = new();
    private List<NetEntity> _peopleOrder = new();
    private TimeSpan _ready;

    public event Action<NetEntity>? OnPlanetNeeded;
    public event Action<WarpMapTarget>? OnWarp;
    public event Action? OnBack;

    public WarpMapWindow()
    {
        MouseFilter = MouseFilterMode.Stop;
        MinSize = new Vector2(820, 520);
        SetSize = new Vector2(1040, 680);
        _back = HudParts.Press(Loc.GetString("warp-map-back"), LobbyHudStyles.Button, () => OnBack?.Invoke());
        _go = HudParts.Press(Loc.GetString("warp-map-go"), LobbyHudStyles.Primary, Jump);
        _back.Visible = false;
        _back.VerticalAlignment = VAlignment.Center;
        _go.VerticalAlignment = VAlignment.Center;
        _go.MinWidth = 120;

        var head = HudParts.Row();
        head.AddChild(new HudHeader { Title = Loc.GetString("warp-map-title") });
        head.AddChild(HudParts.Glyph(HudIconKind.Close, Loc.GetString("warp-map-close"), Close));

        var columns = HudParts.Row(0);
        columns.VerticalExpand = true;
        columns.AddChild(BuildWorlds());
        columns.AddChild(Divider());
        columns.AddChild(BuildMap());
        columns.AddChild(Divider());
        columns.AddChild(BuildPeople());

        var column = HudParts.Column();
        column.AddChild(head);
        column.AddChild(columns);
        column.AddChild(HudParts.Line());
        column.AddChild(BuildFoot());
        var panel = new PanelContainer { StyleClasses = { LobbyHudStyles.Window }, HorizontalExpand = true, VerticalExpand = true };
        panel.AddChild(column);
        AddChild(panel);

        _view.OnPicked += Aim;
        _view.OnJump += Jump;
        _find.OnTextChanged += _ => RefreshPeople();
        RefreshTarget();
    }

    public void SetWorlds(WarpMapWorldsMessage message)
    {
        _worlds = message.Worlds;
        _view.Places = message.Places.OrderBy(place => place.Kind).ThenByDescending(place => place.Side).ToList();
        if (_view.World is { } world)
        {
            var known = _worlds.Where(other => other.Map == world.Map).ToList();
            _view.World = known.Count > 0 ? known[0] : null;
            AskPlanet();
        }

        RefreshWorlds();
        RefreshPeople();
    }

    public void SetPeople(WarpMapPeopleMessage message)
    {
        var moved = message.Map != _view.Mine;
        _view.People = message.People;
        _view.Mine = message.Map;
        _view.Me = message.Position;
        _ready = message.Ready;
        _back.Visible = message.Back;

        if (_view.Target is { Entity: { } entity } target)
        {
            foreach (var person in message.People)
            {
                if (person.Entity == entity)
                    _view.Target = target with { Map = person.Map, Position = person.Position };
            }
        }

        if (moved && message.Map.IsValid())
        {
            _view.Target = null;
            Show(message.Map);
        }
        else if (_view.World == null && _worlds.Count > 0)
        {
            Show(_worlds[0].Map);
        }

        RefreshWorlds();
        RefreshPeople();
        RefreshTarget();
    }

    public void SetPlanet(WarpMapPlanetMessage message)
    {
        if (message.Terrain == null)
            return;

        _planets[message.Planet] = new WarpMapPlanet(message);
        AskPlanet();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        var wait = (int) Math.Ceiling((_ready - _timing.CurTime).TotalSeconds);
        _go.Disabled = _view.Target == null || wait > 0;
        _back.Disabled = wait > 0;
        var text = wait > 0 ? Loc.GetString("warp-map-wait", ("seconds", wait)) : Loc.GetString("warp-map-go");
        if (_go.Text != text)
            _go.Text = text;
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

    private Control BuildWorlds()
    {
        _worldList.Margin = new Thickness(0, 10, 8, 10);
        var scroll = HudParts.Scroll(_worldList, false);
        scroll.HorizontalExpand = false;
        scroll.SetWidth = WorldsWidth;
        return scroll;
    }

    private Control BuildMap()
    {
        var tools = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            HorizontalAlignment = HAlignment.Right,
            VerticalAlignment = VAlignment.Top,
            Margin = new Thickness(0, 10, 10, 0),
        };
        tools.AddChild(Tool(HudIconKind.Closer, "warp-map-closer", () => _view.Magnify(Step)));
        tools.AddChild(Tool(HudIconKind.Farther, "warp-map-farther", () => _view.Magnify(1f / Step)));
        tools.AddChild(Tool(HudIconKind.Locate, "warp-map-me", () =>
        {
            Show(_view.Mine);
            _view.Fit(_view.Me, 2f);
        }));

        var holder = new Control { HorizontalExpand = true, VerticalExpand = true };
        holder.AddChild(_view);
        holder.AddChild(tools);
        return holder;
    }

    private Control BuildPeople()
    {
        _find.PlaceHolder = Loc.GetString("warp-map-find");
        _find.Margin = new Thickness(10, 10, 4, 8);
        _nobody.Margin = new Thickness(8, 14);
        _peopleList.Margin = new Thickness(10, 0, 4, 8);
        var column = HudParts.Column();
        column.HorizontalExpand = false;
        column.SetWidth = PeopleWidth;
        column.AddChild(_find);
        column.AddChild(HudParts.Scroll(_peopleList, false));
        return column;
    }

    private Control BuildFoot()
    {
        _lead.ClipText = true;
        _about.ClipText = true;
        var text = HudParts.Column();
        text.VerticalAlignment = VAlignment.Center;
        text.AddChild(_lead);
        text.AddChild(_about);
        var row = HudParts.Row(14);
        row.MinHeight = FootHeight;
        row.Margin = new Thickness(6, 9, 2, 4);
        row.AddChild(text);
        row.AddChild(_back);
        row.AddChild(_go);
        return row;
    }

    private static Control Divider()
    {
        return new PanelContainer { SetWidth = 1, PanelOverride = new StyleBoxFlat(HudPalette.LineDim) };
    }

    private static Button Tool(HudIconKind kind, LocId hint, Action act)
    {
        var button = HudParts.Glyph(kind, Loc.GetString(hint), act);
        button.SetSize = new Vector2(30, 30);
        return button;
    }

    private void Show(NetEntity map)
    {
        foreach (var world in _worlds)
        {
            if (world.Map != map)
                continue;

            _view.World = world;
            _view.Fit();
            AskPlanet();
            RefreshWorlds();
            return;
        }
    }

    private void AskPlanet()
    {
        _view.Planet = null;
        if (_view.World is not { Planet: { } planet, Layer: not WarpMapLayer.Orbit })
            return;

        if (_planets.TryGetValue(planet, out var known))
            _view.Planet = known;
        else
            OnPlanetNeeded?.Invoke(planet);
    }

    private void Aim(WarpMapTarget target)
    {
        _view.Target = target;
        RefreshPeople();
        RefreshTarget();
    }

    private void Jump()
    {
        if (_view.Target is not { } target || _timing.CurTime < _ready)
            return;

        OnWarp?.Invoke(target);
        _view.Target = null;
        RefreshPeople();
        RefreshTarget();
    }

    private void PickPerson(NetEntity entity, bool jump)
    {
        foreach (var person in _view.People)
        {
            if (person.Entity != entity)
                continue;

            if (_view.World?.Map != person.Map)
                Show(person.Map);

            if (_view.World?.Map == person.Map)
                _view.Look(person.Position);

            Aim(new WarpMapTarget(person.Map, person.Position, person.Name, entity));
            if (jump)
                Jump();

            return;
        }
    }

    private void RefreshTarget()
    {
        if (_view.Target is not { } target)
        {
            _lead.Text = Loc.GetString("warp-map-where");
            _about.Text = Loc.GetString("warp-map-hint");
            return;
        }

        _lead.Text = target.Label;
        _about.Text = Loc.GetString(
            "warp-map-target",
            ("place", Describe(target.Map, true)),
            ("x", (int) MathF.Round(target.Position.X)),
            ("y", (int) MathF.Round(target.Position.Y)));
    }

    private string Describe(NetEntity map, bool space)
    {
        foreach (var world in _worlds)
        {
            if (world.Map == map)
            {
                return world.Planet == null && !space
                    ? world.Name
                    : Loc.GetString("warp-map-layer", ("group", world.Group), ("name", world.Name));
            }
        }

        return Loc.GetString("warp-map-transit");
    }

    private void RefreshWorlds()
    {
        var order = _worlds.Select(world => world.Map).ToList();
        if (!order.SequenceEqual(_worldOrder))
        {
            _worldOrder = order;
            _worldList.RemoveAllChildren();
            _worldRows.Clear();
            var group = string.Empty;
            foreach (var world in _worlds)
            {
                if (world.Group != group)
                {
                    var title = HudParts.Say(world.Group, LobbyHudStyles.TabTitle, HudPalette.TextDim);
                    title.Margin = new Thickness(8, group.Length == 0 ? 0 : 8, 8, 4);
                    _worldList.AddChild(title);
                    group = world.Group;
                }

                var row = new WarpMapWorldRow();
                var map = world.Map;
                row.OnPressed += _ => Show(map);
                _worldRows.Add(map, row);
                _worldList.AddChild(row);
            }
        }

        foreach (var world in _worlds)
        {
            var count = _view.People.Count(person => person.Map == world.Map);
            _worldRows[world.Map].Set(world.Name, count, _view.World?.Map == world.Map);
        }
    }

    private void RefreshPeople()
    {
        var find = _find.Text.Trim();
        var people = _view.People
            .Where(person => find.Length == 0 || person.Name.Contains(find, StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(person => Urgency(person.State))
            .ThenBy(person => person.Name)
            .ToList();
        var order = people.Select(person => person.Entity).ToList();
        if (!order.SequenceEqual(_peopleOrder) || people.Count == 0)
        {
            _peopleOrder = order;
            _peopleList.RemoveAllChildren();
            foreach (var entity in _peopleRows.Keys.Where(entity => !order.Contains(entity)).ToList())
                _peopleRows.Remove(entity);

            foreach (var entity in order)
            {
                if (!_peopleRows.TryGetValue(entity, out var row))
                    _peopleRows.Add(entity, row = BuildPerson(entity));

                _peopleList.AddChild(row);
            }

            if (people.Count == 0)
            {
                _nobody.Text = Loc.GetString(find.Length == 0 ? "warp-map-empty" : "warp-map-nobody");
                _peopleList.AddChild(_nobody);
            }
        }

        foreach (var person in people)
        {
            _peopleRows[person.Entity].Set(
                person.Name,
                person.Place.Length > 0 ? person.Place : Describe(person.Map, false),
                person.State,
                person.Flying,
                _view.Target?.Entity == person.Entity);
        }
    }

    private WarpMapPersonRow BuildPerson(NetEntity entity)
    {
        var row = new WarpMapPersonRow();
        var pressed = TimeSpan.Zero;
        row.OnPressed += _ =>
        {
            var again = _timing.RealTime - pressed < DoubleClick;
            pressed = again ? TimeSpan.Zero : _timing.RealTime;
            PickPerson(entity, again);
        };
        return row;
    }

    private static int Urgency(MobState state)
    {
        return state switch
        {
            MobState.Dead => 0,
            MobState.Critical => 1,
            _ => 2,
        };
    }
}
