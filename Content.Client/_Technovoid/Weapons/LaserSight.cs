using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._Technovoid.Weapons;

public static class LaserSight
{
    private const float Muzzle = 0.55f;
    private const float Reach = 14.9f;

    public static void Draw(DrawingHandleWorld handle, Vector2 start, Vector2 end, Color color)
    {
        var ray = end - start;
        var length = ray.Length();
        if (length <= Muzzle)
            return;

        var angle = new Angle(ray);
        var from = start + ray / length * Muzzle;

        Strip(handle, from, length - Muzzle, angle, 0.055f, color.WithAlpha(0.14f));
        Strip(handle, from, length - Muzzle, angle, 0.03f, color.WithAlpha(0.3f));
        Strip(handle, from, length - Muzzle, angle, 0.012f, color.WithAlpha(0.95f));

        if (length >= Reach)
            return;

        handle.DrawCircle(end, 0.13f, color.WithAlpha(0.18f));
        handle.DrawCircle(end, 0.075f, color.WithAlpha(0.45f));
        handle.DrawCircle(end, 0.035f, Color.White);
    }

    private static void Strip(DrawingHandleWorld handle, Vector2 from, float length, Angle angle, float half, Color color)
    {
        var box = new Box2(from.X, from.Y - half, from.X + length, from.Y + half);
        handle.DrawRect(new Box2Rotated(box, angle, from), color);
    }
}
