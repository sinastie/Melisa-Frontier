using System.Linq;
using System.Numerics;
using Content.Client._Shitmed.UserInterface.Systems.Targeting.Widgets;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Actions.Widgets;
using Content.Client.UserInterface.Systems.Ghost.Widgets;
using Content.Client.UserInterface.Systems.Hotbar.Widgets;
using Content.Client.UserInterface.Systems.Inventory.Widgets;
using Content.Shared._Technovoid.Command;
using Content.Shared.Ghost;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Systems;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Command;

public sealed partial class TechnovoidCommandViewSystem : EntitySystem
{
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IEyeManager _eyes = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly TimeSpan PingTime = TimeSpan.FromSeconds(0.7);
    private static readonly TimeSpan NoteTime = TimeSpan.FromSeconds(2.6);
    private const float StepsPerZoom = 2f;

    public readonly Dictionary<NetEntity, CommandUnit> Units = new();
    public readonly Dictionary<int, CommandStep> Steps = new();
    public readonly HashSet<NetEntity> Near = new();
    public readonly HashSet<NetEntity> Picked = new();
    public readonly List<NetEntity>[] Squads = new List<NetEntity>[10];
    public readonly List<CommandPing> Pings = new();
    public CommandForm Form = CommandForm.Crowd;
    public CommandTool? Mode;
    public bool? HelpOpen;
    public int Revision;

    private readonly List<Control> _hidden = new();
    private CommandLayer? _layer;
    private UIScreen? _screen;
    private List<NetEntity>? _pool;
    private string? _note;
    private TimeSpan _noteUntil;
    private bool _routing;
    private int _kind = -1;

    public override void Initialize()
    {
        base.Initialize();
        for (var i = 0; i < Squads.Length; i++)
        {
            Squads[i] = new List<NetEntity>();
        }

        SubscribeNetworkEvent<CommandStateEvent>(OnState);
        _input.FirstChanceOnKeyEvent += OnKey;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _input.FirstChanceOnKeyEvent -= OnKey;
        Close();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (!HasComp<TechnovoidCommanderComponent>(_player.LocalEntity) || _ui.ActiveScreen is not { } screen ||
            screen.GetWidget<MainViewport>() is not { Parent: { } parent } viewport)
        {
            Close();
            return;
        }

        if (_layer == null || _screen != screen || _layer.Parent != parent)
        {
            Close();
            _screen = screen;
            _layer = new CommandLayer(this, EntityManager);
            parent.AddChild(_layer);
            _layer.SetPositionInParent(viewport.GetPositionInParent() + 1);
            LayoutContainer.SetAnchorPreset(_layer, LayoutContainer.LayoutPreset.Wide);
        }

        Hide(screen.GetWidget<HotbarGui>());
        Hide(screen.GetWidget<InventoryGui>());
        Hide(screen.GetWidget<GhostGui>());
        Hide(screen.GetWidget<TargetingControl>());
        Hide(screen.GetWidget<ActionsBar>());
        Pings.RemoveAll(ping => _timing.RealTime - ping.At > PingTime);
        if (_note == null || _timing.RealTime < _noteUntil)
            return;

        _note = null;
        Revision++;
    }

    private void Hide(Control? widget)
    {
        if (widget is not { Visible: true })
            return;

        widget.Visible = false;
        if (!_hidden.Contains(widget))
            _hidden.Add(widget);
    }

    private void Close()
    {
        if (_layer == null)
            return;

        _layer.Orphan();
        _layer = null;
        _screen = null;
        _drag = null;
        foreach (var widget in _hidden)
        {
            if (!widget.Disposed && (widget is not GhostGui || HasComp<GhostComponent>(_player.LocalEntity)))
                widget.Visible = true;
        }

        _hidden.Clear();
        Units.Clear();
        Steps.Clear();
        Near.Clear();
        Picked.Clear();
        Pings.Clear();
        Mode = null;
        _pool = null;
        _note = null;
        _kind = -1;
    }

    private void OnState(CommandStateEvent msg)
    {
        Near.Clear();
        foreach (var unit in msg.Units)
        {
            Units[unit.Uid] = unit;
            Near.Add(unit.Uid);
            if (unit.Kind != CommandKind.Unit)
                Picked.Remove(unit.Uid);
        }

        foreach (var uid in Units.Keys.Where(Lost).ToArray())
        {
            Units.Remove(uid);
            Picked.Remove(uid);
        }

        Steps.Clear();
        foreach (var step in msg.Steps)
        {
            Steps[step.Id] = step;
        }

        Revision++;
    }

