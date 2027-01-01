using System.Linq;
using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Content.Shared._Technovoid.Diseases;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;

namespace Content.Client._Technovoid.Diseases;

public sealed class InfectorWindow : BaseWindow
{
    private const float ResizeMargin = 7;
    private const int TileGap = 4;
    private const int TilesInRow = 6;
    private static readonly byte[] Ranges = [1, 3, 5];
    private static readonly DiseaseGroup[] Private = [DiseaseGroup.Charm, DiseaseGroup.Intimate, DiseaseGroup.Dark];

    private readonly IPrototypeManager _prototypes = IoCManager.Resolve<IPrototypeManager>();
    private readonly List<AmpouleTile> _tiles = new();
    private readonly LineEdit _search = new() { Margin = new Thickness(4, 10, 0, 0), StyleClasses = { LobbyHudStyles.Input } };
    private readonly WrapContainer _rack = new() { SeparationOverride = 12, CrossSeparationOverride = 12 };
    private readonly PanelContainer _picture = new() { SetSize = new Vector2(100, 196), VerticalAlignment = VAlignment.Top };
    private readonly Label _label = HudParts.Say(string.Empty, LobbyHudStyles.BodyBold, HudPalette.Cream);
    private readonly RichTextLabel _about = HudParts.Tell(string.Empty);
    private readonly RichTextLabel _closed = HudParts.Tell(string.Empty, HudParts.Warm);
    private readonly BoxContainer _log = HudParts.Column(1);
    private readonly HudSegment _mode;
    private readonly HudSegment _plant;
    private readonly HudSegment _range;
    private readonly HudSegment _stage;
    private readonly Control _modeRow;
    private readonly Control _plantRow;
    private readonly Control _rangeRow;
    private readonly Control _stageRow;
    private readonly HudSwitch _contagious;
    private readonly HudSwitch _pierce;
    private readonly BoxContainer _switches = HudParts.Row(20);

    private InfectorSettings _settings = new();
    private List<InfectorOwn> _own = new();
    private HashSet<string> _off = new();
    private string _shown = string.Empty;

    public event Action<InfectorSettings>? OnSet;

    public InfectorWindow()
    {
        MouseFilter = MouseFilterMode.Stop;
        Resizable = true;
        MinSize = new Vector2(560, 600);
        SetSize = new Vector2(660, 760);

        _search.PlaceHolder = Loc.GetString("technovoid-infector-search");
        _search.OnTextChanged += _ => Fill();
        _mode = Segment("technovoid-infector-mode", 4, index => _settings.Mode = (InfectorMode) index);
        _plant = new HudSegment(
            [Loc.GetString("technovoid-infector-mode-plant"), Loc.GetString("technovoid-infector-mode-4")],
            index => Change(() => _settings.Mode = index == 0 ? InfectorMode.Inject : InfectorMode.Cure));
        _range = Segment("technovoid-infector-range", 3, index => _settings.Range = Ranges[index]);
        _stage = Segment("technovoid-infector-stage", 4, index => _settings.Stage = (DiseaseStage) index);
        _modeRow = Named("technovoid-infector-mode", _mode);
        _plantRow = Named("technovoid-infector-mode", _plant);
        _rangeRow = Named("technovoid-infector-range", _range);
        _stageRow = Named("technovoid-infector-stage", _stage);
        _contagious = Switch("technovoid-infector-contagious", on => _settings.Contagious = on);
        _pierce = Switch("technovoid-infector-pierce", on => _settings.Pierce = on);

        var column = HudParts.Column();
        column.AddChild(BuildHead());
        column.AddChild(_search);
        var rack = HudParts.Scroll(_rack, false);
        rack.Margin = new Thickness(4, 10, 0, 10);
        column.AddChild(rack);
        column.AddChild(HudParts.Line());
        column.AddChild(BuildPick());
        column.AddChild(HudParts.Line());
        var log = HudParts.Scroll(_log, false);
        log.VerticalExpand = false;
        log.SetHeight = 72;
        log.Margin = new Thickness(4, 8, 0, 2);
        column.AddChild(log);

        var panel = new PanelContainer { StyleClasses = { LobbyHudStyles.Window }, HorizontalExpand = true, VerticalExpand = true };
        panel.AddChild(column);
        AddChild(panel);
        Fill();
    }

