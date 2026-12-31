using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Technovoid.Tattoo.Studio;

public sealed class TattooTile : BaseButton
{
    private const float Side = 60f;
    private const float Room = 52f;

    private readonly Texture _fine;
    private readonly Texture _coarse;

    public bool On;
    public bool Coarse;

    public TattooTile(string hint, Texture fine, Texture coarse)
    {
        _fine = fine;
        _coarse = coarse;
        ToolTip = hint;
        MuteSounds = true;
        SetSize = new Vector2(Side, Side);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var hover = DrawMode is DrawModeEnum.Hover or DrawModeEnum.Pressed;
        var line = MathF.Max(1f, MathF.Round(UIScale));
        handle.DrawRect(PixelSizeBox, On ? HudPalette.FgFaint : hover ? HudPalette.PanelHover : HudPalette.PanelRaised);
        StyleBoxHud.DrawFrame(handle, PixelSizeBox, line, On ? HudPalette.Fg : hover ? HudPalette.FgDim : HudPalette.LineDim);
        var art = Coarse ? _coarse : _fine;
        var room = Room * UIScale / Math.Max(art.Width, art.Height);
        var size = (Vector2) art.Size * (room >= 1f ? MathF.Floor(room) : room);
        handle.DrawTextureRect(art, UIBox2.FromDimensions(((PixelSize - size) / 2f).Rounded(), size), On ? HudPalette.Cream : HudPalette.Text);
    }
}
