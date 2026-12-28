using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._LuaM.Graphics;

public static class PixelArt
{
    private const float Pixel = 2f / EyeManager.PixelsPerMeter;
    private const float SmallestOnScreen = 0.9f;

    public static float Size(IClydeViewport viewport)
    {
        var scale = Vector2.TransformNormal(Vector2.UnitX, viewport.GetWorldToLocalMatrix()).Length();
        var size = Pixel;
        if (scale <= 0f)
            return size;

        while (size * scale < SmallestOnScreen)
            size *= 2f;

        return size;
    }
}