    public void Load(InfectorState state)
    {
        _settings = state.Settings;
        var changed = !_own.SequenceEqual(state.Own) || !_off.SetEquals(state.Off);
        _own = state.Own;
        _off = state.Off;
        _log.RemoveAllChildren();
        if (state.Log.Count == 0)
            _log.AddChild(HudParts.Say(Loc.GetString("technovoid-infector-log-empty"), LobbyHudStyles.MonoDim));

        foreach (var line in state.Log)
            _log.AddChild(HudParts.Tell(line));

        if (changed)
        {
            _shown = string.Empty;
            Fill();
            return;
        }

        Refresh();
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

    private Control BuildHead()
    {
        var row = HudParts.Row();
        row.Margin = new Thickness(4, 0, 0, 0);
        row.AddChild(new HudHeader { Title = Loc.GetString("technovoid-infector-title") });
        row.AddChild(HudParts.Glyph(HudIconKind.Close, Loc.GetString("technovoid-infector-close"), Close));
        return row;
    }

    private Control BuildPick()
    {
        var options = HudParts.Column(6);
        options.AddChild(_label);
        options.AddChild(_about);
        options.AddChild(_closed);
        options.AddChild(_modeRow);
        options.AddChild(_plantRow);
        options.AddChild(_rangeRow);
        options.AddChild(_stageRow);
        _switches.AddChild(_contagious);
        _switches.AddChild(_pierce);
        options.AddChild(_switches);

        var row = HudParts.Row(14);
        row.Margin = new Thickness(4, 10, 0, 8);
        row.AddChild(_picture);
        row.AddChild(options);
        return row;
    }

    private HudSegment Segment(string key, int count, Action<int> set)
    {
        var titles = Enumerable.Range(1, count).Select(index => Loc.GetString($"{key}-{index}")).ToArray();
        return new HudSegment(titles, index => Change(() => set(index)));
    }

    private HudSwitch Switch(string key, Action<bool> set)
    {
        return new HudSwitch(Loc.GetString(key), on => Change(() => set(on))) { HorizontalExpand = true, ToolTip = Loc.GetString($"{key}-hint") };
    }

    private static Control Named(string key, Control content)
    {
        var label = HudParts.Say(Loc.GetString(key), color: HudPalette.TextDim);
        label.MinWidth = 70;
        var row = HudParts.Row();
        row.AddChild(label);
        row.AddChild(content);
        return row;
    }

    private void Change(Action act)
    {
        act();
        Refresh();
        OnSet?.Invoke(_settings);
    }

    private void Fill()
    {
        var query = _search.Text.Trim();
        _rack.RemoveAllChildren();
        _tiles.Clear();
        var diseases = _prototypes.EnumeratePrototypes<TechnovoidDiseasePrototype>()
            .Where(proto => !_off.Contains(proto.ID) && _own.All(own => own.Id != proto.ID))
            .OrderBy(proto => proto.Strain)
            .ToList();
        foreach (var group in Enum.GetValues<DiseaseGroup>())
        {
            AddGroup($"technovoid-group-{group.ToString().ToLowerInvariant()}", Private.Contains(group), query, diseases
                .Where(proto => proto.Group == group)
                .Select(proto => new Item(proto.ID, proto.Key, proto.LocalizedName, false))
                .Concat(_own.Where(own => own.Group == group).Select(own => new Item(own.Id, string.Empty, own.Label, false, own.Look))));
        }

        AddGroup("technovoid-group-strains", false, query, _prototypes.EnumeratePrototypes<TechnovoidStrainPrototype>()
            .OrderBy(proto => proto.Look)
            .Select(proto => new Item(proto.ID, proto.Key, proto.LocalizedName, true)));
        Refresh();
    }

    private void AddGroup(string title, bool closed, string query, IEnumerable<Item> items)
    {
        var found = items.Where(item => query.Length == 0 || item.Label.Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToList();
        if (found.Count == 0)
            return;

        var wrap = new WrapContainer { SeparationOverride = TileGap, CrossSeparationOverride = TileGap };
        foreach (var item in found)
        {
            var tile = new AmpouleTile(item.Id, item.Strain, item.Key, item.Label, item.Look);
            tile.OnPressed += _ => Change(() =>
            {
                _settings.Pick = item.Id;
                _settings.Strain = item.Strain;
                if (item.Strain && _settings.Mode != InfectorMode.Cure)
                    _settings.Mode = InfectorMode.Inject;
            });
            _tiles.Add(tile);
            wrap.AddChild(tile);
        }

        var group = HudParts.Column(4);
        group.MinWidth = TilesInRow * (AmpouleTile.Side + TileGap) - TileGap;
        group.AddChild(HudParts.Say(Loc.GetString(title), color: closed ? HudParts.Warm : HudPalette.TextDim));
        group.AddChild(wrap);
        _rack.AddChild(group);
    }

    private void Refresh()
    {
        foreach (var tile in _tiles)
            tile.Light(tile.Pick == _settings.Pick && tile.Strain == _settings.Strain);

        _mode.Pick((int) _settings.Mode);
        _plant.Pick(_settings.Mode == InfectorMode.Cure ? 1 : 0);
        _range.Pick(Array.IndexOf(Ranges, _settings.Range));
        _stage.Pick((int) _settings.Stage);
        _modeRow.Visible = !_settings.Strain;
        _plantRow.Visible = _settings.Strain;
        _rangeRow.Visible = !_settings.Strain && _settings.Mode == InfectorMode.Air;
        _stageRow.Visible = _settings.Mode != InfectorMode.Cure;
        _switches.Visible = !_settings.Strain && _settings.Mode is (InfectorMode.Inject or InfectorMode.Air);
        _contagious.Set(_settings.Contagious);
        _pierce.Set(_settings.Pierce);
        ShowPick();
    }

    private void ShowPick()
    {
        if (_shown == _settings.Pick)
            return;

        Control picture;
        string label;
        string about;
        var closed = false;
        var found = _own.FindIndex(own => own.Id == _settings.Pick);
        if (_settings.Strain && _prototypes.TryIndex<TechnovoidStrainPrototype>(_settings.Pick, out var strain))
            (picture, label, about) = (AmpouleTile.Picture(strain.Key, 3), strain.LocalizedName, strain.Line("how"));
        else if (found >= 0)
            (picture, label, about, closed) = (AmpouleTile.Picture(_own[found].Look, 3), _own[found].Label, _own[found].About, true);
        else if (_prototypes.TryIndex<TechnovoidDiseasePrototype>(_settings.Pick, out var disease))
            (picture, label, about, closed) = (AmpouleTile.Picture(disease.Key, 3), disease.LocalizedName, disease.Line("look"), disease.Adult || disease.Dark);
        else
            return;

        _shown = _settings.Pick;
        _picture.RemoveAllChildren();
        _picture.AddChild(picture);
        _label.Text = label;
        _about.SetMessage(about, HudPalette.TextDim);
        _closed.Visible = closed;
        _closed.SetMessage(closed ? Loc.GetString("technovoid-infector-consent") : string.Empty, HudParts.Warm);
    }

    private readonly record struct Item(string Id, string Key, string Label, bool Strain, AmpouleLook? Look = null);
}
