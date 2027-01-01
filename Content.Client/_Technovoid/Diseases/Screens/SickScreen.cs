using Content.Client.Pinpointer.UI;
using Content.Client.Power;
using Content.Client.Shuttles.UI;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._Technovoid.Diseases.Screens;

public sealed class SickScreen
{
    public readonly EntityUid Console;

    private readonly BaseWindow _window;
    private readonly SickText _text = new();
    private readonly SickText _flight = new();
    private readonly NavScreen? _nav;
    private readonly SickVeil _veil;
    private readonly List<(Control Part, Thickness Margin)> _parts = new();
    private readonly SickMap? _map;
    private readonly SickPower? _power;
    private Vector2i _shift;
    private ScreenSickness _last;
    private bool _sick;

    public SickScreen(BaseWindow window, EntityUid console)
    {
        _window = window;
        Console = console;
        foreach (var child in window.Children)
            _parts.Add((child, child.Margin));

        var map = Find<NavMapControl>(window);
        if (map != null)
            _map = new SickMap(map);

        Control? warning = null;
        if (window is PowerMonitoringWindow power)
        {
            _power = new SickPower(power);
            warning = power.FindControl<PanelContainer>("SystemWarningPanel");
        }

        _nav = Find<NavScreen>(window);
        if (_nav != null)
        {
            var tick = new SickTick(SpoilFlight);
            _nav.AddChild(tick);
            tick.SetPositionInParent(0);
        }

        _veil = new SickVeil(Find<ShuttleNavControl>(window), map, warning);
        window.AddChild(_veil);
    }

    public bool Gone => _window.Disposed || !_window.IsInsideTree;

    public void Spoil(in ScreenSickness sick, EntityUid grid, Box2 bounds, List<Vector2i> spots)
    {
        _sick = true;
        _last = sick;
        _text.Spoil(_window, sick);
        _map?.Spoil(sick, grid, bounds, spots);
        _power?.Spoil(sick);
        _veil.Spoil(sick, grid);
        Move(sick.GetShift());
    }

    public void Heal()
    {
        if (!_sick || _window.Disposed)
            return;

        _sick = false;
        _text.Heal();
        _flight.Heal();
        _map?.Heal();
        _power?.Heal();
        _veil.Visible = false;
        Move(Vector2i.Zero);
    }

    private void SpoilFlight()
    {
        if (_sick && _nav != null)
            _flight.Spoil(_nav, _last);
    }

    private void Move(Vector2i shift)
    {
        if (shift == _shift)
            return;

        _shift = shift;
        foreach (var (part, margin) in _parts)
            part.Margin = new Thickness(margin.Left + shift.X, margin.Top + shift.Y, margin.Right - shift.X, margin.Bottom - shift.Y);
    }

    private static T? Find<T>(Control control) where T : Control
    {
        foreach (var child in control.Children)
        {
            if (child is T found)
                return found;

            if (Find<T>(child) is { } deeper)
                return deeper;
        }

        return null;
    }
}
