using Content.Client.Eye;
using Content.Shared._Technovoid.RescueCar;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Timing;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._Technovoid.RescueCar;

public sealed partial class RescueCarLookSystem : EntitySystem
{
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private const int Frames = 32;
    private const double Step = Math.PI * 2 / Frames;
    private const double Cycle = 0.72;
    private const double Blink = 0.12;
    private const float ViewRate = 5f;

    private static readonly string[] Layers = ["hull", "cabin", "flame", "red", "green"];

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(EyeLerpingSystem));
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var home = EntityUid.Invalid;
        if (_players.LocalEntity is { } player && TryComp(player, out TransformComponent? place))
        {
            TryComp(player, out RescueCarDriverComponent? driver);
            if (driver != null)
                TurnView(driver, frameTime);

            if (driver is not { Outside: true })
                home = place.GridUid ?? EntityUid.Invalid;
        }

        var eye = _eye.CurrentEye.Rotation;
        var query = EntityQueryEnumerator<RescueCarBodyComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var body, out var sprite, out var xform))
        {
            if (xform.GridUid is not { } grid || !TryComp(grid, out RescueCarComponent? car))
                continue;

            Turn((uid, sprite), body, _transform.GetWorldRotation(grid) + eye);
            Show((uid, sprite), car, grid == home);
        }
    }

    private static void TurnView(RescueCarDriverComponent driver, float frameTime)
    {
        var shown = driver.Shown ?? driver.View;
        var gap = Angle.ShortestDistance(shown, driver.View);
        driver.Shown = Math.Abs(gap.Theta) < 0.001
            ? driver.View
            : new Angle(shown.Theta + gap.Theta * Math.Min(1f, frameTime * ViewRate));
    }

    private void Turn(Entity<SpriteComponent> ent, RescueCarBodyComponent body, Angle angle)
    {
        var turn = angle.Reduced().FlipPositive().Theta;
        var near = (int) Math.Round(turn / Step);
        _sprite.SetRotation(ent.AsNullable(), new Angle(turn - near * Step));

        var frame = near % Frames;
        if (frame == body.Frame)
            return;

        foreach (var layer in Layers)
        {
            if (body.Frame < 0)
                _sprite.LayerSetAutoAnimated(ent.AsNullable(), layer, false);

            _sprite.LayerSetAnimationTime(ent.AsNullable(), layer, frame + 0.5f);
        }

        body.Frame = frame;
    }

    private void Show(Entity<SpriteComponent> ent, RescueCarComponent car, bool inside)
    {
        var time = _timing.RealTime.TotalSeconds % Cycle;
        var half = Cycle / 2;
        var lit = time % half % (Blink * 1.5) < Blink && time % half < Blink * 2.5;
        _sprite.LayerSetVisible(ent.AsNullable(), "hull", !inside);
        _sprite.LayerSetVisible(ent.AsNullable(), "cabin", inside);
        _sprite.LayerSetVisible(ent.AsNullable(), "flame", car.Thrust);
        _sprite.LayerSetColor(ent.AsNullable(), "flame", Color.White.WithAlpha(0.88f + 0.12f * (float) Math.Sin(_timing.RealTime.TotalSeconds * 22)));
        _sprite.LayerSetVisible(ent.AsNullable(), "red", !inside && car.Beacon && lit && time < half);
        _sprite.LayerSetVisible(ent.AsNullable(), "green", !inside && car.Beacon && lit && time >= half);

        var depth = (int) (inside ? DrawDepth.FloorTiles : DrawDepth.Overdoors);
        if (ent.Comp.DrawDepth != depth)
            _sprite.SetDrawDepth(ent.AsNullable(), depth);
    }
}
