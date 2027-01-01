using System.Numerics;
using System.Text;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Technovoid.Command;

public sealed class CommandLook(IResourceCache res, float factor)
{
    public readonly Font Body = LobbyHudStyles.UiFont(res, Points(11, factor), "Regular");
    public readonly Font Strong = LobbyHudStyles.UiFont(res, Points(11, factor));
    public readonly Font Mono = LobbyHudStyles.MonoFont(res, Points(9, factor));

    public float Px(float value)
    {
        return MathF.Max(1f, MathF.Round(value * factor));
    }

    public static void Frame(DrawingHandleScreen handle, UIBox2 box, Color back, Color border, float scale)
    {
        var edge = MathF.Max(1f, MathF.Round(scale));
        handle.DrawRect(new UIBox2(box.Left, box.Top, box.Right, box.Top + edge), border);
        handle.DrawRect(new UIBox2(box.Left, box.Bottom - edge, box.Right, box.Bottom), border);
        handle.DrawRect(new UIBox2(box.Left, box.Top + edge, box.Left + edge, box.Bottom - edge), border);
        handle.DrawRect(new UIBox2(box.Right - edge, box.Top + edge, box.Right, box.Bottom - edge), border);
        handle.DrawRect(new UIBox2(box.Left + edge, box.Top + edge, box.Right - edge, box.Bottom - edge), back);
    }

    public static float Span(Font font, string words, float scale)
    {
        var width = 0f;
        foreach (var rune in words.EnumerateRunes())
        {
            width += font.GetCharMetrics(rune, scale)?.Advance ?? 0;
        }

        return width;
    }

    private static int Points(int size, float factor)
    {
        return Math.Max(7, (int) MathF.Round(size * factor));
    }
}

public enum CommandFit : byte
{
    Full,
    Trim,
    Wrap,
}

public sealed class CommandText : Control
{
    private const string Dots = "...";

    private readonly Font _font;
    private readonly CommandFit _fit;
    private readonly List<string> _lines = new();
    private string _words = string.Empty;

    public Color Ink = HudPalette.Text;
    public bool Flush;

    public CommandText(Font font, CommandFit fit = CommandFit.Full, string words = "", Color? ink = null)
    {
        _font = font;
        _fit = fit;
        _words = words;
        Ink = ink ?? HudPalette.Text;
        VerticalAlignment = VAlignment.Center;
        if (fit == CommandFit.Trim)
        {
            HorizontalExpand = true;
            MouseFilter = MouseFilterMode.Pass;
        }
    }

    public string Words
    {
        get => _words;
        set
        {
            if (_words == value)
                return;

            _words = value;
            InvalidateMeasure();
        }
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        _lines.Clear();
        if (_fit == CommandFit.Wrap)
            Split(availableSize.X * UIScale);
        else
            _lines.Add(_words);

        var width = 0f;
        foreach (var line in _lines)
        {
            width = MathF.Max(width, CommandLook.Span(_font, line, UIScale));
        }

        return new Vector2(_fit == CommandFit.Trim ? 0f : MathF.Ceiling(width) + 1f, _font.GetLineHeight(UIScale) * _lines.Count) / UIScale;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var height = _font.GetLineHeight(UIScale);
        var top = MathF.Round((PixelHeight - height * _lines.Count) / 2f);
        foreach (var line in _lines)
        {
            var shown = _fit == CommandFit.Trim ? Cut(line) : line;
            var left = Flush ? MathF.Max(0f, MathF.Floor(PixelWidth - CommandLook.Span(_font, shown, UIScale))) : 0f;
            handle.DrawString(_font, new Vector2(left, top), shown, UIScale, Ink);
            top += height;
        }
    }

    private string Cut(string line)
    {
        if (CommandLook.Span(_font, line, UIScale) <= PixelWidth)
        {
            ToolTip = null;
            return line;
        }

        ToolTip = line;
        var width = CommandLook.Span(_font, Dots, UIScale);
        var kept = new StringBuilder();
        foreach (var rune in line.EnumerateRunes())
        {
            width += _font.GetCharMetrics(rune, UIScale)?.Advance ?? 0;
            if (width > PixelWidth)
                break;

            kept.Append(rune.ToString());
        }

        return kept.Length == 0 ? string.Empty : kept.ToString().TrimEnd(' ', ',') + Dots;
    }

    private void Split(float room)
    {
        var line = string.Empty;
        foreach (var word in _words.Split(' '))
        {
            var longer = line.Length == 0 ? word : $"{line} {word}";
            if (line.Length > 0 && CommandLook.Span(_font, longer, UIScale) > room)
            {
                _lines.Add(line);
                line = word;
            }
            else
            {
                line = longer;
            }
        }

        _lines.Add(line);
    }
}

public sealed class CommandGlyph : Control
{
    private readonly string[] _rows;
    private readonly Color _ink;

    public CommandGlyph(string bits, Color ink, float side)
    {
        _rows = bits.Split('|');
        _ink = ink;
        SetSize = new Vector2(side, side);
        VerticalAlignment = VAlignment.Center;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var cell = PixelWidth / (float) _rows.Length;
        for (var y = 0; y < _rows.Length; y++)
        {
            for (var x = 0; x < _rows[y].Length; x++)
            {
                if (_rows[y][x] == '#')
                    handle.DrawRect(new UIBox2(MathF.Round(x * cell), MathF.Round(y * cell), MathF.Round((x + 1) * cell), MathF.Round((y + 1) * cell)), _ink);
            }
        }
    }
}

public sealed class CommandHealth : Control
{
    public float Share = 1f;

    protected override void Draw(DrawingHandleScreen handle)
    {
        handle.DrawRect(PixelSizeBox, HudPalette.Background);
        handle.DrawRect(new UIBox2(0, 0, MathF.Round(PixelWidth * Share), PixelHeight), Share < 0.35f ? CommandTools.Harm : HudPalette.Fg);
    }
}

public sealed class CommandPlate : BaseButton
{
    private readonly Vector2 _pad;

    public Color Back = HudPalette.PanelRaised;
    public bool Lit;
    public bool Half;
    public bool Bare;
    public Action? Second;

    public CommandPlate(float side, float top, Action act)
    {
        _pad = new Vector2(side, top);
        MouseFilter = MouseFilterMode.Stop;
        OnPressed += _ => act();
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        return base.MeasureOverride(Vector2.Max(availableSize - _pad * 2f, Vector2.Zero)) + _pad * 2f;
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var box = UIBox2.FromDimensions(_pad, Vector2.Max(finalSize - _pad * 2f, Vector2.Zero));
        foreach (var child in Children)
        {
            child.Arrange(box);
        }

        return finalSize;
    }

    protected override void DrawModeChanged()
    {
        Modulate = Disabled ? Color.White.WithAlpha(0.4f) : Color.White;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var warm = Half || !Disabled && IsHovered;
        if (Bare)
        {
            if (warm)
                handle.DrawRect(PixelSizeBox, HudPalette.PanelHover);
            return;
        }

        CommandLook.Frame(handle, PixelSizeBox, Lit ? HudPalette.FgFaint : warm ? HudPalette.PanelHover : Back,
            Lit ? HudPalette.Fg : warm ? HudPalette.FgDim : HudPalette.Border, UIScale);
    }
}
