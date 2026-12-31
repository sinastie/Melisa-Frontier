using System.Globalization;
using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client._Technovoid.Tattoo.Studio;
using Content.Client.Stylesheets;
using Content.Shared._Technovoid.HoverDome;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.HoverDome;

public sealed class HoverDomeWindow : BaseWindow
{
    private const float PanelWidth = 330;
    private static readonly TimeSpan SendGap = TimeSpan.FromSeconds(0.1);
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(0.6);
    private static readonly HoverDomeSettings[] Modes =
    [
        new() { Speed = 3f, Boost = 1.4f, Softness = 0.1f, Dash = 3f },
        new() { Speed = 5f, Boost = 1.8f, Softness = 0.3f, Dash = 5f },
        new() { Speed = 8f, Boost = 2.2f, Softness = 0.45f, Dash = 7f },
    ];

    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private readonly Label _outside = HudParts.Say(string.Empty, color: HudPalette.TextDim);
    private readonly HudSegment _modes;
    private readonly HoverDomeDial _speed;
    private readonly HoverDomeDial _boost;
    private readonly HoverDomeDial _softness;
    private readonly HoverDomeDial _dash;
    private readonly HoverDomeDial _density;
    private readonly HoverDomeDial _reach;
    private readonly HudSwitch _gloss;
    private readonly HudSwitch _lamp;
    private readonly TattooSwatch[] _tints = new TattooSwatch[HoverDomeLimits.Tints.Length];

    private HoverDomeSettings _now;
    private HoverDomeSettings _known;
    private TimeSpan _touched;
    private TimeSpan _nextSend;
    private bool _unsent;

    public event Action<HoverDomeSettings>? OnChanged;
    public event Action? OnMap;
    public event Action? OnFold;

    public HoverDomeWindow()
    {
        MouseFilter = MouseFilterMode.Stop;
        SetWidth = PanelWidth;
        MinSize = new Vector2(PanelWidth, 200);

        _modes = new HudSegment(
            [Loc.GetString("hover-dome-mode-quiet"), Loc.GetString("hover-dome-mode-usual"), Loc.GetString("hover-dome-mode-fast")],
            index => Touch(_now with
            {
                Speed = Modes[index].Speed,
                Boost = Modes[index].Boost,
                Softness = Modes[index].Softness,
                Dash = Modes[index].Dash,
            }));
        _speed = Dial("speed", HoverDomeLimits.MinSpeed, HoverDomeLimits.MaxSpeed, 0.5f, "speed", 1f, value => _now with { Speed = value });
        _boost = Dial("boost", HoverDomeLimits.MinBoost, HoverDomeLimits.MaxBoost, 0.1f, "times", 1f, value => _now with { Boost = value });
        _softness = Dial("softness", 0f, 1f, 0.05f, "percent", 100f, value => _now with { Softness = value });
        _dash = Dial("dash", HoverDomeLimits.MinDash, HoverDomeLimits.MaxDash, 1f, "metres", 1f, value => _now with { Dash = value });
        _density = Dial("density", HoverDomeLimits.MinDensity, 1f, 0.05f, "percent", 100f, value => _now with { Density = value });
        _reach = Dial("reach", HoverDomeLimits.MinReach, HoverDomeLimits.MaxReach, 1f, "metres", 1f, value => _now with { Reach = value });
        _gloss = new HudSwitch(Loc.GetString("hover-dome-gloss"), on => Touch(_now with { Gloss = on }));
        _lamp = new HudSwitch(Loc.GetString("hover-dome-lamp"), on => Touch(_now with { Light = on }));

        var body = HudParts.Column();
        body.Margin = new Thickness(16, 10, 16, 14);
        body.AddChild(BuildAir());
        body.AddChild(Caption("hover-dome-drive"));
        body.AddChild(_modes);
        body.AddChild(_speed);
        body.AddChild(_boost);
        body.AddChild(_softness);
        body.AddChild(_dash);
        body.AddChild(Caption("hover-dome-glass"));
        body.AddChild(BuildTints());
        body.AddChild(_density);
        body.AddChild(_gloss);
        body.AddChild(Caption("hover-dome-light"));
        body.AddChild(_lamp);
        body.AddChild(_reach);
        var scroll = HudParts.Scroll(body, true);
        scroll.VerticalExpand = true;

        var head = HudParts.Row();
        head.Margin = new Thickness(8, 0);
        head.AddChild(new HudHeader { Title = Loc.GetString("hover-dome-title") });
        head.AddChild(HudParts.Glyph(HudIconKind.Close, Loc.GetString("hover-dome-close"), Close));

        var column = HudParts.Column();
        column.AddChild(head);
        column.AddChild(scroll);
        column.AddChild(HudParts.Line());
        column.AddChild(BuildFoot());
        var panel = new PanelContainer { StyleClasses = { LobbyHudStyles.Window }, HorizontalExpand = true, VerticalExpand = true };
        panel.AddChild(column);
        AddChild(panel);
    }

