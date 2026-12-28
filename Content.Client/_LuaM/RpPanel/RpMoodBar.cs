using Content.Shared._LuaM.CCVar;
using Content.Shared._LuaM.RpPanel;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.Client._LuaM.RpPanel;

public sealed partial class RpMoodBar : Control
{
    [Dependency] private IConfigurationManager _cfg = default!;

    private static readonly RpErpMood[] Moods =
    {
        RpErpMood.Auto, RpErpMood.Tender, RpErpMood.Playful, RpErpMood.Passionate, RpErpMood.Rough,
    };

    private readonly Dictionary<RpErpMood, Button> _buttons = new();

    public RpErpMood Mood { get; private set; }

    public RpMoodBar()
    {
        IoCManager.InjectDependencies(this);

        var row = new WrapContainer { LayoutAxis = Axis.Horizontal, SeparationOverride = 4, CrossSeparationOverride = 4 };
        foreach (var mood in Moods)
        {
            var button = new Button
            {
                ToggleMode = true,
                Text = GetName(mood),
                ToolTip = Loc.GetString($"rp-panel-mood-{mood.ToString().ToLowerInvariant()}-tooltip"),
            };
            button.AddStyleClass(RpPanelStyles.ButtonErp);
            button.OnPressed += _ => Select(mood);
            _buttons[mood] = button;
            row.AddChild(button);
        }

        AddChild(row);

        var saved = (RpErpMood) _cfg.GetCVar(LuaMCVars.RpErpMood);
        Press(Enum.IsDefined(saved) ? saved : RpErpMood.Auto);
    }

    public void ShowLevel(int dominance, float arousal)
    {
        var current = RpErpFeel.Create(dominance, RpErpMood.Auto, arousal).Mood;
        _buttons[RpErpMood.Auto].Text = Mood == RpErpMood.Auto
            ? Loc.GetString("rp-panel-mood-auto-now", ("mood", GetName(current).ToLowerInvariant()))
            : GetName(RpErpMood.Auto);
    }

    private void Select(RpErpMood mood)
    {
        Press(mood);
        _cfg.SetCVar(LuaMCVars.RpErpMood, (int) mood);
        _cfg.SaveToFile();
    }

    private void Press(RpErpMood mood)
    {
        Mood = mood;
        foreach (var (key, button) in _buttons)
            button.Pressed = key == mood;
    }

    private static string GetName(RpErpMood mood)
    {
        return Loc.GetString($"rp-panel-mood-{mood.ToString().ToLowerInvariant()}");
    }
}
