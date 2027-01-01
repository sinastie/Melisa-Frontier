using System.Numerics;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Shuttles.UI;
using Content.Client.Stylesheets;
using Content.Shared._Technovoid.Diseases;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;

namespace Content.Client._Technovoid.Diseases.Screens;

public sealed class SickRadar(ShuttleNavControl radar)
{
    private const int Ghosts = 7;
    private const int Bodies = 9;
    private const float Margin = 4f;
    private const float Inset = 18f;

    private static readonly Color Hostile = Color.FromHex("#D8564C");
    private static readonly Color Neutral = Color.FromHex("#8FB7C9");

    private readonly Ghost[] _ghosts = new Ghost[Ghosts];
    private readonly string[] _names =
    [
        Loc.GetString("technovoid-screen-ghost-1"),
        Loc.GetString("technovoid-screen-ghost-2"),
        Loc.GetString("technovoid-screen-ghost-3"),
        Loc.GetString("technovoid-screen-ghost-4"),
    ];
    private readonly Font _nameFont = LobbyHudStyles.MonoMediumFont(IoCManager.Resolve<IResourceCache>(), 10);
    private readonly Font _rangeFont = LobbyHudStyles.MonoFont(IoCManager.Resolve<IResourceCache>(), 9);

    public void Draw(DrawingHandleScreen handle, in ScreenSickness sick, Vector2 origin, Vector2 ship, Angle turn)
    {
        if (!radar.VisibleInTree || radar.WorldRange <= 0f)
            return;

        var size = (Vector2) radar.PixelSize;
        var middle = origin + size * 0.5f;
        var scale = (MathF.Min(size.X, size.Y) * 0.5f - Margin * radar.UIScale) / radar.WorldRange;
        if (sick.Look == StrainLook.Brood)
        {
            for (var i = 0; i < Bodies * sick.Force; i++)
            {
                var at = SickBrush.Turn(BlightNoise.Hash(i, 2, 85) * MathF.Tau + sick.Beat * 0.03f) * (30f + BlightNoise.Hash(i, 1, 85) * 70f);
                var spot = middle + Flip(at - radar.Offset) * scale;
                if (IsInside(spot, origin, size))
                    Mark(handle, spot, sick.Tint);
            }

            return;
        }

        for (var i = 0; i < Ghosts * sick.Force; i++)
        {
            var life = sick.Beat + i * 23;
            if (BlightNoise.Hash(i, life >> 6, 80) < 0.3f)
                continue;

            if (_ghosts[i].Life != life >> 6)
            {
                _ghosts[i] = new Ghost(life >> 6, ship + SickBrush.Turn(BlightNoise.Hash(i, life >> 6, 83) * MathF.Tau) * (90f + BlightNoise.Hash(i, life >> 6, 82) * 420f));
            }

            var drift = SickBrush.Turn(BlightNoise.Hash(i, life >> 6, 86) * MathF.Tau) * (life & 63) * 0.5f;
            var away = _ghosts[i].At + drift - ship;
            var color = BlightNoise.Hash(i, life >> 6, 84) > 0.5f ? Hostile : Neutral;
            Show(handle, middle + Flip((-turn).RotateVec(away) - radar.Offset) * scale, origin, size, _names[BlightNoise.Pick(_names.Length, i, life >> 6, 81)], away.Length(), color);
        }
    }

    private static Vector2 Flip(Vector2 at)
    {
        return at with { Y = -at.Y };
    }

    private static bool IsInside(Vector2 at, Vector2 origin, Vector2 size)
    {
        return at.X > origin.X && at.Y > origin.Y && at.X < origin.X + size.X && at.Y < origin.Y + size.Y;
    }

    private void Show(DrawingHandleScreen handle, Vector2 at, Vector2 origin, Vector2 size, string name, float away, Color color)
    {
        var inset = new Vector2(Inset * radar.UIScale);
        at = Vector2.Clamp(at, origin + inset, Vector2.Max(origin + inset, origin + size - inset));
        Mark(handle, at, color);
        var range = Loc.GetString("technovoid-screen-range", ("distance", MathF.Round(away)));
        var nameSize = handle.GetDimensions(_nameFont, name, radar.UIScale);
        var rangeSize = handle.GetDimensions(_rangeFont, range, radar.UIScale);
        var gap = 8f * radar.UIScale;
        var left = at.X + gap + MathF.Max(nameSize.X, rangeSize.X) > origin.X + size.X;
        var top = at.Y - (nameSize.Y + rangeSize.Y) * 0.5f;
        handle.DrawString(_nameFont, new Vector2(left ? at.X - gap - nameSize.X : at.X + gap, top), name, radar.UIScale, color);
        handle.DrawString(_rangeFont, new Vector2(left ? at.X - gap - rangeSize.X : at.X + gap, top + nameSize.Y), range, radar.UIScale, HudPalette.TextDim);
    }

    private void Mark(DrawingHandleScreen handle, Vector2 at, Color color)
    {
        var side = 3.5f * radar.UIScale;
        Vector2[] points = [at + new Vector2(0f, -side), at + new Vector2(side, 0f), at + new Vector2(0f, side), at + new Vector2(-side, 0f)];
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, points, color);
    }

    private readonly record struct Ghost(int Life, Vector2 At);
}