    private bool Lost(NetEntity uid)
    {
        if (Near.Contains(uid))
            return false;

        if (Units[uid].Ordered || !Picked.Contains(uid) && !Squads.Any(squad => squad.Contains(uid)))
            return true;

        return !TryGetEntity(uid, out var mob) || !_mobs.IsAlive(mob.Value);
    }

    public List<CommandUnit> Chosen()
    {
        return Picked.Where(Units.ContainsKey).Select(uid => Units[uid]).ToList();
    }

    public List<NetEntity> Squad(int index)
    {
        return Squads[index].Where(Units.ContainsKey).ToList();
    }

    public bool Where(NetEntity? uid, out Vector2 at)
    {
        at = default;
        if (!TryGetEntity(uid, out var mob) || !TryComp<TransformComponent>(mob, out var xform) || xform.MapID != _eyes.CurrentEye.Position.MapId)
            return false;

        at = _eyes.WorldToScreen(_transform.GetWorldPosition(xform));
        return true;
    }

    public bool Where(NetCoordinates spot, out Vector2 at)
    {
        at = default;
        var coordinates = GetCoordinates(spot);
        if (!coordinates.IsValid(EntityManager))
            return false;

        var position = _transform.ToMapCoordinates(coordinates);
        if (position.MapId != _eyes.CurrentEye.Position.MapId)
            return false;

        at = _eyes.WorldToScreen(position.Position);
        return true;
    }

    public float Cell()
    {
        var center = _eyes.CurrentEye.Position.Position;
        return Vector2.Distance(_eyes.WorldToScreen(center + Vector2.UnitX), _eyes.WorldToScreen(center));
    }

    public string? Note()
    {
        return _note;
    }

    public void Pick(IEnumerable<NetEntity> uids, CommandPick how = CommandPick.Set)
    {
        if (how == CommandPick.Set)
            Picked.Clear();

        foreach (var uid in uids.ToArray())
        {
            if (how == CommandPick.Cut)
                Picked.Remove(uid);
            else if (Units.TryGetValue(uid, out var unit) && unit.Kind == CommandKind.Unit)
                Picked.Add(uid);
        }

        _pool = null;
        _kind = -1;
        Revision++;
    }

    public void CallSquad(int index, bool save)
    {
        if (save)
        {
            Squads[index].Clear();
            Squads[index].AddRange(Picked);
            Revision++;
            return;
        }

        var members = Squad(index);
        if (members.Count == 0)
            return;

        var twice = _lastSquad == index && _timing.RealTime - _lastCall < SquadTwice;
        _lastSquad = index;
        _lastCall = _timing.RealTime;
        Pick(members);
        if (twice)
            Look();
    }

    public void Look()
    {
        if (Picked.Count > 0)
            RaiseNetworkEvent(new CommandLookEvent(Picked.ToList()));
    }

    public void Leave()
    {
        RaiseNetworkEvent(new CommandLeaveEvent());
    }

    public void Zoom(float delta)
    {
        if (!TryComp<ContentEyeComponent>(_player.LocalEntity, out var eye))
            return;

        var factor = MathF.Pow(SharedContentEyeSystem.ZoomMod, -delta / StepsPerZoom);
        RaisePredictiveEvent(new SharedContentEyeSystem.RequestTargetZoomEvent { TargetZoom = eye.TargetZoom * factor });
    }

    public void SetFire(CommandFire fire)
    {
        if (Picked.Count > 0)
            RaiseNetworkEvent(new CommandModeEvent(Picked.ToList()) { Fire = fire });
    }

    public void SetPace(CommandPace pace)
    {
        if (Picked.Count > 0)
            RaiseNetworkEvent(new CommandModeEvent(Picked.ToList()) { Pace = pace });
    }

    public void SetForm(CommandForm form)
    {
        Form = form;
        Revision++;
    }

    public void ToggleHelp()
    {
        HelpOpen = HelpOpen != true;
        Revision++;
    }

    public void Arm(CommandTool tool)
    {
        Revision++;
        if (Picked.Count == 0)
        {
            Mode = null;
            return;
        }

        switch (tool)
        {
            case CommandTool.Versus when Mode == CommandTool.Versus:
                if (Picked.Count > 1)
                    Send(CommandOrder.Versus);
                Mode = null;
                break;
            case CommandTool.Hold:
                Send(CommandOrder.Hold);
                Mode = null;
                break;
            case CommandTool.Free:
                RaiseNetworkEvent(new CommandFreeEvent(Picked.ToList()));
                Mode = null;
                break;
            default:
                Mode = Mode == tool ? null : tool;
                _routing = false;
                break;
        }
    }

