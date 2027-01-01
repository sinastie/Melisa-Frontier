using System.Linq;
using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Shared._Technovoid.Command;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Technovoid.Command;

public sealed class CommandDock : BoxContainer
{
    private const int SquadCount = 9;
    private const float ScrollRoom = 12f;

    private readonly TechnovoidCommandViewSystem _view;
    private readonly IEntityManager _ents;
    private readonly CommandLook _look;
    private readonly List<SquadPlate> _squads = new();
    private readonly Dictionary<CommandTool, CommandPlate> _orders = new();
    private readonly List<(CommandPlate Plate, Func<CommandUnit, bool> Fits)> _modes = new();
    private readonly Dictionary<CommandForm, CommandPlate> _forms = new();
    private readonly List<Control> _captions = new();
    private readonly Dictionary<string, CommandHealth> _health = new();
    private readonly BoxContainer _kinds;
    private readonly CommandText _count;
    private readonly CommandText _doing;
    private readonly CommandText _queue;
    private readonly CommandText _none;
    private string _cards = string.Empty;

    public CommandDock(TechnovoidCommandViewSystem view, IEntityManager ents, CommandLook look, bool stacked)
    {
        _view = view;
        _ents = ents;
        _look = look;
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = (int) look.Px(6);

        _count = new CommandText(look.Strong, ink: HudPalette.Cream);
        _doing = new CommandText(look.Body, CommandFit.Trim, ink: HudPalette.TextDim) { Flush = true };
        _queue = new CommandText(look.Body, CommandFit.Trim, ink: HudPalette.TextDim) { Flush = true };
        _none = new CommandText(look.Body, CommandFit.Wrap, Loc.GetString("mobcommand-none"), HudPalette.TextDim)
        {
            VerticalAlignment = VAlignment.Top,
            MaxWidth = look.Px(206),
        };
        _kinds = Line(4);

        var modes = Modes();
        modes.HorizontalExpand = stacked;
        var bar = new BoxContainer { Orientation = stacked ? LayoutOrientation.Vertical : LayoutOrientation.Horizontal };
        var tools = stacked ? new BoxContainer { Orientation = LayoutOrientation.Horizontal } : bar;
        bar.AddChild(Chosen());
        bar.AddChild(Divider(stacked));
        tools.AddChild(Orders());
        tools.AddChild(Divider(false));
        tools.AddChild(modes);
        if (stacked)
            bar.AddChild(tools);

        AddChild(Squads());
        AddChild(new PanelContainer
        {
            PanelOverride = Panel(),
            MouseFilter = MouseFilterMode.Stop,
            Children = { bar },
        });
    }

    public static StyleBoxFlat Panel(Color? border = null)
    {
        return new StyleBoxFlat
        {
            BackgroundColor = HudPalette.Panel.WithAlpha(0.95f),
            BorderColor = border ?? HudPalette.Border,
            BorderThickness = new Thickness(1),
        };
    }

    public void Even()
    {
        Even(_orders.Values);
        Even(_captions);
        Even(_squads.Select(squad => squad.Plate));
    }

    public static void Even(IEnumerable<Control> controls)
    {
        var all = controls.ToArray();
        var width = 0f;
        foreach (var control in all)
        {
            control.Measure(Vector2Helpers.Infinity);
            width = MathF.Max(width, control.DesiredSize.X);
        }

        foreach (var control in all)
        {
            control.MinWidth = MathF.Ceiling(width);
        }
    }

