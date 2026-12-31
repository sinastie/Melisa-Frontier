using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Technovoid.Tattoo.Studio;

public sealed class TattooSwatch : BaseButton
{
    private const float Side = 26f;

    private static readonly Color[] Rainbow =
    {
        Color.FromHex("#B3201F"),
        Color.FromHex("#E3B341"),
        Color.FromHex("#1F5E3A"),
        Color.FromHex("#1D4E8C"),
    };

    private readonly bool _mixer;

    public Color Ink;
    public bool On;

    public TattooSwatch(Color ink, string? hint = null, bool mixer = false)
    {
        Ink = ink;
        _mixer = mixer;
        ToolTip = hint;
        MuteSounds = true;
        SetSize = new Vector2(Side, Side);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var line = MathF.Max(1f, MathF.Round(UIScale));
        var box = PixelSizeBox;
        var inner = new UIBox2(box.Left + 3 * line, box.Top + 3 * line, box.Right - 3 * line, box.Bottom - 3 * line);
        if (_mixer)
        {
            var half = inner.Size / 2f;
            for (var i = 0; i < Rainbow.Length; i++)
                handle.DrawRect(UIBox2.FromDimensions(inner.TopLeft + half * new Vector2(i % 2, i / 2), half), Rainbow[i]);
        }
        else
            handle.DrawRect(inner, Ink);
        var hover = DrawMode is DrawModeEnum.Hover or DrawModeEnum.Pressed;
        StyleBoxHud.DrawFrame(handle, box, On ? 2 * line : line, On ? HudPalette.Fg : hover ? HudPalette.FgDim : HudPalette.Border);
    }
}
