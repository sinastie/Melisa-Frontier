using System.Linq;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Shared._LuaM.CCVar;
using Content.Shared._Technovoid.Consent;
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
    private readonly Dictionary<ConsentGroup, (CheckBox Box, Label State)> _rows = new();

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
            _list.AddChild(BuildRow(group));

        AddChild(_list);
        AddChild(_note);
        Refresh();
    }

    public void SetAge(int age)
    {
        _adult = age >= AdultAge;
        Refresh();
    }

    public static string GetName(ConsentGroup group)
    {
        return Loc.GetString($"technovoid-consent-group-{group.ToString().ToLowerInvariant()}");
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _cfg.OnValueChanged(LuaMCVars.RpErpEnabled, OnEnabled);
        _cfg.OnValueChanged(ConsentCVars.Groups, OnGroups);
        Refresh();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _cfg.UnsubValueChanged(LuaMCVars.RpErpEnabled, OnEnabled);
        _cfg.UnsubValueChanged(ConsentCVars.Groups, OnGroups);
    }

    private BoxContainer BuildRow(ConsentGroup group)
    {
        var box = new CheckBox { Text = GetName(group), HorizontalExpand = true };
        box.OnToggled += args => ErpConsent.Allow(_cfg, group, args.Pressed);
        var state = HudParts.Say(string.Empty);
        state.VerticalAlignment = VAlignment.Center;
        _rows[group] = (box, state);

        var row = HudParts.Row();
        row.AddChild(box);
        row.AddChild(state);
        return row;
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

        _about.SetMessage(
            Loc.GetString(_adult ? $"technovoid-consent-about-{mode.ToString().ToLowerInvariant()}" : "technovoid-consent-young"),
            HudPalette.Text);
        _note.Visible = _adult;
        _note.SetMessage(
            Loc.GetString(mode == ConsentMode.None ? "technovoid-consent-note-off" : "technovoid-consent-note"),
            HudPalette.TextDim);

        _list.Visible = mode == ConsentMode.Partial;
        foreach (var (group, (box, state)) in _rows)
        {
            var open = (groups & group) != 0;
            box.Pressed = open;
            state.Text = Loc.GetString(open ? "technovoid-consent-now" : "technovoid-consent-ask");
            state.FontColorOverride = open ? HudPalette.Good : HudPalette.TextDim;
        }
    }
}