    public void Refresh()
    {
        var chosen = _view.Chosen();
        _count.Words = chosen.Count == 0 ? Loc.GetString("mobcommand-chosen-none") : Loc.GetString("mobcommand-chosen", ("count", chosen.Count));
        _doing.Words = Doing(chosen);
        var steps = chosen.Count == 0 ? 0 : chosen.Max(unit => unit.Tasks.Count);
        _queue.Words = steps > 1 ? Loc.GetString("mobcommand-queue", ("count", steps)) : string.Empty;
        _none.Visible = chosen.Count == 0;

        foreach (var (tool, plate) in _orders)
        {
            plate.Disabled = chosen.Count == 0;
            plate.Lit = _view.Mode == tool;
        }

        foreach (var (plate, fits) in _modes)
        {
            var same = chosen.Count(unit => unit.Ordered && fits(unit));
            plate.Lit = same > 0 && same == chosen.Count;
            plate.Half = same > 0 && same < chosen.Count;
        }

        foreach (var (form, plate) in _forms)
        {
            plate.Lit = _view.Form == form;
        }

        for (var i = 0; i < _squads.Count; i++)
        {
            Refresh(_squads[i], i + 1);
        }

        Cards(chosen.GroupBy(unit => unit.Proto).OrderBy(group => group.Key, StringComparer.Ordinal).Select(group => group.ToList()).ToList());
    }

    public static string Doing(TechnovoidCommandViewSystem view, CommandUnit unit)
    {
        if (!unit.Ordered)
            return Loc.GetString("mobcommand-do-self");

        return unit.Tasks.Count > 0 && view.Steps.TryGetValue(unit.Tasks[0].Step, out var step)
            ? Loc.GetString($"mobcommand-do-{step.Order.ToString().ToLowerInvariant()}")
            : Loc.GetString("mobcommand-do-wait");
    }

    private string Doing(List<CommandUnit> chosen)
    {
        var groups = chosen.GroupBy(unit => Doing(_view, unit)).ToList();
        if (groups.Count == 1)
            return chosen.Count > 1 && !chosen[0].Ordered ? Loc.GetString("mobcommand-do-selves") : groups[0].Key;

        return string.Join(", ", groups.Select(group => $"{group.Key} {group.Count()}"));
    }

    private void Refresh(SquadPlate squad, int index)
    {
        var members = _view.Squad(index);
        squad.Plate.Lit = members.Count > 0 && members.Count == _view.Picked.Count && members.All(_view.Picked.Contains);
        squad.Count.Words = members.Count > 0 ? members.Count.ToString() : string.Empty;
        var ink = squad.Plate.Lit ? HudPalette.Cream : members.Count > 0 ? HudPalette.Text : HudPalette.TextDim;
        squad.Count.Ink = ink;
        squad.Number.Ink = ink;
        squad.Plate.ToolTip = members.Count > 0
            ? Loc.GetString("mobcommand-squad-hint", ("index", index))
            : Loc.GetString("mobcommand-squad-empty", ("index", index));

        var face = members.GroupBy(uid => _view.Units[uid].Proto).OrderByDescending(group => group.Count()).FirstOrDefault();
        var shown = Face(face);
        if (squad.Shown == shown)
            return;

        squad.Shown = shown;
        squad.Face.SetEntity(shown);
    }

    private EntityUid? Face(IEnumerable<NetEntity>? uids)
    {
        foreach (var uid in uids ?? Enumerable.Empty<NetEntity>())
        {
            if (_ents.TryGetEntity(uid, out var mob))
                return mob;
        }

        return null;
    }

    private void Cards(List<List<CommandUnit>> kinds)
    {
        var faces = kinds.Select(kind => Face(kind.Select(unit => unit.Uid))).ToList();
        var cards = string.Join("|", kinds.Select((kind, i) => $"{kind[0].Proto} {kind.Count} {faces[i]}"));
        if (_cards != cards)
        {
            _cards = cards;
            _health.Clear();
            _kinds.RemoveAllChildren();
            for (var i = 0; i < kinds.Count; i++)
            {
                _kinds.AddChild(Card(kinds[i], faces[i]));
            }
        }

        foreach (var kind in kinds)
        {
            _health[kind[0].Proto].Share = kind.Sum(unit => unit.Health) / (100f * kind.Count);
        }
    }

