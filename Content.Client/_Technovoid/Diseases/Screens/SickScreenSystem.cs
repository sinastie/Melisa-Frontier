using System.Linq;
using Content.Client.Shuttles;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Power;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Diseases.Screens;

public sealed partial class SickScreenSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IUserInterfaceManager _interface = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedUserInterfaceSystem _windows = default!;

    private const string ConsoleBase = "BaseStructureComputer";
    private const int NearRange = 4;
    private const float FarShare = 0.7f;

    private readonly List<SickScreen> _screens = new();
    private HashSet<BoundUserInterface> _known = new();
    private HashSet<BoundUserInterface> _open = new();

    public override void Initialize()
    {
        base.Initialize();
        _interface.WindowRoot.OnChildAdded += OnWindow;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _interface.WindowRoot.OnChildAdded -= OnWindow;
        foreach (var screen in _screens)
            screen.Heal();

        _screens.Clear();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        _open.Clear();
        foreach (var opened in Opened())
            _open.Add(opened);

        (_known, _open) = (_open, _known);
        for (var i = _screens.Count - 1; i >= 0; i--)
        {
            if (_screens[i].Gone)
                _screens.RemoveAt(i);
            else
                Refresh(_screens[i]);
        }
    }

    private IEnumerable<BoundUserInterface> Opened()
    {
        if (_player.LocalEntity is not { } player)
            yield break;

        foreach (var (owner, key) in _windows.GetActorUis(player))
        {
            if (_windows.TryGetOpenUi(owner, key, out var opened) && opened.IsOpened)
                yield return opened;
        }
    }

    private void OnWindow(Control control)
    {
        if (control is not BaseWindow window || Opened().FirstOrDefault(opened => !_known.Contains(opened)) is not { } fresh || !IsConsole(fresh.Owner))
            return;

        _screens.Add(new SickScreen(window, fresh.Owner));
    }

    private bool IsConsole(EntityUid uid)
    {
        if (HasComp<PowerMonitoringConsoleComponent>(uid) || HasComp<ShuttleConsoleComponent>(uid))
            return true;

        return Prototype(uid) is { } prototype && _prototypes.EnumerateAllParents<EntityPrototype>(prototype.ID).Any(parent => parent.id == ConsoleBase);
    }

    private void Refresh(SickScreen screen)
    {
        if (!TryComp(screen.Console, out TransformComponent? xform)
            || xform.GridUid is not { } grid
            || !TryComp<TechnovoidSickShipComponent>(grid, out var ship)
            || !TryComp<MapGridComponent>(grid, out var map)
            || !_prototypes.TryIndex(ship.Strain, out var strain))
        {
            screen.Heal();
            return;
        }

        var spot = _maps.TileIndicesFor(grid, map, xform.Coordinates);
        var near = ship.Spots.Any(cell => Math.Abs(cell.X - spot.X) <= NearRange && Math.Abs(cell.Y - spot.Y) <= NearRange);
        var force = ship.Force / (float) TechnovoidSickShipComponent.ForceSteps * (near ? 1f : FarShare);
        var sick = new ScreenSickness(strain.Look, force, strain.Tint, (int) (_timing.RealTime.TotalSeconds / ScreenSickness.BeatTime) % 1000000, ship.Taken, ship.Drain);
        if (sick.Shows || sick.Taken)
            screen.Spoil(sick, grid, map.LocalAABB, ship.Spots);
        else
            screen.Heal();
    }
}
