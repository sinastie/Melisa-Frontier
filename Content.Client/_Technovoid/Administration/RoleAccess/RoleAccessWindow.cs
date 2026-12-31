using System.Linq;
using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Content.Shared._Technovoid.Administration.RoleAccess;
using Content.Shared.Eui;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Administration.RoleAccess;

public sealed class RoleAccessWindow : BaseWindow
{
    private const float ResizeMargin = 6;
    private const float ListWidth = 370;
    private const int Abilities = 8;
    private static readonly TimeSpan NoticeTime = TimeSpan.FromSeconds(9);
    private static readonly Dictionary<AccessRole, HashSet<int>> Can = new()
    {
        [AccessRole.Player] = new HashSet<int>(),
        [AccessRole.Mapper] = new HashSet<int> { 0 },
        [AccessRole.Moderator] = new HashSet<int> { 1, 2, 3 },
        [AccessRole.Admin] = new HashSet<int> { 0, 1, 2, 3, 4, 5 },
        [AccessRole.Host] = new HashSet<int> { 0, 1, 2, 3, 4, 5, 6, 7 },
    };

    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private readonly LineEdit _search = new() { StyleClasses = { LobbyHudStyles.Input } };
    private readonly HudSegment _tabs;
    private readonly BoxContainer _list = HudParts.Column();
    private readonly BoxContainer _details = HudParts.Column(6);
    private readonly BoxContainer _abilities = HudParts.Row(22);
    private readonly RichTextLabel _note = HudParts.Tell(string.Empty);
    private readonly Button _undo;
    private readonly Button _advanced;
    private readonly Dictionary<AccessRole, RoleCard> _cards = new();

    private List<AccessPerson> _people = new();
    private string _key = string.Empty;
    private NetUserId? _selected;
    private AccessRole? _sure;
    private TimeSpan? _until;
    private int _tab;

    public event Action<EuiMessageBase>? Sent;

    public RoleAccessWindow()
    {
        MouseFilter = MouseFilterMode.Stop;
        MinSize = new Vector2(740, 460);
        SetSize = new Vector2(900, 690);

        var head = HudParts.Row();
        head.AddChild(new HudHeader { Title = Loc.GetString("access-title") });
        head.AddChild(HudParts.Glyph(HudIconKind.Close, Loc.GetString("access-close"), Close));

        _search.PlaceHolder = Loc.GetString("access-find");
        _search.OnTextChanged += _ => RefreshList();
        _search.OnTextEntered += _ =>
        {
            if (Shown().FirstOrDefault() is { } first)
                Select(first.Id);
        };
        _tabs = new HudSegment(new[] { string.Empty, string.Empty, string.Empty }, index =>
        {
            _tab = index;
            RefreshList();
        });
        _tabs.Pick(0);

        var find = HudParts.Column(8);
        find.Margin = new Thickness(12, 12, 12, 10);
        find.AddChild(_search);
        find.AddChild(_tabs);
        _list.Margin = new Thickness(12, 0, 10, 8);
        var left = HudParts.Column();
        left.HorizontalExpand = false;
        left.SetWidth = ListWidth;
        left.AddChild(find);
        left.AddChild(HudParts.Scroll(_list, false));

        _details.Margin = new Thickness(18, 16);
        var columns = HudParts.Row(0);
        columns.VerticalExpand = true;
        columns.AddChild(left);
        columns.AddChild(new PanelContainer { SetWidth = 1, PanelOverride = new Robust.Client.Graphics.StyleBoxFlat(HudPalette.LineDim) });
        columns.AddChild(HudParts.Scroll(_details, false));

        _note.VerticalAlignment = VAlignment.Center;
        _undo = HudParts.Press(Loc.GetString("access-undo"), LobbyHudStyles.Accent, () =>
        {
            Quiet();
            Sent?.Invoke(new AccessUndoMessage());
        });
        _advanced = HudParts.Press(Loc.GetString("access-advanced"), LobbyHudStyles.Button, () => Sent?.Invoke(new AccessDetailsMessage()));
        var foot = HudParts.Row(16);
        foot.Margin = new Thickness(16, 9, 16, 10);
        foot.MinHeight = 32;
        foot.AddChild(_note);
        foot.AddChild(_undo);
        foot.AddChild(_advanced);

        var column = HudParts.Column();
        column.AddChild(head);
        column.AddChild(columns);
        column.AddChild(HudParts.Line());
        column.AddChild(foot);
        var panel = new PanelContainer { StyleClasses = { LobbyHudStyles.Window }, HorizontalExpand = true, VerticalExpand = true };
        panel.AddChild(column);
        AddChild(panel);
        Quiet();
        RefreshList();
        RefreshDetails();
    }