    private CommandPlate Card(List<CommandUnit> kind, EntityUid? face)
    {
        var proto = kind[0].Proto;
        var plate = new CommandPlate(_look.Px(4), _look.Px(3), () => _view.Pick(Same(proto)))
        {
            MinSize = new Vector2(_look.Px(62), _look.Px(72)),
            Second = () => _view.Pick(Same(proto), CommandPick.Cut),
        };
        if (face is { } uid && _ents.TryGetComponent(uid, out MetaDataComponent? meta))
            plate.ToolTip = Loc.GetString("mobcommand-kind-hint", ("name", meta.EntityName));

        plate.AddChild(Portrait(face, 54));
        plate.AddChild(new CommandText(_look.Mono, words: kind.Count > 1 ? kind.Count.ToString() : string.Empty, ink: HudPalette.Cream)
        {
            HorizontalAlignment = HAlignment.Right,
            VerticalAlignment = VAlignment.Top,
        });
        var health = new CommandHealth
        {
            SetHeight = _look.Px(3),
            VerticalAlignment = VAlignment.Bottom,
        };
        plate.AddChild(health);
        _health[proto] = health;
        return plate;
    }

    private List<NetEntity> Same(string proto)
    {
        return _view.Chosen().Where(unit => unit.Proto == proto).Select(unit => unit.Uid).ToList();
    }

    private SpriteView Portrait(EntityUid? uid, float side)
    {
        var view = new SpriteView(_ents)
        {
            SetSize = new Vector2(_look.Px(side), _look.Px(side)),
            Stretch = SpriteView.StretchMode.Fill,
            OverrideDirection = Direction.South,
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Top,
        };
        view.SetEntity(uid);
        return view;
    }