    private void Act(MapCoordinates at, NetEntity? hit, CommandTool? tool, bool queue)
    {
        if (Picked.Count == 0 || at.MapId == MapId.Nullspace)
            return;

        switch (tool)
        {
            case CommandTool.Attack:
                Strike(CommandOrder.Attack, CommandOrder.Storm, at, hit, queue);
                break;
            case CommandTool.Guard:
                Strike(CommandOrder.Guard, CommandOrder.Guard, at, hit, queue);
                break;
            case CommandTool.Follow when hit != null:
                Strike(CommandOrder.Follow, CommandOrder.Follow, at, hit, queue);
                break;
            case CommandTool.Follow:
                return;
            case CommandTool.Patrol:
                Send(CommandOrder.Patrol, place: at, queue: _routing);
                _routing = true;
                break;
            case CommandTool.Go:
                Send(CommandOrder.Go, place: at, queue: queue);
                break;
            default:
                if (hit is not { } other || Picked.Count == 1 && Picked.Contains(other))
                    Send(CommandOrder.Go, place: at, queue: queue);
                else
                    Send(Own(other) ? CommandOrder.Guard : CommandOrder.Attack, other, queue: queue);
                break;
        }

        if (tool == null || queue)
            return;

        Mode = null;
        Revision++;
    }

    private void Strike(CommandOrder mob, CommandOrder spot, MapCoordinates at, NetEntity? hit, bool queue)
    {
        if (hit != null)
            Send(mob, hit, queue: queue);
        else
            Send(spot, place: at, queue: queue);
    }

    private bool Own(NetEntity other)
    {
        return Units.TryGetValue(other, out var unit) && unit.Kind == CommandKind.Player ||
            Picked.Count(uid => uid != other && Kin(uid, other)) * 2 >= Picked.Count(uid => uid != other);
    }

    private bool Kin(NetEntity one, NetEntity two)
    {
        return TryGetEntity(one, out var first) && TryGetEntity(two, out var second) &&
            TryComp<NpcFactionMemberComponent>(first, out var mine) && _factions.IsMemberOfAny(second.Value, mine.Factions);
    }

    private void Send(CommandOrder order, NetEntity? target = null, MapCoordinates? place = null, MapCoordinates? end = null,
        List<NetEntity>? against = null, bool queue = false)
    {
        RaiseNetworkEvent(new CommandOrderEvent(Picked.ToList(), order)
        {
            Form = Form,
            Target = target,
            Place = Anchor(place),
            End = Anchor(end),
            Against = against ?? new List<NetEntity>(),
            Queue = queue,
        });
        Ping(order, target, place);
        Ping(order, null, end);
        foreach (var foe in against ?? new List<NetEntity>())
        {
            Ping(order, foe, null);
        }
    }

    private void Ping(CommandOrder order, NetEntity? target, MapCoordinates? place)
    {
        if (target != null || place != null)
            Pings.Add(new CommandPing(target, Anchor(place), CommandTools.Ink(order), _timing.RealTime));
    }

    private NetCoordinates? Anchor(MapCoordinates? place)
    {
        return place is { } at ? GetNetCoordinates(_transform.ToCoordinates(at)) : null;
    }

    private void Say(string key)
    {
        _note = Loc.GetString(key);
        _noteUntil = _timing.RealTime + NoteTime;
        Revision++;
    }

    private void NextKind(int turn)
    {
        var chosen = Picked.Where(Units.ContainsKey).ToList();
        if (chosen.Count == 0)
            return;

        var pool = _pool is { } known && chosen.All(known.Contains) ? known.Where(Units.ContainsKey).ToList() : chosen;
        var kinds = pool.Select(uid => Units[uid].Proto).Distinct().ToList();
        if (kinds.Count < 2)
            return;

        var next = _kind + turn;
        if (next >= kinds.Count)
            next = -1;
        else if (next < -1)
            next = kinds.Count - 1;

        Pick(next < 0 ? pool : pool.Where(uid => Units[uid].Proto == kinds[next]));
        _kind = next;
        _pool = next < 0 ? null : pool;
    }
}

public enum CommandPick : byte
{
    Set,
    Add,
    Cut,
}

public readonly record struct CommandPing(NetEntity? Target, NetCoordinates? Place, Color Ink, TimeSpan At);
