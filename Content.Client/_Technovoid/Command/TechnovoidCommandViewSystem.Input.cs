using System.Linq;
using System.Numerics;
using Content.Shared._Technovoid.Command;
using Robust.Client.GameObjects;
using Robust.Client.Input;
using Robust.Shared.Map;

namespace Content.Client._Technovoid.Command;

public sealed partial class TechnovoidCommandViewSystem
{
    [Dependency] private SpriteSystem _sprites = default!;

    private const float DragPixels = 6f;
    private const float LineCells = 0.8f;
    private const float Grab = 0.62f;
    private const float GrabLimit = 2.5f;
    private static readonly TimeSpan ClickTwice = TimeSpan.FromSeconds(0.35);
    private static readonly TimeSpan SquadTwice = TimeSpan.FromSeconds(0.4);

    private readonly Dictionary<string, float> _bulk = new();
    private CommandDrag? _drag;
    private NetEntity? _lastUnit;
    private TimeSpan _lastClick;
    private TimeSpan _lastCall;
    private int _lastSquad;

    public Vector2 Mouse => _input.MouseScreenPosition.Position;

    public CommandDrag? Drag => _drag;

    public bool Dragging => _drag is { } drag && Vector2.Distance(drag.From, Mouse) > DragPixels;

    public bool Hovered => _layer != null && _ui.MouseGetControl(_input.MouseScreenPosition) == _layer;

    private void OnKey(KeyEventArgs args, KeyEventType type)
    {
        if (_layer == null || args.Handled)
            return;

        var ctrl = args.Control || args.System;
        if (args.Key is Keyboard.Key.MouseLeft or Keyboard.Key.MouseRight)
        {
            OnMouse(args, type, ctrl);
            return;
        }

        if (type == KeyEventType.Up || args.Alt || _ui.KeyboardFocused != null || !Press(args.Key, type == KeyEventType.Repeat, ctrl, args.Shift))
            return;

        args.Handle();
    }

    private void OnMouse(KeyEventArgs args, KeyEventType type, bool ctrl)
    {
        var left = args.Key == Keyboard.Key.MouseLeft;
        if (type == KeyEventType.Up)
        {
            if (_drag is not { } drag || drag.Left != left)
                return;

            var moved = Dragging;
            _drag = null;
            args.Handle();
            if (left)
                Release(drag, moved, args.Shift);
            else
                Order(drag, moved, args.Shift);
            return;
        }

        if (type != KeyEventType.Down)
            return;

        var hovered = _ui.MouseGetControl(_input.MouseScreenPosition);
        if (hovered == _layer)
        {
            _ui.ReleaseKeyboardFocus();
            _drag = new CommandDrag(left, Mouse, ctrl, args.Shift);
            args.Handle();
            return;
        }

        if (!left || !ctrl)
            return;

        while (hovered != null && hovered is not CommandPlate)
        {
            hovered = hovered.Parent;
        }

        if (hovered is not CommandPlate { Second: { } second })
            return;

        args.Handle();
        second();
    }

    private bool Press(Keyboard.Key key, bool repeat, bool ctrl, bool shift)
    {
        if (key is >= Keyboard.Key.Num1 and <= Keyboard.Key.Num9)
        {
            if (!repeat)
                CallSquad(key - Keyboard.Key.Num0, ctrl);
            return true;
        }

        if (ctrl)
        {
            if (key != Keyboard.Key.A)
                return false;

            Pick(Seen());
            return true;
        }

        switch (key)
        {
            case Keyboard.Key.Escape when Mode != null:
                Mode = null;
                Revision++;
                return true;
            case Keyboard.Key.Escape when Picked.Count > 0:
                Pick(Array.Empty<NetEntity>());
                return true;
            case Keyboard.Key.Tab:
                NextKind(shift ? -1 : 1);
                return true;
            case Keyboard.Key.Space:
                if (!repeat)
                    Look();
                return true;
            case Keyboard.Key.H:
                if (!repeat)
                    ToggleHelp();
                return true;
        }

        foreach (var info in CommandTools.All)
        {
            if (info.Key != key)
                continue;

            if (!repeat)
                Arm(info.Tool);
            return true;
        }

        return false;
    }