    private BoxContainer Line(float gap)
    {
        return new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = (int) _look.Px(gap),
        };
    }

    private BoxContainer Column(float side)
    {
        return new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            SeparationOverride = (int) _look.Px(7),
            Margin = new Thickness(_look.Px(side), _look.Px(10)),
        };
    }

    private static Control Divider(bool flat)
    {
        return new PanelContainer
        {
            SetSize = flat ? new Vector2(float.NaN, 1f) : new Vector2(1f, float.NaN),
            PanelOverride = new StyleBoxFlat { BackgroundColor = HudPalette.LineDim },
        };
    }

    private Control Head(CommandText title, CommandText note)
    {
        var head = Line(10);
        head.MinHeight = _look.Px(20);
        head.AddChild(title);
        head.AddChild(note);
        return head;
    }

    private Control Squads()
    {
        var row = Line(4);
        for (var i = 1; i <= SquadCount; i++)
        {
            var index = i;
            var number = new CommandText(_look.Mono, words: index.ToString());
            var count = new CommandText(_look.Mono) { Flush = true, MinWidth = _look.Px(14) };
            var face = Portrait(null, 28);
            face.HorizontalExpand = true;
            face.VerticalAlignment = VAlignment.Center;
            var inside = Line(1);
            inside.AddChild(number);
            inside.AddChild(face);
            inside.AddChild(count);
            var plate = new CommandPlate(_look.Px(5), _look.Px(4), () => _view.CallSquad(index, false))
            {
                MinSize = new Vector2(_look.Px(58), _look.Px(40)),
                Back = HudPalette.Panel,
                Second = () => _view.CallSquad(index, true),
            };
            plate.AddChild(inside);
            row.AddChild(plate);
            _squads.Add(new SquadPlate(plate, number, count, face));
        }

        row.AddChild(new Control { HorizontalExpand = true });
        var leave = new CommandPlate(_look.Px(12), _look.Px(4), _view.Leave)
        {
            MinHeight = _look.Px(40),
            Back = HudPalette.Panel,
        };
        leave.AddChild(new CommandText(_look.Body, words: Loc.GetString("mobcommand-leave")));
        row.AddChild(leave);
        return row;
    }

    private Control Chosen()
    {
        var column = Column(12);
        column.HorizontalExpand = true;
        column.MinWidth = _look.Px(206);
        column.AddChild(Head(_count, _doing));
        var scroll = new ScrollContainer
        {
            HScrollEnabled = true,
            VScrollEnabled = false,
            HorizontalExpand = true,
            VerticalExpand = true,
        };
        _kinds.VerticalAlignment = VAlignment.Top;
        scroll.AddChild(_kinds);
        column.AddChild(new Control
        {
            SetHeight = _look.Px(72) + ScrollRoom,
            Children = { scroll, _none },
        });
        return column;
    }

    private Control Orders()
    {
        var column = Column(12);
        column.AddChild(Head(new CommandText(_look.Strong, words: Loc.GetString("mobcommand-order"), ink: HudPalette.Cream), _queue));
        var grid = new GridContainer
        {
            Columns = 4,
            HSeparationOverride = (int) _look.Px(4),
            VSeparationOverride = (int) _look.Px(4),
        };
        foreach (var info in CommandTools.All)
        {
            var inside = Line(7);
            inside.AddChild(new CommandGlyph(info.Bits, info.Ink, _look.Px(18)));
            inside.AddChild(new CommandText(_look.Body, words: Loc.GetString($"mobcommand-tool-{info.Id}")) { HorizontalExpand = true });
            inside.AddChild(new CommandText(_look.Mono, words: info.Letter, ink: HudPalette.TextDim));
            var plate = new CommandPlate(_look.Px(8), _look.Px(4), () => _view.Arm(info.Tool))
            {
                MinSize = new Vector2(_look.Px(124), _look.Px(40)),
            };
            plate.AddChild(inside);
            grid.AddChild(plate);
            _orders[info.Tool] = plate;
        }

        column.AddChild(grid);
        return column;
    }

    private Control Modes()
    {
        var column = Column(12);
        column.SeparationOverride = (int) _look.Px(4);
        column.MinWidth = _look.Px(238);
        var fire = Segment("fire", column);
        foreach (var value in new[] { CommandFire.Free, CommandFire.Reply, CommandFire.None })
        {
            _modes.Add((Choice(fire, "fire", value.ToString(), () => _view.SetFire(value)), unit => unit.Fire == value));
        }

        var form = Segment("form", column);
        foreach (var value in new[] { CommandForm.Crowd, CommandForm.Line, CommandForm.Wedge, CommandForm.Ring })
        {
            _forms[value] = Choice(form, "form", value.ToString(), () => _view.SetForm(value));
        }

        var pace = Segment("pace", column);
        foreach (var value in new[] { CommandPace.Walk, CommandPace.Run })
        {
            _modes.Add((Choice(pace, "pace", value.ToString(), () => _view.SetPace(value)), unit => unit.Pace == value));
        }

        return column;
    }

    private BoxContainer Segment(string mode, Control column)
    {
        var row = Line(8);
        var caption = new CommandText(_look.Body, words: Loc.GetString($"mobcommand-{mode}"), ink: HudPalette.TextDim) { MinWidth = _look.Px(36) };
        _captions.Add(caption);
        row.AddChild(caption);
        var choices = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 2,
            HorizontalExpand = true,
        };
        row.AddChild(choices);
        column.AddChild(row);
        return choices;
    }

    private CommandPlate Choice(Control row, string mode, string value, Action act)
    {
        var plate = new CommandPlate(_look.Px(6), _look.Px(2), act)
        {
            MinHeight = _look.Px(26),
            HorizontalExpand = true,
        };
        plate.AddChild(new CommandText(_look.Body, words: Loc.GetString($"mobcommand-{mode}-{value.ToLowerInvariant()}")) { HorizontalAlignment = HAlignment.Center });
        row.AddChild(plate);
        return plate;
    }

    private sealed class SquadPlate(CommandPlate plate, CommandText number, CommandText count, SpriteView face)
    {
        public readonly CommandPlate Plate = plate;
        public readonly CommandText Number = number;
        public readonly CommandText Count = count;
        public readonly SpriteView Face = face;
        public EntityUid? Shown;
    }
}