    public void Update(List<AccessPerson> people)
    {
        var key = string.Join("\n", people.Select(person =>
            $"{person.Id} {person.Name} {person.Place} {person.Job} {person.Seen.Ticks} {person.Role} {person.Rank} {person.Paused} {person.Lock}"));
        if (key == _key)
            return;

        _key = key;
        _people = people
            .OrderBy(person => person.Place == AccessPlace.Offline)
            .ThenByDescending(person => person.Place == AccessPlace.Offline ? person.Seen : DateTime.MaxValue)
            .ThenBy(person => person.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        RefreshList();
        RefreshDetails();
    }

    public void Say(string text, bool undo)
    {
        _note.SetMessage(text, HudPalette.Cream);
        _undo.Visible = undo;
        _advanced.Visible = !undo;
        _until = _timing.RealTime + NoticeTime;
        if (!undo)
            RefreshDetails();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_until is { } until && _timing.RealTime > until)
            Quiet();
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

    private static string RoleName(AccessRole role)
    {
        return Loc.GetString($"access-role-{role.ToString().ToLowerInvariant()}");
    }

    private static Color RoleColor(AccessRole role)
    {
        return role switch
        {
            AccessRole.Mapper => HudPalette.Fg,
            AccessRole.Moderator => Color.FromHex("#9DB8E8"),
            AccessRole.Admin => HudPalette.Caution,
            AccessRole.Host => HudParts.Warm,
            _ => HudPalette.Text,
        };
    }

    private static string When(DateTime moment)
    {
        var date = moment.ToLocalTime();
        var time = $"{date.Hour:00}:{date.Minute:00}";
        var today = DateTime.Now.Date;
        if (date.Date == today)
            return Loc.GetString("access-when-today", ("time", time));

        return date.Date == today.AddDays(-1)
            ? Loc.GetString("access-when-yesterday", ("time", time))
            : Day(date);
    }

    private static string Day(DateTime date)
    {
        return Loc.GetString("access-when-date", ("day", date.Day), ("month", date.Month));
    }

    private static string Played(TimeSpan time)
    {
        return time.TotalHours >= 1
            ? Loc.GetString("access-played-hours", ("count", (int) time.TotalHours))
            : Loc.GetString("access-played-minutes", ("count", time.Minutes));
    }

    private static string Place(AccessPerson person)
    {
        return person.Place switch
        {
            AccessPlace.Lobby => Loc.GetString("access-place-lobby"),
            AccessPlace.Lab => Loc.GetString("access-place-lab"),
            AccessPlace.Ghost => Loc.GetString("access-place-ghost"),
            AccessPlace.Round when person.Job != null => Loc.GetString("access-place-job", ("job", person.Job)),
            AccessPlace.Round => Loc.GetString("access-place-round"),
            _ => Loc.GetString("access-place-offline", ("when", When(person.Seen))),
        };
    }

    private static bool InTab(AccessPerson person, int tab)
    {
        return tab switch
        {
            0 => person.Place != AccessPlace.Offline,
            1 => true,
            _ => person.Role != AccessRole.Player,
        };
    }

    private bool Hit(AccessPerson person)
    {
        return person.Name.Contains(_search.Text.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private List<AccessPerson> Shown()
    {
        return _people.Where(person => InTab(person, _tab) && Hit(person)).ToList();
    }

    private void Quiet()
    {
        _until = null;
        _undo.Visible = false;
        _advanced.Visible = true;
        _note.SetMessage(Loc.GetString("access-note"), HudPalette.TextDim);
    }

    private void Select(NetUserId id)
    {
        _selected = id;
        _sure = null;
        RefreshList();
        RefreshDetails();
    }

    private void RefreshList()
    {
        var titles = new[] { "access-tab-online", "access-tab-all", "access-tab-rights" };
        for (var i = 0; i < titles.Length; i++)
        {
            var tab = i;
            _tabs.Rename(i, Loc.GetString(titles[i], ("count", _people.Count(person => InTab(person, tab)))));
        }

        _list.RemoveAllChildren();
        var shown = Shown();
        foreach (var person in shown)
            _list.AddChild(BuildPerson(person));

        if (shown.Count > 0)
            return;

        var elsewhere = _tab != 1 && _search.Text.Trim().Length > 0 && _people.Any(Hit);
        var empty = HudParts.Tell(Loc.GetString(elsewhere ? "access-empty-here" : "access-empty"));
        empty.Margin = new Thickness(8, 24, 8, 10);
        _list.AddChild(empty);
        if (elsewhere)
        {
            _list.AddChild(HudParts.Press(Loc.GetString("access-search-all"), LobbyHudStyles.Accent, () =>
            {
                _tab = 1;
                _tabs.Pick(1);
                RefreshList();
            }));
        }
    }

    private Control BuildPerson(AccessPerson person)
    {
        var lit = person.Id == _selected;
        var button = new ContainerButton { StyleBoxOverride = HudParts.Card(lit, false), HorizontalExpand = true, Margin = new Thickness(0, 0, 0, 4) };
        button.OnMouseEntered += _ => button.StyleBoxOverride = HudParts.Card(lit, true);
        button.OnMouseExited += _ => button.StyleBoxOverride = HudParts.Card(lit, false);
        button.OnPressed += _ => Select(person.Id);

        var state = HudParts.Say(Place(person), color: HudPalette.TextDim);
        state.ClipText = true;
        var text = HudParts.Column(1);
        text.AddChild(BuildName(person.Name));
        text.AddChild(state);
        var row = HudParts.Row(10);
        row.AddChild(new HudMark(8, HudPalette.Good, person.Place != AccessPlace.Offline));
        row.AddChild(text);
        if (person.Role != AccessRole.Player)
        {
            var name = person.Role == AccessRole.Custom && person.Rank != null ? person.Rank : RoleName(person.Role);
            var role = HudParts.Say(person.Paused ? Loc.GetString("access-paused-mark", ("role", name)) : name, LobbyHudStyles.BodyBold,
                person.Paused ? HudPalette.TextDim : RoleColor(person.Role));
            role.VerticalAlignment = VAlignment.Center;
            row.AddChild(role);
        }

        button.AddChild(row);
        return button;
    }

    private Control BuildName(string name)
    {
        var query = _search.Text.Trim();
        var at = query.Length > 0 ? name.IndexOf(query, StringComparison.OrdinalIgnoreCase) : -1;
        var row = HudParts.Row(0);
        if (at < 0)
        {
            row.AddChild(HudParts.Say(name, LobbyHudStyles.BodyBold, HudPalette.Cream));
            return row;
        }

        row.AddChild(HudParts.Say(name[..at], LobbyHudStyles.BodyBold, HudPalette.Cream));
        row.AddChild(HudParts.Say(name.Substring(at, query.Length), LobbyHudStyles.BodyBold, HudPalette.Fg));
        row.AddChild(HudParts.Say(name[(at + query.Length)..], LobbyHudStyles.BodyBold, HudPalette.Cream));
        return row;
    }

    private void RefreshDetails()
    {
        _details.RemoveAllChildren();
        _cards.Clear();
        if (_people.Find(person => person.Id == _selected) is not { } person)
        {
            var pick = HudParts.Tell(Loc.GetString("access-pick"));
            pick.Margin = new Thickness(40, 150);
            _details.AddChild(pick);
            return;
        }

        _details.AddChild(HudParts.Say(person.Name, LobbyHudStyles.Title, HudPalette.Cream));
        var about = HudParts.Tell(Loc.GetString("access-about",
            ("state", Place(person)),
            ("first", Day(person.First.ToLocalTime())),
            ("played", Played(person.Played))));
        about.Margin = new Thickness(0, 0, 0, 8);
        _details.AddChild(about);

        foreach (var role in Can.Keys)
        {
            var card = new RoleCard(RoleName(role), Loc.GetString($"access-role-{role.ToString().ToLowerInvariant()}-hint"));
            card.Disabled = person.Lock != AccessLock.None;
            card.Modulate = card.Disabled && person.Role != role ? Color.White.WithAlpha(0.45f) : Color.White;
            card.OnPressed += _ => Press(person, role);
            card.OnMouseEntered += _ => Look(person, role);
            card.OnMouseExited += _ => Look(person, null);
            card.Paint(person.Role == role, false, false);
            _cards[role] = card;
            _details.AddChild(card);
        }

        var tip = person.Lock switch
        {
            AccessLock.Founder => Loc.GetString("access-lock-founder"),
            AccessLock.Self => Loc.GetString("access-lock-self"),
            _ when person.Role == AccessRole.Custom => Loc.GetString("access-custom"),
            _ => null,
        };
        if (tip != null)
        {
            var label = HudParts.Tell(tip);
            label.Margin = new Thickness(0, 8, 0, 0);
            _details.AddChild(label);
        }

        if (person.Role != AccessRole.Player && person.Lock == AccessLock.None)
        {
            var pause = new HudSwitch(Loc.GetString("access-pause"), paused => Sent?.Invoke(new AccessPauseMessage(person.Id, paused)),
                Loc.GetString("access-pause-hint"), HudPalette.Caution) { Margin = new Thickness(0, 6, 0, 0) };
            pause.Set(person.Paused);
            _details.AddChild(pause);
        }

        _abilities.Margin = new Thickness(0, 10, 0, 0);
        _details.AddChild(_abilities);
        Look(person, null);
    }

    private void Press(AccessPerson person, AccessRole role)
    {
        if (person.Role == role)
            return;

        if (role == AccessRole.Host && _sure != role)
        {
            _sure = role;
            Look(person, role);
            return;
        }

        _sure = null;
        Sent?.Invoke(new AccessGrantMessage(person.Id, role));
        Look(person, role);
    }

    private void Look(AccessPerson person, AccessRole? look)
    {
        if (look != _sure)
            _sure = null;

        foreach (var (role, card) in _cards)
            card.Paint(person.Role == role, look == role, _sure == role);

        _abilities.RemoveAllChildren();
        var seen = look ?? person.Role;
        if (!Can.TryGetValue(seen, out var can))
            return;

        var all = Enumerable.Range(0, Abilities).ToArray();
        _abilities.AddChild(BuildAbilities(Loc.GetString("access-can", ("role", RoleName(seen))), all.Where(can.Contains), true,
            "access-can-nothing"));
        _abilities.AddChild(BuildAbilities(Loc.GetString("access-cannot"), all.Where(index => !can.Contains(index)), false,
            "access-cannot-nothing"));
    }

    private static Control BuildAbilities(string title, IEnumerable<int> indexes, bool good, LocId nothing)
    {
        var column = HudParts.Column(3);
        column.VerticalAlignment = VAlignment.Top;
        column.AddChild(HudParts.Say(title, LobbyHudStyles.BodyBold, HudPalette.Cream));
        var lines = indexes.Select(index => Loc.GetString($"access-ability-{index}")).ToList();
        if (lines.Count == 0)
            lines.Add(Loc.GetString(nothing));

        foreach (var line in lines)
        {
            var row = HudParts.Row(9);
            row.AddChild(new HudMark(7, HudPalette.Good, good) { VerticalAlignment = VAlignment.Top, Margin = new Thickness(0, 6, 0, 0) });
            row.AddChild(HudParts.Tell(line, good ? HudPalette.Text : HudPalette.TextDim));
            column.AddChild(row);
        }

        return column;
    }

    private sealed class RoleCard : ContainerButton
    {
        private readonly string _hint;
        private readonly HudMark _mark = new(14, HudPalette.Fg, false);
        private readonly RichTextLabel _about;
        private readonly Label _now = HudParts.Say(Loc.GetString("access-now"), color: HudPalette.Fg);

        public RoleCard(string title, string hint)
        {
            _hint = hint;
            HorizontalExpand = true;
            _about = HudParts.Tell(hint);
            var text = HudParts.Column(1);
            text.AddChild(HudParts.Say(title, LobbyHudStyles.BodyBold, HudPalette.Cream));
            text.AddChild(_about);
            var row = HudParts.Row(12);
            row.AddChild(_mark);
            row.AddChild(text);
            row.AddChild(_now);
            AddChild(row);
        }

        public void Paint(bool current, bool hover, bool sure)
        {
            var box = sure ? HudPalette.Box(Color.FromHex("#2A1512"), HudPalette.Bad, 6) : HudParts.Card(current, hover);
            box.SetContentMarginOverride(Robust.Client.Graphics.StyleBox.Margin.Horizontal, 12);
            box.SetContentMarginOverride(Robust.Client.Graphics.StyleBox.Margin.Vertical, 7);
            StyleBoxOverride = box;
            _mark.On = current;
            _now.Visible = current;
            _about.SetMessage(sure ? Loc.GetString("access-host-sure") : _hint, sure ? Color.FromHex("#FFC2B6") : HudPalette.TextDim);
        }
    }
}