    private void Release(CommandDrag drag, bool moved, bool shift)
    {
        var add = drag.Shift || shift;
        var hit = Under(Mouse);
        if (Mode == CommandTool.Versus)
        {
            var foes = (moved ? Boxed(drag.From, Mouse) : hit is { } foe ? new List<NetEntity> { foe } : new List<NetEntity>())
                .Where(uid => !Picked.Contains(uid)).ToList();
            if (foes.Count == 0 || Picked.Count == 0)
                return;

            Send(CommandOrder.Versus, against: foes);
            Mode = null;
            Revision++;
            return;
        }

        if (Mode != null)
        {
            Act(_eyes.PixelToMap(Mouse), hit, Mode, add);
            return;
        }

        if (moved)
        {
            Pick(Boxed(drag.From, Mouse), drag.Ctrl ? CommandPick.Cut : add ? CommandPick.Add : CommandPick.Set);
            return;
        }

        var twice = hit != null && _lastUnit == hit && _timing.RealTime - _lastClick < ClickTwice;
        _lastUnit = hit;
        _lastClick = _timing.RealTime;
        if (hit is not { } uid)
        {
            if (!drag.Ctrl && !add)
                Pick(Array.Empty<NetEntity>());
            return;
        }

        var unit = Units[uid];
        if (unit.Kind != CommandKind.Unit)
            Say(unit.Kind == CommandKind.Player ? "mobcommand-note-player" : "mobcommand-note-other");
        else if (twice)
            Pick(Seen().Where(other => drag.Ctrl ? other == uid || Kin(other, uid) : Units[other].Proto == unit.Proto), add ? CommandPick.Add : CommandPick.Set);
        else if (drag.Ctrl)
            Pick(new[] { uid }, Picked.Contains(uid) ? CommandPick.Cut : CommandPick.Add);
        else
            Pick(new[] { uid }, add ? CommandPick.Add : CommandPick.Set);
    }

    private void Order(CommandDrag drag, bool moved, bool shift)
    {
        if (Mode != null)
        {
            Mode = null;
            Revision++;
            return;
        }

        if (Picked.Count == 0)
            return;

        var queue = drag.Shift || shift;
        if (!moved || Vector2.Distance(drag.From, Mouse) <= Cell() * LineCells)
        {
            Act(_eyes.PixelToMap(Mouse), Under(Mouse), null, queue);
            return;
        }

        var start = _eyes.PixelToMap(drag.From);
        var end = _eyes.PixelToMap(Mouse);
        if (start.MapId != MapId.Nullspace && start.MapId == end.MapId)
            Send(CommandOrder.Go, place: start, end: end, queue: queue);
    }

    public NetEntity? Under(Vector2 at)
    {
        var cell = Cell();
        NetEntity? found = null;
        var nearest = 1f;
        foreach (var uid in Near)
        {
            if (!Where(uid, out var spot))
                continue;

            var share = Vector2.Distance(spot, at) / (cell * Bulk(uid) * 2f * Grab);
            if (share >= nearest)
                continue;

            nearest = share;
            found = uid;
        }

        return found;
    }

    public float Bulk(NetEntity uid)
    {
        if (!Units.TryGetValue(uid, out var unit))
            return 0.5f;

        if (_bulk.TryGetValue(unit.Proto, out var known))
            return known;

        if (!TryGetEntity(uid, out var mob) || !TryComp<SpriteComponent>(mob, out var sprite))
            return 0.5f;

        var bounds = _sprites.GetLocalBounds((mob.Value, sprite));
        var bulk = Math.Clamp(MathF.Max(bounds.Width, bounds.Height) / 2f, 0.5f, GrabLimit);
        _bulk[unit.Proto] = bulk;
        return bulk;
    }

    public List<NetEntity> Boxed(Vector2 from, Vector2 to)
    {
        var slack = Cell() * 0.3f;
        var low = Vector2.Min(from, to) - new Vector2(slack, slack);
        var high = Vector2.Max(from, to) + new Vector2(slack, slack);
        var boxed = new List<NetEntity>();
        foreach (var uid in Near)
        {
            if (Units[uid].Kind == CommandKind.Unit && Where(uid, out var at) && at.X >= low.X && at.Y >= low.Y && at.X <= high.X && at.Y <= high.Y)
                boxed.Add(uid);
        }

        return boxed;
    }

    private List<NetEntity> Seen()
    {
        if (_layer == null)
            return new List<NetEntity>();

        Vector2 corner = _layer.GlobalPixelPosition;
        Vector2 size = _layer.PixelSize;
        return Boxed(corner, corner + size);
    }
}

public readonly record struct CommandDrag(bool Left, Vector2 From, bool Ctrl, bool Shift);
