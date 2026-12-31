using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client._Technovoid.Tattoo.Studio;

public sealed class TattooMeter : Control
{
    private const int Bars = 5;
    private const float Low = 3f;
    private const float High = 18f;
    private const float Slope = 0.22f;

    private readonly Random _random = new();

    public float Level;

    public TattooMeter()
    {
        SetSize = new Vector2(28, High);
        VerticalAlignment = VAlignment.Center;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        for (var i = 0; i < Bars; i++)
        {
            var share = Level * (1f - Math.Abs(i - Bars / 2) * Slope) * (0.7f + (float) _random.NextDouble() * 0.5f);
            var height = Math.Clamp(Low + share * (High - Low), Low, High);
            handle.DrawRect(UIBox2.FromDimensions(new Vector2(i * 6f, (High - height) / 2f) * UIScale, new Vector2(4f, height) * UIScale), Level > 0.01f ? HudPalette.Fg : HudPalette.FgDim);
        }
    }
}
