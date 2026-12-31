using Content.Client._Technovoid.Tattoo.Canvas;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Content.Shared._Technovoid.Tattoo;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Technovoid.Tattoo.Studio;

public sealed class TattooTools : BoxContainer
{
    private const int LeastDensity = 20;
    private const int DensityStep = 5;
    private const int Gap = 4;

    private static readonly (TattooTool Tool, HudIconKind Icon, LocId Hint)[] Kinds =
    {
        (TattooTool.Hand, HudIconKind.Move, "tattoo-tool-hand"),
        (TattooTool.Brush, HudIconKind.Brush, "tattoo-tool-brush"),
        (TattooTool.Eraser, HudIconKind.Eraser, "tattoo-tool-eraser"),
        (TattooTool.Fill, HudIconKind.Fill, "tattoo-tool-fill"),
        (TattooTool.Picker, HudIconKind.Picker, "tattoo-tool-picker"),
    };

    private readonly TattooCanvas _canvas;
    private readonly List<(TattooTool Tool, TattooButton Button)> _tools = new();
    private readonly List<(TattooPart Part, TattooButton Button)> _parts = new();
    private readonly TattooButton _coarse;
    private readonly TattooButton _fine;
    private readonly TattooSlider _thickness;
    private readonly TattooSlider _density;

    public event Action? OnTouched;
    public event Action<TattooPart>? OnPart;

    public TattooTools(TattooCanvas canvas, TattooStudioPrototype studio)
    {
        _canvas = canvas;
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 10;

        var tools = Row();
        foreach (var (tool, icon, hint) in Kinds)
        {
            var button = new TattooButton(icon, Loc.GetString(hint)) { HorizontalExpand = true, MinHeight = 30 };
            button.OnPressed += _ => Touch(() => canvas.Choose(tool));
            _tools.Add((tool, button));
            tools.AddChild(button);
        }
        AddChild(tools);

        var mesh = Row();
        _coarse = new TattooButton(Loc.GetString("tattoo-mesh-coarse"), Loc.GetString("tattoo-mesh-coarse-hint")) { HorizontalExpand = true };
        _coarse.OnPressed += _ => Touch(() => canvas.Cell = TattooCanvas.Coarse);
        _fine = new TattooButton(Loc.GetString("tattoo-mesh-fine"), Loc.GetString("tattoo-mesh-fine-hint")) { HorizontalExpand = true };
        _fine.OnPressed += _ => Touch(() => canvas.Cell = TattooCanvas.Fine);
        mesh.AddChild(_coarse);
        mesh.AddChild(_fine);
        AddChild(new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            SeparationOverride = Gap,
            Children = { new Label { Text = Loc.GetString("tattoo-mesh"), StyleClasses = { LobbyHudStyles.Body } }, mesh },
        });

        _thickness = new TattooSlider(Loc.GetString("tattoo-thickness"), 1f, TattooCanvas.Thickest, 1f, value => $"{value:0}");
        _thickness.Moved += value => canvas.Thickness = (int) MathF.Round(value);
        AddChild(_thickness);
        _density = new TattooSlider(Loc.GetString("tattoo-density"), LeastDensity, 100f, DensityStep, value => $"{value:0}%");
        _density.Moved += value => canvas.Density = value / 100f;
        AddChild(_density);

        AddChild(Check("tattoo-mirror", canvas.Mirror, on => canvas.Mirror = on));
        AddChild(Check("tattoo-wrap", canvas.Wrap, on => canvas.Wrap = on));

        BoxContainer? pair = null;
        var parts = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = Gap };
        foreach (var part in studio.Parts)
        {
            var button = new TattooButton(Loc.GetString(part.Name), left: true) { HorizontalExpand = true };
            button.OnPressed += _ => Touch(() => OnPart?.Invoke(part));
            _parts.Add((part, button));
            if (part.Wide)
            {
                pair = null;
                parts.AddChild(button);
                continue;
            }
            if (pair is not { ChildCount: 1 })
            {
                pair = Row();
                parts.AddChild(pair);
            }
            pair.AddChild(button);
        }
        AddChild(parts);
        Refresh();
    }

    public static BoxContainer Row() => new() { Orientation = LayoutOrientation.Horizontal, SeparationOverride = Gap, HorizontalExpand = true };

    public void Refresh()
    {
        foreach (var (tool, button) in _tools)
            button.On = _canvas.Stamp == null && _canvas.Tool == tool;
        foreach (var (part, button) in _parts)
            button.On = _canvas.Part == part;
        _coarse.On = _canvas.Cell == TattooCanvas.Coarse;
        _fine.On = _canvas.Cell == TattooCanvas.Fine;
        _thickness.Set(_canvas.Thickness);
        _density.Set(_canvas.Density * 100f);
    }

    private void Touch(Action change)
    {
        change();
        OnTouched?.Invoke();
    }

    private CheckBox Check(string name, bool on, Action<bool> change)
    {
        var box = new CheckBox { Text = Loc.GetString(name), Pressed = on, ToolTip = Loc.GetString($"{name}-hint"), MuteSounds = true };
        box.Label.StyleClasses.Add(LobbyHudStyles.Body);
        box.OnToggled += args => Touch(() => change(args.Pressed));
        return box;
    }
}
