using System.Numerics;
using Content.Client.Pinpointer.UI;
using Content.Client.Shuttles.UI;
using Content.Shared._Technovoid.Diseases;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Utility;

namespace Content.Client._Technovoid.Diseases.Screens;

public sealed class SickVeil : Control
{
    private static readonly SpriteSpecifier.Rsi Roach = new(new ResPath("/Textures/Mobs/Animals/cockroach.rsi"), "cockroach");

    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private readonly SickGlass _glass = new();
    private readonly SickBanner _banner = new();
    private readonly SickRadar? _ghosts;
    private readonly ShuttleNavControl? _radar;
    private readonly Control? _anchor;
    private readonly Control? _warning;
    private readonly bool _helm;
    private ScreenSickness _sick;
    private EntityUid _ship;

    public SickVeil(ShuttleNavControl? radar, NavMapControl? map, Control? warning)
    {
        _radar = radar;
        _warning = warning;
        _anchor = radar != null ? radar : map;
        _helm = radar != null;
        if (radar != null)
            _ghosts = new SickRadar(radar);

        MouseFilter = MouseFilterMode.Ignore;
        RectClipContent = true;
        Visible = false;
        AddChild(_banner);
    }

    public void Spoil(in ScreenSickness sick, EntityUid ship)
    {
        _sick = sick;
        _ship = ship;
        Visible = true;
        if (_anchor != null)
            _banner.Show(sick, _anchor, this, _helm, _warning is { Visible: true });
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        base.MeasureOverride(availableSize);
        return Vector2.Zero;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (_radar != null && _sick.Look is StrainLook.Mirage or StrainLook.Brood && _entities.EntityExists(_ship))
        {
            var (at, turn) = _entities.System<SharedTransformSystem>().GetWorldPositionRotation(_ship);
            _ghosts?.Draw(handle, _sick, _radar.GlobalPixelPosition - GlobalPixelPosition, at, turn);
        }

        var light = _sick.GetLight();
        if (light < 1f)
            handle.DrawRect(PixelSizeBox, Color.Black.WithAlpha(SickBrush.Shade(Color.Black, 1f - light).A));

        _glass.Make(_sick, PixelSize);
        _glass.Brush.Draw(handle);
        if (_sick.Look == StrainLook.Brood)
            DrawRoaches(handle);
    }

    private void DrawRoaches(DrawingHandleScreen handle)
    {
        var frames = _entities.System<SpriteSystem>().GetState(Roach).GetFrames(RsiDirection.East);
        var unit = MathF.Min(PixelWidth / 760f, PixelHeight / 520f);
        for (var i = 0; i < MathF.Ceiling(_sick.Force * 3f); i++)
        {
            var run = (_sick.Beat * 5 + i * 310) % 1500;
            if (run > 900)
                continue;

            var at = new Vector2(run - 60f, 90f + i * 130f + MathF.Sin(run * 0.03f) * 24f) * unit;
            handle.DrawTextureRect(frames[_sick.Beat % frames.Length], UIBox2.FromDimensions(at, new Vector2(28f * unit)), Color.White.WithAlpha(0.85f));
        }
    }
}
