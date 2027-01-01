using System.Linq;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Shared._LuaM.CCVar;
using Content.Shared._Technovoid.Consent;
using Content.Shared._Technovoid.Diseases;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.Client._Technovoid.Consent;

public sealed partial class ConsentPicker : BoxContainer
{
    [Dependency] private IConfigurationManager _cfg = default!;

    private const int AdultAge = 18;

    private readonly HudSegment _modes;
    private readonly RichTextLabel _about = HudParts.Tell(string.Empty);
    private readonly RichTextLabel _note = HudParts.Tell(string.Empty);
    private readonly BoxContainer _list = HudParts.Column(6);
    private readonly BoxContainer _darkBox = HudParts.Column(4);
    private readonly Dictionary<ConsentGroup, (CheckBox Box, Label State)> _rows = new();
    private readonly (CheckBox Box, Label State) _dark;

    private bool _adult = true;

    public ConsentPicker()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 10;
        HorizontalExpand = true;

        _modes = new HudSegment(
            [
                Loc.GetString("technovoid-consent-mode-none"),
                Loc.GetString("technovoid-consent-mode-partial"),
                Loc.GetString("technovoid-consent-mode-full"),
            ],
            index => ErpConsent.Choose(_cfg, (ConsentMode) index))
        {
            SeparationOverride = 6,
        };
        foreach (var button in _modes.Children)
            button.MinHeight = 40;

        AddChild(_modes);
        AddChild(_about);
        foreach (var group in ErpConsent.Groups)
            _rows[group] = AddRow(_list, ErpConsent.GetName(group), allowed => ErpConsent.Allow(_cfg, group, allowed));

        _dark = AddRow(_darkBox, Loc.GetString("technovoid-consent-dark"), AllowDark);
        _darkBox.AddChild(HudParts.Tell(Loc.GetString("technovoid-consent-dark-hint")));
        AddChild(_list);
        AddChild(_darkBox);
        AddChild(_note);
        Refresh();
    }

    public void SetAge(int age)
    {
        _adult = age >= AdultAge;
        Refresh();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _cfg.OnValueChanged(LuaMCVars.RpErpEnabled, OnEnabled);
        _cfg.OnValueChanged(ConsentCVars.Groups, OnGroups);
        _cfg.OnValueChanged(DiseaseCVars.DarkConsent, OnEnabled);
        Refresh();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _cfg.UnsubValueChanged(LuaMCVars.RpErpEnabled, OnEnabled);
        _cfg.UnsubValueChanged(ConsentCVars.Groups, OnGroups);
        _cfg.UnsubValueChanged(DiseaseCVars.DarkConsent, OnEnabled);
    }

    private static (CheckBox Box, Label State) AddRow(BoxContainer list, string name, Action<bool> allow)
    {
        var box = new CheckBox { Text = name, HorizontalExpand = true };
        box.OnToggled += args => allow(args.Pressed);
        var state = HudParts.Say(string.Empty);
        state.VerticalAlignment = VAlignment.Center;

        var row = HudParts.Row();
        row.AddChild(box);
        row.AddChild(state);
        list.AddChild(row);
        return (box, state);
    }

    private static void Show((CheckBox Box, Label State) row, bool open)
    {
        row.Box.Pressed = open;
        row.State.Text = Loc.GetString(open ? "technovoid-consent-open" : "technovoid-consent-closed");
        row.State.FontColorOverride = open ? HudPalette.Good : HudPalette.TextDim;
    }

    private void AllowDark(bool allowed)
    {
        _cfg.SetCVar(DiseaseCVars.DarkConsent, allowed);
        _cfg.SaveToFile();
    }

    private void OnEnabled(bool enabled)
    {
        Refresh();
    }

    private void OnGroups(int groups)
    {
        Refresh();
    }

    private void Refresh()
    {
        var mode = _adult ? ErpConsent.GetMode(_cfg) : ConsentMode.None;
        var groups = (ConsentGroup) _cfg.GetCVar(ConsentCVars.Groups);

        _modes.Pick((int) mode);
        foreach (var button in _modes.Children.OfType<Button>())
            button.Disabled = !_adult;

        var about = mode == ConsentMode.Partial && ErpConsent.GetOpen((int) groups) == ConsentGroup.None ? "empty" : mode.ToString().ToLowerInvariant();
        _about.SetMessage(Loc.GetString(_adult ? $"technovoid-consent-about-{about}" : "technovoid-consent-young"), HudPalette.Text);
        _note.Visible = _adult;
        _note.SetMessage(Loc.GetString("technovoid-consent-note"), HudPalette.TextDim);

        _list.Visible = mode == ConsentMode.Partial;
        foreach (var (group, row) in _rows)
            Show(row, (groups & group) != 0);

        _darkBox.Visible = mode != ConsentMode.None;
        Show(_dark, _cfg.GetCVar(DiseaseCVars.DarkConsent));
    }
}
