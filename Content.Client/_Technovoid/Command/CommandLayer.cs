using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Alerts.Widgets;
using Content.Client.UserInterface.Systems.MenuBar.Widgets;
using Content.Shared._Technovoid.Command;
using Content.Shared.IdentityManagement;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Command;

public sealed partial class CommandLayer : Control
{
    [Dependency] private IResourceCache _res = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;

    public const int LeastScale = 80;
    public const int MostScale = 130;
    private const float Gap = 12f;
    private const float DockWidth = 1200f;
    private const float HelpWidth = 1100f;
    private const float LeastFactor = 0.5f;
    private const int FitTries = 6;

    private readonly TechnovoidCommandViewSystem _view;
    private readonly IEntityManager _ents;
    private readonly List<UIBox2> _blocks = new();
    private CommandLook? _look;
    private CommandDock? _dock;
    private CommandHelp? _help;
    private PanelContainer? _banner;
    private CommandText? _ask;
    private CommandText? _askHint;
    private PanelContainer? _tip;
    private CommandText? _tipName;
    private CommandText? _tipState;
    private (Vector2 Size, float Scale, int Wish, bool Open) _built;
    private float _factor = 1f;
    private int _seen = -1;

    public CommandLayer(TechnovoidCommandViewSystem view, IEntityManager ents)
    {
        IoCManager.InjectDependencies(this);
        _view = view;
        _ents = ents;
        MouseFilter = MouseFilterMode.Stop;
        RectClipContent = true;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (Size.X < 1f || Size.Y < 1f)
            return;

        _view.HelpOpen ??= Size.X >= HelpWidth;
        var wish = Math.Clamp(_cfg.GetCVar(CommandCVars.PanelScale), LeastScale, MostScale);
        var wanted = (Size, UIScale, wish, _view.HelpOpen == true);
        if (_built != wanted)
        {
            _built = wanted;
            Build(wish / 100f);
        }

        if (_seen != _view.Revision)
        {
            _seen = _view.Revision;
            Refresh();
        }

        Point();
        if (Blocked())
            InvalidateArrange();
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);
        _view.Zoom(args.Delta.Y);
        args.Handle();
    }

    private void Build(float factor)
    {
        var wide = Fit(factor, false);
        if (wide < LeastScale / 100f && Fit(factor, true) <= wide)
            Fit(factor, false);

        _seen = -1;
    }

    private float Fit(float factor, bool stacked)
    {
        var room = 1f;
        for (var tries = 0; tries < FitTries; tries++)
        {
            RemoveAllChildren();
            _factor = factor;
            _look = new CommandLook(_res, factor);
            _dock = new CommandDock(_view, _ents, _look, stacked);
            _help = new CommandHelp(_view, _cfg, _look);
            (_tip, _tipName, _tipState) = Plaque(_look, HudPalette.Border, _look.Strong, CommandFit.Full);
            (_banner, _ask, _askHint) = Plaque(_look, HudPalette.Fg, _look.Body, CommandFit.Wrap);
            AddChild(_tip);
            AddChild(_help);
            AddChild(_banner);
            AddChild(_dock);
            _dock.Even();
            _help.Even();
            _dock.Measure(Vector2Helpers.Infinity);
            _help.Measure(Vector2Helpers.Infinity);
            _ask.Words = Loc.GetString("mobcommand-note-player");
            _banner.Visible = true;
            _banner.Measure(new Vector2(Size.X - Gap * 2f, float.PositiveInfinity));
            room = MathF.Min((Size.X - Gap * 2f) / _dock.DesiredSize.X,
                (Size.Y - Gap * 4f) / (_dock.DesiredSize.Y + _help.DesiredSize.Y + _banner.DesiredSize.Y));
            if (room >= 1f || factor <= LeastFactor)
                break;

            factor = MathF.Max(LeastFactor, factor * room * 0.99f);
        }

        return _factor * MathF.Min(room, 1f);
    }

    private static (PanelContainer Panel, CommandText Main, CommandText Hint) Plaque(CommandLook look, Color border, Font font, CommandFit fit)
    {
        var main = new CommandText(font, fit, ink: HudPalette.Cream);
        var hint = new CommandText(look.Body, fit, ink: HudPalette.TextDim);
        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = (int) look.Px(10),
            Margin = new Thickness(look.Px(12), look.Px(7)),
            Children = { main, hint },
        };
        var panel = new PanelContainer
        {
            PanelOverride = CommandDock.Panel(border),
            Visible = false,
            Children = { row },
        };
        return (panel, main, hint);
    }

    private void Refresh()
    {
        if (_dock == null || _banner == null || _ask == null || _askHint == null)
            return;

        _dock.Refresh();
        DefaultCursorShape = _view.Mode == null ? CursorShape.Arrow : CursorShape.Crosshair;

        if (_view.Mode is { } mode)
        {
            var id = mode.ToString().ToLowerInvariant();
            _ask.Words = Loc.GetString($"mobcommand-ask-{id}");
            _askHint.Words = Loc.GetString($"mobcommand-ask-{id}-hint");
            _askHint.Visible = true;
        }
        else
        {
            _ask.Words = _view.Note() ?? string.Empty;
            _askHint.Visible = false;
        }

        _banner.Visible = _view.Mode != null || _view.Note() != null;
    }

    private void Point()
    {
        _over = _view.Hovered && !_view.Dragging ? _view.Under(_view.Mouse) : null;
        if (_tip == null || _tipName == null || _tipState == null)
            return;

        if (_over is not { } uid || !_view.Units.TryGetValue(uid, out var unit) || !_ents.TryGetEntity(uid, out var mob))
        {
            _tip.Visible = false;
            return;
        }

        _tipName.Words = Identity.Name(mob.Value, _ents);
        _tipState.Words = unit.Kind switch
        {
            CommandKind.Player => Loc.GetString("mobcommand-do-player"),
            CommandKind.Other => Loc.GetString("mobcommand-do-other"),
            _ => CommandDock.Doing(_view, unit),
        };
        _tip.Visible = true;
    }

    private bool Blocked()
    {
        var blocks = new List<UIBox2>();
        if (UserInterfaceManager.ActiveScreen is { } screen)
        {
            Block(blocks, (screen as InGameScreen)?.ChatBox);
            Block(blocks, screen.GetWidget<AlertsUI>());
            Block(blocks, screen.GetWidget<GameTopMenuBar>());
        }

        var same = blocks.Count == _blocks.Count;
        for (var i = 0; same && i < blocks.Count; i++)
        {
            same = blocks[i] == _blocks[i];
        }

        if (same)
            return false;

        _blocks.Clear();
        _blocks.AddRange(blocks);
        return true;
    }

    private void Block(List<UIBox2> blocks, Control? control)
    {
        if (control is not { VisibleInTree: true } || control.Size.X < 1f || control.Size.Y < 1f)
            return;

        var box = UIBox2.FromDimensions(control.GlobalPosition - GlobalPosition, control.Size);
        if (box.Right > 0f && box.Bottom > 0f && box.Left < Size.X && box.Top < Size.Y)
            blocks.Add(box);
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var room = Vector2.Max(availableSize - new Vector2(Gap, Gap) * 2f, Vector2.Zero);
        foreach (var child in Children)
        {
            child.Measure(room);
        }

        return Vector2.Zero;
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        if (_dock == null || _help == null || _banner == null || _tip == null)
            return finalSize;

        var width = MathF.Max(_dock.DesiredSize.X, MathF.Min(DockWidth * _factor, finalSize.X - Gap * 2f));
        var dock = UIBox2.FromDimensions(MathF.Floor((finalSize.X - width) / 2f), finalSize.Y - Gap - _dock.DesiredSize.Y, width, _dock.DesiredSize.Y);
        _dock.Arrange(dock);

        var help = UIBox2.FromDimensions(new Vector2(finalSize.X - Gap - _help.DesiredSize.X, Gap), _help.DesiredSize);
        for (var i = 0; i < _blocks.Count; i++)
        {
            foreach (var block in _blocks)
            {
                if (help.Intersects(block) && block.Left - Gap - help.Width >= Gap)
                    help = UIBox2.FromDimensions(block.Left - Gap - help.Width, Gap, help.Width, help.Height);
            }
        }

        _help.Arrange(help);

        var tip = UIBox2.FromDimensions(new Vector2(Gap, Gap), _tip.DesiredSize);
        foreach (var block in _blocks)
        {
            if (tip.Intersects(block) && block.Left < finalSize.X / 2f)
                tip = UIBox2.FromDimensions(Gap, block.Bottom + Gap, tip.Width, tip.Height);
        }

        if (tip.Intersects(help))
            tip = UIBox2.FromDimensions(Gap, MathF.Min(help.Bottom + Gap, dock.Top - Gap - tip.Height), tip.Width, tip.Height);

        _tip.Arrange(tip);

        var banner = UIBox2.FromDimensions(new Vector2(MathF.Floor((finalSize.X - _banner.DesiredSize.X) / 2f), Gap), _banner.DesiredSize);
        var busy = banner.Intersects(help) || banner.Intersects(tip);
        foreach (var block in _blocks)
        {
            busy |= banner.Intersects(block);
        }

        if (busy)
            banner = UIBox2.FromDimensions(banner.Left, dock.Top - Gap - banner.Height, banner.Width, banner.Height);

        if (banner.Intersects(tip))
            banner = UIBox2.FromDimensions(MathF.Min(tip.Right + Gap, finalSize.X - Gap - banner.Width), banner.Top, banner.Width, banner.Height);

        _banner.Arrange(banner);
        return finalSize;
    }
}
