using System.Linq;
using System.Numerics;
using Content.Client._Technovoid.Tattoo.Canvas;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Shared._Technovoid.Tattoo;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._Technovoid.Tattoo.Studio;

public sealed class TattooShelf : BoxContainer
{
    private const int InkColumns = 7;
    private const int TileColumns = 3;
    private const int Gap = 5;
    private const int PatternSide = 16;
    private const int HalfTurn = 180;

    private readonly TattooCanvas _canvas;
    private readonly List<OwnedTexture> _art = new();
    private readonly List<TattooSwatch> _inks = new();
    private readonly List<(TattooStampPrototype Stamp, TattooTile Tile)> _stamps = new();
    private readonly List<(TattooPatternPrototype Pattern, TattooTile Tile)> _patterns = new();
    private readonly TattooSwatch _own;
    private readonly TattooButton _stampTab;
    private readonly TattooButton _patternTab;
    private readonly GridContainer _stampList = Grid(TileColumns);
    private readonly GridContainer _patternList = Grid(TileColumns);
    private readonly PanelContainer _stampBox;
    private readonly PanelContainer _pickBox;
    private readonly TattooSlider _stampSize;
    private readonly TattooSlider _stampTurn;
    private readonly TattooSlider _pickSize;
    private readonly TattooSlider _pickTurn;
    private readonly Popup _popup = new();
    private readonly ColorSelectorSliders _mixer = new() { SelectorType = ColorSelectorSliders.ColorSelectorType.Hsv, IsAlphaVisible = false };
    private bool _quiet;

    public event Action<TattooNoise>? OnTouched;

    public bool Mixing => _popup.Visible;

    public TattooShelf(TattooCanvas canvas, TattooStudioPrototype studio, Color own)
    {
        _canvas = canvas;
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 10;

        var inks = Grid(InkColumns);
        foreach (var ink in studio.Inks)
            Swatch(ink);
        _own = Swatch(own);
        var mixer = new TattooSwatch(own, Loc.GetString("tattoo-ink-mix"), true);
        mixer.OnPressed += _ => Mix(mixer);
        inks.AddChild(mixer);
        AddChild(inks);

        _stampSize = Sizing(0.5f, 2.5f, 0.25f, value => canvas.StampSize = value);
        _stampTurn = Turning(TattooCanvas.Notch, value => canvas.StampTurn = value);
        _stampBox = Box(_stampSize, _stampTurn, Buttons(
            Act("tattoo-flip", () => canvas.StampFlip = !canvas.StampFlip, TattooNoise.Click),
            Act("tattoo-stamp-drop", () => canvas.Take(null), TattooNoise.Click)));
        _pickSize = Sizing(TattooCanvas.Smallest, TattooCanvas.Biggest, 0.05f, value => canvas.Tweak(piece => piece with { Size = value }));
        _pickTurn = Turning(5, value => canvas.Tweak(piece => piece with { Turn = value }));
        _pickBox = Box(_pickSize, _pickTurn, Buttons(
            Act("tattoo-flip", () => canvas.Tweak(piece => piece with { Flip = !piece.Flip, Turn = -piece.Turn }), TattooNoise.Click),
            Act("tattoo-copy", canvas.Clone, null)), Act("tattoo-kill", canvas.Kill, null));
        AddChild(_stampBox);
        AddChild(_pickBox);

        _stampTab = Tab("tattoo-stamps", true);
        _patternTab = Tab("tattoo-patterns", false);
        AddChild(Buttons(_stampTab, _patternTab));

        var proto = IoCManager.Resolve<IPrototypeManager>();
        foreach (var stamp in proto.EnumeratePrototypes<TattooStampPrototype>().OrderBy(stamp => stamp.Order).ThenBy(stamp => stamp.ID))
        {
            var tile = new TattooTile(Loc.GetString($"tattoo-stamp-{stamp.ID.ToLowerInvariant()}"), Art(stamp.Rows), Art(stamp.Small));
            tile.OnPressed += _ => Touch(() => canvas.Take(stamp), TattooNoise.Paper);
            _stamps.Add((stamp, tile));
            _stampList.AddChild(tile);
        }
        foreach (var pattern in proto.EnumeratePrototypes<TattooPatternPrototype>().OrderBy(pattern => pattern.Order).ThenBy(pattern => pattern.ID))
        {
            var art = Art(pattern.Rows, PatternSide);
            var tile = new TattooTile(Loc.GetString($"tattoo-pattern-{pattern.ID.ToLowerInvariant()}"), art, art);
            tile.OnPressed += _ => Touch(() => canvas.Pattern = pattern, TattooNoise.Click);
            _patterns.Add((pattern, tile));
            _patternList.AddChild(tile);
        }
        _canvas.Pattern ??= _patterns.FirstOrDefault().Pattern;
        AddChild(new ScrollContainer
        {
            HScrollEnabled = false,
            VerticalExpand = true,
            Children = { new BoxContainer { Orientation = LayoutOrientation.Vertical, Children = { _stampList, _patternList } } },
        });

        var panel = new PanelContainer { PanelOverride = StyleBoxHud.Frame(), MinWidth = 280 };
        panel.AddChild(_mixer);
        _popup.AddChild(panel);
        _mixer.OnColorChanged += color =>
        {
            if (_quiet)
                return;
            _own.Ink = color.WithAlpha(1f);
            Dip(_own.Ink);
        };
        Flip(true);
        Refresh();

        TattooSwatch Swatch(Color ink)
        {
            var swatch = new TattooSwatch(ink);
            swatch.OnPressed += _ => Touch(() => Dip(swatch.Ink), TattooNoise.Drop);
            _inks.Add(swatch);
            inks.AddChild(swatch);
            return swatch;
        }
    }

