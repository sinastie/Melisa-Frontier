using Content.Shared._Lua.SpaceHazards;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Client.Shuttles.UI;

/// <summary>
/// Warns the pilot when the shuttle enters the dense part of a dangerous nebula.
/// </summary>
public sealed partial class NavScreen
{
    private static readonly TimeSpan NebulaWarningCheckInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan NebulaWarningDuration = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan NebulaWarningCooldown = TimeSpan.FromSeconds(15);
    private static readonly SoundSpecifier NebulaWarningSound = new SoundPathSpecifier("/Audio/Effects/double_beep.ogg");
    private static readonly Color NebulaWarningColor = Color.FromHex("#FF5A4A");

    private static readonly LocId NebulaWarningText = "shuttle-console-nebula-warning";
    private static readonly LocId InterferenceWarningText = "luam-interference-warning";
    private static readonly ProtoId<NebulaWeatherPrototype> InterferenceWeather = "LuaMInterference";

    private PanelContainer? _nebulaWarning;
    private Label? _nebulaWarningLabel;
    private TimeSpan _nextNebulaWarningCheck;
    private TimeSpan _nextNebulaWarning;
    private TimeSpan _nebulaWarningHideAt;

    private void UpdateNebulaWarning()
    {
        var now = _timing.RealTime;
        if (_nebulaWarning is { Visible: true } && now >= _nebulaWarningHideAt)
            _nebulaWarning.Visible = false;

        if (now < _nextNebulaWarningCheck)
            return;

        _nextNebulaWarningCheck = now + NebulaWarningCheckInterval;

        // -- Сервер сам вешает NebulaPresence на грид в плотной части опасной туманности, клиенту достаточно проверить компонент
        if (now < _nextNebulaWarning ||
            !_entManager.TryGetComponent(_shuttleEntity, out NebulaPresenceComponent? presence) ||
            presence.ActiveWeathers.Count == 0)
        {
            return;
        }

        _nextNebulaWarning = now + NebulaWarningCooldown;
        _nebulaWarningHideAt = now + NebulaWarningDuration;
        GetNebulaWarning().Visible = true;
        var onlyInterference = presence.ActiveWeathers.Count == 1 && presence.ActiveWeathers[0] == InterferenceWeather;
        _nebulaWarningLabel!.Text = Loc.GetString((onlyInterference ? InterferenceWarningText : NebulaWarningText).Id);
        _entManager.System<SharedAudioSystem>().PlayGlobal(NebulaWarningSound, Filter.Local(), false, AudioParams.Default.WithVolume(-8f));
    }

    private PanelContainer GetNebulaWarning()
    {
        if (_nebulaWarning != null)
            return _nebulaWarning;

        _nebulaWarning = new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.Black.WithAlpha(0.6f),
                BorderColor = NebulaWarningColor,
                BorderThickness = new Thickness(1),
                ContentMarginLeftOverride = 12,
                ContentMarginRightOverride = 12,
                ContentMarginTopOverride = 4,
                ContentMarginBottomOverride = 4,
            },
            MouseFilter = MouseFilterMode.Ignore,
            Visible = false,
        };
        _nebulaWarningLabel = new Label
        {
            FontColorOverride = NebulaWarningColor,
            HorizontalAlignment = HAlignment.Center,
        };
        _nebulaWarning.AddChild(_nebulaWarningLabel);

        if (NavRadar.Parent is LayoutContainer layout)
        {
            layout.AddChild(_nebulaWarning);
            LayoutContainer.SetAnchorPreset(_nebulaWarning, LayoutContainer.LayoutPreset.CenterBottom);
            LayoutContainer.SetGrowHorizontal(_nebulaWarning, LayoutContainer.GrowDirection.Both);
            LayoutContainer.SetGrowVertical(_nebulaWarning, LayoutContainer.GrowDirection.Begin);
            LayoutContainer.SetMarginBottom(_nebulaWarning, -60);
        }

        return _nebulaWarning;
    }
}
