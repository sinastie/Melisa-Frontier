using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared._Technovoid.Wardrobe;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Technovoid.Wardrobe;

public readonly record struct WardrobeCell(WardrobeShelf Shelf, EntProtoId Id, string Label);

public sealed record WardrobeLine(int Index, WardrobeCell[] Cells) : ListData;

public sealed class WardrobeTile : ContainerButton
{
    public const float Side = 98f;
    private const float Room = 72f;
    private static readonly Color Lit = Color.FromHex("#121D1C");

    private readonly Func<bool> _lit;
    private bool _on;
    private bool _hover;

    public WardrobeTile(WardrobeCell cell, WardrobeSprites sprites, Func<bool> lit)
    {
        _lit = lit;
        HorizontalExpand = true;
        ToolTip = cell.Label;
        var view = new SpriteView
        {
            SetHeight = Room,
            HorizontalExpand = true,
            RectClipContent = true,
        };
        sprites.Show(view, cell.Id, Room, 32f);
        var column = HudParts.Column();
        column.AddChild(view);
        column.AddChild(new WardrobeCaption(cell.Label));
        AddChild(column);
        OnMouseEntered += _ => Paint(true);
        OnMouseExited += _ => Paint(false);
        _on = lit();
        Paint(false);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        var on = _lit();
        if (on == _on)
            return;

        _on = on;
        Paint(_hover);
    }

    private void Paint(bool hover)
    {
        _hover = hover;
        StyleBoxOverride = new StyleBoxFlat
        {
            BackgroundColor = _on ? Lit : hover ? HudPalette.PanelRaised : HudPalette.Void,
            BorderColor = _on ? HudPalette.Fg : hover ? HudPalette.BorderBright : Color.Transparent,
            BorderThickness = new Thickness(1),
            ContentMarginLeftOverride = 2,
            ContentMarginRightOverride = 2,
            ContentMarginTopOverride = 5,
            ContentMarginBottomOverride = 5,
        };
    }
}

public sealed class WardrobeCaption : Control
{
    private const string Rest = "...";
    private const float LineStep = 0.92f;
    private readonly string _label;
    private readonly Font _font;
    private readonly List<string> _lines = new();
    private Vector2 _fitted;

    public WardrobeCaption(string label)
    {
        _label = label;
        _font = LobbyHudStyles.UiFont(IoCManager.Resolve<IResourceCache>(), 11, "Regular");
        MouseFilter = MouseFilterMode.Ignore;
        HorizontalExpand = true;
        RectClipContent = true;
        var line = _font.GetLineHeight(1f);
        SetHeight = MathF.Ceiling(line * LineStep) + line;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (_fitted != PixelSize)
        {
            _fitted = PixelSize;
            Fit(handle);
        }

        var step = MathF.Round(_font.GetLineHeight(UIScale) * LineStep);
        for (var i = 0; i < _lines.Count; i++)
        {
            var left = MathF.Round((PixelWidth - Measure(handle, _lines[i])) / 2f);
            handle.DrawString(_font, new Vector2(left, step * i), _lines[i], UIScale, HudPalette.Text);
        }
    }

    private float Measure(DrawingHandleScreen handle, string line)
    {
        return handle.GetDimensions(_font, line, UIScale).X;
    }

    private void Fit(DrawingHandleScreen handle)
    {
        _lines.Clear();
        var line = string.Empty;
        foreach (var word in _label.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var longer = line.Length == 0 ? word : $"{line} {word}";
            if (_lines.Count == 1 || line.Length == 0 || Measure(handle, longer) <= PixelWidth)
            {
                line = longer;
                continue;
            }

            _lines.Add(Cut(handle, line));
            line = word;
        }

        _lines.Add(Cut(handle, line));
    }

    private string Cut(DrawingHandleScreen handle, string line)
    {
        if (Measure(handle, line) <= PixelWidth)
            return line;

        var length = line.Length - 1;
        while (length > 1 && Measure(handle, line.Substring(0, length) + Rest) > PixelWidth)
            length--;

        return line.Substring(0, length).TrimEnd() + Rest;
    }
}

public sealed class WardrobeShelfRow : ContainerButton
{
    private readonly Label _label;
    private readonly Label _count;
    private bool _on;

    public WardrobeShelfRow(string label, int count, Action act)
    {
        HorizontalExpand = true;
        _label = HudParts.Say(label);
        _label.HorizontalExpand = true;
        _label.ClipText = true;
        _count = HudParts.Say(count.ToString(), color: HudPalette.TextDim);
        var row = HudParts.Row();
        row.AddChild(_label);
        row.AddChild(_count);
        AddChild(row);
        OnPressed += _ => act();
        OnMouseEntered += _ => Paint(true);
        OnMouseExited += _ => Paint(false);
        Paint(false);
    }

    public void Set(bool on)
    {
        _on = on;
        Paint(false);
    }

    private void Paint(bool hover)
    {
        _label.FontColorOverride = _on ? HudPalette.Cream : HudPalette.Text;
        _count.FontColorOverride = _on ? HudPalette.Text : HudPalette.TextDim;
        StyleBoxOverride = new StyleBoxFlat
        {
            BackgroundColor = _on ? HudPalette.FgFaint : hover ? HudPalette.PanelRaised : Color.Transparent,
            ContentMarginLeftOverride = 8,
            ContentMarginRightOverride = 8,
            ContentMarginTopOverride = 5,
            ContentMarginBottomOverride = 5,
        };
    }
}