    public void Refresh()
    {
        foreach (var swatch in _inks)
            swatch.On = swatch.Ink == _canvas.Ink;
        foreach (var (stamp, tile) in _stamps)
        {
            tile.On = _canvas.Stamp == stamp;
            tile.Coarse = _canvas.Cell == TattooCanvas.Coarse;
        }
        foreach (var (pattern, tile) in _patterns)
            tile.On = _canvas.Pattern == pattern;
        _stampBox.Visible = _canvas.Stamp != null;
        _stampSize.Set(_canvas.StampSize);
        _stampTurn.Set(_canvas.StampTurn);
        _pickBox.Visible = _canvas.Stamp == null && _canvas.Pick != null;
        if (_canvas.Pick is not { } pick)
            return;
        _pickSize.Set(pick.Size);
        _pickTurn.Set(pick.Turn);
    }

    public void Take(Color ink)
    {
        if (_inks.All(swatch => swatch.Ink != ink))
            _own.Ink = ink;
        _canvas.Ink = ink;
    }

    private void Dip(Color ink)
    {
        _canvas.Ink = ink;
        if (_canvas.Pick is { } pick && pick.Ink != ink)
            _canvas.Tweak(piece => piece with { Ink = ink });
        Refresh();
    }

    private void Touch(Action change, TattooNoise? noise)
    {
        change();
        if (noise is { } known)
            OnTouched?.Invoke(known);
    }

    private void Flip(bool stamps)
    {
        _stampTab.On = _stampList.Visible = stamps;
        _patternTab.On = _patternList.Visible = !stamps;
    }

    private void Mix(TattooSwatch from)
    {
        if (_popup.Parent == null)
            UserInterfaceManager.ModalRoot.AddChild(_popup);
        _quiet = true;
        _mixer.Color = _own.Ink;
        _quiet = false;
        _popup.Open(UIBox2.FromDimensions(from.GlobalPosition + new Vector2(0f, from.Height + Gap), Vector2.Zero));
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _popup.Close();
        _popup.Orphan();
        foreach (var art in _art)
            art.Dispose();
        _art.Clear();
    }

    private Texture Art(List<string> rows, int? side = null)
    {
        var art = TattooPainter.Draw(IoCManager.Resolve<IClyde>(), rows, side ?? rows[0].Length, side ?? rows.Count);
        _art.Add(art);
        return art;
    }

    private static GridContainer Grid(int columns) => new() { Columns = columns, HSeparationOverride = Gap, VSeparationOverride = Gap };

    private static TattooSlider Sizing(float least, float most, float step, Action<float> change)
    {
        var slider = new TattooSlider(Loc.GetString("tattoo-size"), least, most, step, value => $"x{value:0.##}");
        slider.Moved += change;
        return slider;
    }

    private static TattooSlider Turning(int step, Action<int> change)
    {
        var slider = new TattooSlider(Loc.GetString("tattoo-turn"), -HalfTurn, HalfTurn, step, value => $"{value:0}°");
        slider.Moved += value => change((int) MathF.Round(value));
        return slider;
    }

    private static PanelContainer Box(params Control[] parts)
    {
        var column = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 6 };
        foreach (var part in parts)
            column.AddChild(part);
        var box = new PanelContainer { PanelOverride = HudPalette.Box(HudPalette.Panel, HudPalette.LineDim) };
        box.AddChild(column);
        return box;
    }

    private static BoxContainer Buttons(params TattooButton[] buttons)
    {
        var row = TattooTools.Row();
        foreach (var button in buttons)
        {
            button.HorizontalExpand = true;
            row.AddChild(button);
        }
        return row;
    }

    private TattooButton Act(string name, Action change, TattooNoise? noise)
    {
        var button = new TattooButton(Loc.GetString(name));
        button.OnPressed += _ => Touch(change, noise);
        return button;
    }

    private TattooButton Tab(string name, bool stamps)
    {
        var tab = new TattooButton(Loc.GetString(name));
        tab.OnPressed += _ => Touch(() => Flip(stamps), TattooNoise.Click);
        return tab;
    }
}
