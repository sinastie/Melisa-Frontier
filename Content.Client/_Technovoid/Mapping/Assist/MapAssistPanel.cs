using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Content.Shared._Technovoid.Mapping.Assist;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Mapping.Assist;

public sealed class MapAssistPanel : PanelContainer
{
    private const float PanelWidth = 324;
    private const float ScrollMinimum = 120;
    private const float ScrollReserve = 190;
    private const float TextWidth = 262;
    private const float StepWidth = 226;

    private readonly MapAssistSystem _assist;
    private readonly IPrototypeManager _prototypes;
    private readonly BoxContainer _tabs = new() { Orientation = BoxContainer.LayoutOrientation.Horizontal, HorizontalExpand = true };
    private readonly BoxContainer _steps = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true };
    private readonly BoxContainer _foot = new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = 6,
        Margin = new Thickness(12, 8, 12, 10),
    };
    private readonly BoxContainer _body = new() { Orientation = BoxContainer.LayoutOrientation.Vertical };
    private readonly ScrollContainer _scroll = new() { HScrollEnabled = false, ReturnMeasure = true };
    private readonly Label _foldMark = new() { StyleClasses = { LobbyHudStyles.TabTitle }, HorizontalAlignment = HAlignment.Center };
    private Vector2? _grab;

    public MapAssistPanel(MapAssistSystem assist, IPrototypeManager prototypes)
    {
        _assist = assist;
        _prototypes = prototypes;
        MouseFilter = MouseFilterMode.Stop;
        MinSize = new Vector2(PanelWidth, StyleBoxHud.WindowHeader);
        MaxWidth = PanelWidth;
        PanelOverride = StyleBoxHud.Window(padding: 0);

        var fold = new ContainerButton
        {
            MinWidth = 30,
            Margin = new Thickness(0, 0, 8, 0),
            StyleBoxOverride = new StyleBoxEmpty(),
            ToolTip = Loc.GetString("map-assist-fold"),
        };
        fold.AddChild(_foldMark);
        fold.OnPressed += _ => Fold(_body.Visible);

        var head = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SetHeight = StyleBoxHud.WindowHeader,
            Margin = new Thickness(6, 0, 0, 0),
        };
        head.AddChild(_tabs);
        head.AddChild(fold);

        _scroll.AddChild(_steps);
        _body.AddChild(_scroll);
        _body.AddChild(new PanelContainer { SetHeight = 1, PanelOverride = new StyleBoxFlat(HudPalette.LineDim) });
        _body.AddChild(_foot);

        var column = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        column.AddChild(head);
        column.AddChild(_body);
        AddChild(column);
        Fold(false);
    }

    public void Rebuild(MapAssistReportEvent report)
    {
        _tabs.RemoveAllChildren();
        _tabs.AddChild(BuildTab("map-assist-tab-power", report.Power, false));
        _tabs.AddChild(BuildTab("map-assist-tab-atmos", report.Atmos, true));

        _steps.RemoveAllChildren();
        _foot.RemoveAllChildren();
        if (report.TooBig || report.Grid == null)
        {
            var notice = BuildText(report.TooBig
                ? Loc.GetString("map-assist-too-big")
                : Loc.GetString("map-assist-no-grid"), HudPalette.TextDim);
            notice.Margin = new Thickness(12, 10);
            _steps.AddChild(notice);
            return;
        }

        foreach (var step in _assist.Steps())
        {
            _steps.AddChild(BuildStep(step));
            foreach (var issue in step.Issues)
            {
                _steps.AddChild(BuildIssue(report, issue));
                if (issue == _assist.Selected)
                    BuildActions(issue);
            }

            _steps.AddChild(new PanelContainer { SetHeight = 1, PanelOverride = new StyleBoxFlat(HudPalette.PanelHover) });
        }

        BuildFoot(report);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (Parent == null)
            return;

        var limit = MathF.Max(ScrollMinimum, Parent.Height - ScrollReserve);
        if (!MathHelper.CloseTo(_scroll.MaxHeight, limit))
            _scroll.MaxHeight = limit;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick || args.RelativePosition.Y > StyleBoxHud.WindowHeader)
            return;

        _grab = args.PointerLocation.Position / UIScale - Position;
        args.Handle();
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function == EngineKeyFunctions.UIClick)
            _grab = null;
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        if (_grab is { } grab && Parent != null)
            LayoutContainer.SetPosition(this, Vector2.Clamp(args.GlobalPosition, Vector2.Zero, Parent.Size) - grab);
    }

    private void Fold(bool folded)
    {
        _body.Visible = !folded;
        _foldMark.Text = folded ? "+" : "_";
    }

    private Control BuildTab(string title, MapAssistStep[] steps, bool atmos)
    {
        var active = _assist.Atmos == atmos;
        var tab = new ContainerButton
        {
            StyleBoxOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.Transparent,
                BorderColor = active ? HudPalette.Fg : Color.Transparent,
                BorderThickness = new Thickness(0, 0, 0, 2),
                ContentMarginLeftOverride = 10,
                ContentMarginRightOverride = 10,
            },
        };
        tab.OnPressed += _ => _assist.SwitchTab(atmos);

        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 7,
            VerticalAlignment = VAlignment.Center,
        };
        row.AddChild(new Label
        {
            Text = Loc.GetString(title),
            StyleClasses = { LobbyHudStyles.TabTitle },
            FontColorOverride = active ? HudPalette.Cream : HudPalette.TextDim,
        });

        var bad = steps.Sum(step => step.Issues.Count(issue => issue.Bad));
        var total = steps.Sum(step => step.Issues.Count);
        var color = bad > 0 ? HudPalette.Bad : total > 0 ? HudPalette.Caution : HudPalette.Good;
        if (steps.Length > 0)
            row.AddChild(BuildBadge(total > 0 ? total.ToString() : Loc.GetString("map-assist-ok"), color, false));

        tab.AddChild(row);
        return tab;
    }

    private static Control BuildBadge(string text, Color color, bool filled)
    {
        var badge = new PanelContainer
        {
            MinWidth = 20,
            VerticalAlignment = VAlignment.Center,
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = filled ? color : StyleBoxLamp.Mix(color, HudPalette.Background, 0.2f),
                ContentMarginLeftOverride = 5,
                ContentMarginRightOverride = 5,
            },
        };
        badge.AddChild(new Label
        {
            Text = text,
            HorizontalAlignment = HAlignment.Center,
            StyleClasses = { LobbyHudStyles.Mono },
            FontColorOverride = filled ? HudPalette.Void : color,
        });
        return badge;
    }

    private Control BuildStep(MapAssistStep step)
    {
        var color = step.Issues.Any(issue => issue.Bad) ? HudPalette.Bad
            : step.Issues.Count > 0 ? HudPalette.Caution
            : step.Total > 0 && step.Done >= step.Total ? HudPalette.Good
            : HudPalette.Offline;
        var header = new ContainerButton
        {
            Disabled = step.Issues.Count == 0,
            StyleBoxOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.Transparent,
                ContentMarginLeftOverride = 12,
                ContentMarginRightOverride = 12,
                ContentMarginTopOverride = 7,
                ContentMarginBottomOverride = 7,
            },
        };
        if (step.Issues.Count > 0)
            header.OnPressed += _ => _assist.Select(step.Issues[0]);

        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 9 };
        row.AddChild(new HudSquare { ColorOverride = color });
        var title = BuildText(MapAssistText.Step(step.Kind), color == HudPalette.Good ? HudPalette.TextDim : HudPalette.Cream);
        title.HorizontalExpand = true;
        title.MaxWidth = StepWidth;
        row.AddChild(title);
        row.AddChild(new Label
        {
            Text = $"{step.Done}/{step.Total}",
            StyleClasses = { LobbyHudStyles.MonoDim },
        });
        header.AddChild(row);
        return header;
    }

    private Control BuildIssue(MapAssistReportEvent report, MapAssistIssue issue)
    {
        var color = issue.Bad ? HudPalette.Bad : HudPalette.Caution;
        var selected = issue == _assist.Selected;
        var normal = BuildRowBox(selected ? HudPalette.FgFaint : HudPalette.Background, selected ? HudPalette.Fg : HudPalette.LineDim);
        var hover = BuildRowBox(selected ? HudPalette.FgFaint : HudPalette.PanelHover, selected ? HudPalette.Fg : HudPalette.FgDim);
        var button = new ContainerButton { StyleBoxOverride = normal, Margin = new Thickness(8, 0, 8, 4) };
        button.OnMouseEntered += _ => button.StyleBoxOverride = hover;
        button.OnMouseExited += _ => button.StyleBoxOverride = normal;
        button.OnPressed += _ => _assist.Select(issue);

        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 8 };
        var badge = BuildBadge(issue.Number.ToString(), color, true);
        badge.VerticalAlignment = VAlignment.Top;
        row.AddChild(badge);

        var text = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true };
        text.AddChild(BuildText(MapAssistText.Title(report, issue), HudPalette.Cream));
        text.AddChild(BuildText(MapAssistText.Fix(issue), HudPalette.TextDim));
        row.AddChild(text);
        button.AddChild(row);
        return button;
    }

    private static StyleBoxFlat BuildRowBox(Color background, Color border)
    {
        return new StyleBoxFlat
        {
            BackgroundColor = background,
            BorderColor = border,
            BorderThickness = new Thickness(1),
            ContentMarginLeftOverride = 8,
            ContentMarginRightOverride = 8,
            ContentMarginTopOverride = 6,
            ContentMarginBottomOverride = 7,
        };
    }

    private void BuildActions(MapAssistIssue issue)
    {
        var row = new WrapContainer
        {
            SeparationOverride = 6,
            CrossSeparationOverride = 6,
            Margin = new Thickness(8, 0, 8, 8),
        };
        if (issue.Problem == MapAssistProblem.AlarmUnlinked)
        {
            if (issue.Count == 0)
                return;

            var link = new Button { Text = Loc.GetString("map-assist-link"), StyleClasses = { LobbyHudStyles.Button } };
            link.OnPressed += _ => _assist.Link(issue);
            row.AddChild(link);
        }

        foreach (var tool in MapAssistText.Tools(issue.Problem))
        {
            if (!_prototypes.TryIndex(tool, out var prototype))
                continue;

            var take = new Button
            {
                Text = Loc.GetString("map-assist-take", ("item", prototype.Name)),
                StyleClasses = { LobbyHudStyles.Button },
            };
            take.OnPressed += _ => _assist.Take(tool);
            row.AddChild(take);
        }

        _steps.AddChild(row);
    }

    private void BuildFoot(MapAssistReportEvent report)
    {
        if (_assist.Atmos)
        {
            var hull = report.Atmos.FirstOrDefault(step => step.Kind == MapAssistStepKind.Hull);
            _foot.AddChild(BuildTotal(
                Loc.GetString("map-assist-sealed"),
                Loc.GetString("map-assist-sealed-value", ("done", hull?.Done ?? 0), ("total", hull?.Total ?? 0))));
        }
        else
        {
            var share = report.Supply > 0 ? report.Load / report.Supply : 1;
            var color = report.Supply <= 0 || share > 1 ? HudPalette.Bad : share > 0.8f ? HudPalette.Caution : HudPalette.Good;
            _foot.AddChild(BuildTotal(
                Loc.GetString("map-assist-load"),
                Loc.GetString("map-assist-load-value", ("load", Kilowatts(report.Load)), ("supply", Kilowatts(report.Supply)))));
            _foot.AddChild(new ProgressBar
            {
                SetHeight = 6,
                MaxValue = 1,
                Value = MathF.Min(1, share),
                BackgroundStyleBoxOverride = new StyleBoxFlat(HudPalette.PanelHover),
                ForegroundStyleBoxOverride = new StyleBoxFlat(color),
            });
        }

        var toggles = new WrapContainer { SeparationOverride = 14, CrossSeparationOverride = 4 };
        toggles.AddChild(BuildToggle(Loc.GetString("map-assist-show-nets"), _assist.ShowNets, value => _assist.ShowNets = value));
        toggles.AddChild(BuildToggle(_assist.Atmos
            ? Loc.GetString("map-assist-show-rooms")
            : Loc.GetString("map-assist-show-zone"), _assist.ShowZones, value => _assist.ShowZones = value));
        toggles.AddChild(BuildToggle(Loc.GetString("map-assist-show-dim"), _assist.ShowDim, value => _assist.ShowDim = value));
        _foot.AddChild(toggles);
    }

    private static Control BuildTotal(string title, string value)
    {
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
        row.AddChild(new Label
        {
            Text = title,
            HorizontalExpand = true,
            StyleClasses = { LobbyHudStyles.Body },
            FontColorOverride = HudPalette.TextDim,
        });
        row.AddChild(new Label { Text = value, StyleClasses = { LobbyHudStyles.TabTitle } });
        return row;
    }

    private static Control BuildToggle(string title, bool value, Action<bool> changed)
    {
        var box = new CheckBox { Text = title, Pressed = value };
        box.Label.StyleClasses.Add(LobbyHudStyles.Body);
        box.OnToggled += args => changed(args.Pressed);
        return box;
    }

    private static RichTextLabel BuildText(string text, Color color)
    {
        var label = new RichTextLabel { MaxWidth = TextWidth, StyleClasses = { LobbyHudStyles.Body } };
        label.SetMessage(text, color);
        return label;
    }

    private static string Kilowatts(float watts)
    {
        return (watts / 1000f).ToString("0.##", CultureInfo.InvariantCulture);
    }
}