    public void Load(HoverDomeComponent dome)
    {
        _outside.Text = Loc.GetString(dome.Vacuum ? "hover-dome-air-vacuum" : "hover-dome-air-outside");
        _known = new HoverDomeSettings(
            dome.Speed,
            dome.Boost,
            dome.Softness,
            dome.Dash,
            dome.Tint,
            dome.Density,
            dome.Gloss,
            dome.Light,
            dome.Reach);
        Catch();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Catch();
        if (!_unsent || _timing.RealTime < _nextSend)
            return;

        _unsent = false;
        _nextSend = _timing.RealTime + SendGap;
        OnChanged?.Invoke(_now);
    }

    protected override DragMode GetDragModeFor(Vector2 relativeMousePos)
    {
        return relativeMousePos.Y < StyleBoxHud.WindowHeader ? DragMode.Move : DragMode.None;
    }

    private void Catch()
    {
        if (_unsent || _now == _known || _timing.RealTime < _touched)
            return;

        _now = _known;
        Refresh();
    }

    private void Touch(HoverDomeSettings next)
    {
        _now = next;
        _unsent = true;
        _touched = _timing.RealTime + Settle;
        Refresh();
    }

    private void Refresh()
    {
        _speed.Set(_now.Speed);
        _boost.Set(_now.Boost);
        _softness.Set(_now.Softness);
        _dash.Set(_now.Dash);
        _density.Set(_now.Density);
        _reach.Set(_now.Reach);
        _gloss.Set(_now.Gloss);
        _lamp.Set(_now.Light);
        for (var i = 0; i < _tints.Length; i++)
            _tints[i].On = i == _now.Tint;

        _modes.Pick(Array.FindIndex(Modes, mode => MathHelper.CloseTo(mode.Speed, _now.Speed, 0.01f)
            && MathHelper.CloseTo(mode.Boost, _now.Boost, 0.01f)
            && MathHelper.CloseTo(mode.Softness, _now.Softness, 0.01f)
            && MathHelper.CloseTo(mode.Dash, _now.Dash, 0.01f)));
    }

    private HoverDomeDial Dial(
        string name,
        float least,
        float most,
        float step,
        string unit,
        float scale,
        Func<float, HoverDomeSettings> change)
    {
        return new HoverDomeDial(
            Loc.GetString($"hover-dome-{name}"),
            least,
            most,
            step,
            value => Loc.GetString(
                $"hover-dome-unit-{unit}",
                ("value", MathF.Round(value * scale, 1).ToString("0.#", CultureInfo.InvariantCulture))),
            value => Touch(change(value)));
    }

    private static Label Caption(string key)
    {
        var label = HudParts.Say(Loc.GetString(key), LobbyHudStyles.BodyBold, HudPalette.TextDim);
        label.Margin = new Thickness(0, 14, 0, 6);
        return label;
    }

    private Control BuildAir()
    {
        var name = HudParts.Say(Loc.GetString("hover-dome-air"), LobbyHudStyles.BodyBold, HudPalette.Cream);
        var state = HudParts.Say(Loc.GetString("hover-dome-air-state"), color: HudPalette.TextDim);
        name.HorizontalExpand = true;
        state.HorizontalExpand = true;
        var upper = HudParts.Row();
        upper.AddChild(name);
        upper.AddChild(HudParts.Say(Loc.GetString("hover-dome-air-endless"), color: HudPalette.Fg));
        var lower = HudParts.Row();
        lower.AddChild(state);
        lower.AddChild(_outside);
        var column = HudParts.Column(2);
        column.Margin = new Thickness(12, 9);
        column.AddChild(upper);
        column.AddChild(lower);
        var panel = new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = HudPalette.Void,
                BorderColor = HudPalette.LineDim,
                BorderThickness = new Thickness(1),
            },
        };
        panel.AddChild(column);
        return panel;
    }

    private Control BuildTints()
    {
        var row = HudParts.Row(6);
        row.Margin = new Thickness(0, 0, 0, 7);
        for (var i = 0; i < _tints.Length; i++)
        {
            var index = i;
            var swatch = new TattooSwatch(HoverDomeLimits.Tints[i], Loc.GetString("hover-dome-tint", ("number", i + 1)))
            {
                SetSize = new Vector2(34, 26),
            };
            swatch.OnPressed += _ => Touch(_now with { Tint = index });
            _tints[i] = swatch;
            row.AddChild(swatch);
        }

        return row;
    }

    private Control BuildFoot()
    {
        var map = HudParts.Press(Loc.GetString("hover-dome-map"), LobbyHudStyles.Primary, () => OnMap?.Invoke());
        var fold = HudParts.Press(Loc.GetString("hover-dome-fold"), LobbyHudStyles.Button, () => OnFold?.Invoke());
        map.HorizontalExpand = true;
        fold.HorizontalExpand = true;
        var row = HudParts.Row();
        row.Margin = new Thickness(14, 11, 14, 13);
        row.AddChild(map);
        row.AddChild(fold);
        return row;
    }
}
