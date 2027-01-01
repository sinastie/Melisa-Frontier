using System.Numerics;
using Content.Client.Eye;
using Content.Shared._Technovoid.RescueCar;
using Content.Shared.Buckle.Components;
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
    private const float SeatLift = 7f / 32f;

    private static readonly string[] Layers = ["hull", "cabin", "flame", "red", "green"];
    private static readonly string[] ChairLayers = ["front"];

    private readonly Dictionary<EntityUid, float> _raised = new();
    private readonly HashSet<EntityUid> _seated = new();
    private readonly List<EntityUid> _left = new();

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

            body.Frame = Turn((uid, sprite), Layers, body.Frame, _transform.GetWorldRotation(grid) + eye);
            Show((uid, sprite), car, grid == home);
        }

        UpdateChairs(eye);
    }

    private void UpdateChairs(Angle eye)
    {
        _seated.Clear();
        var query = EntityQueryEnumerator<RescueCarChairComponent, StrapComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var chair, out var strap, out var sprite, out var xform))
        {
            if (xform.GridUid is not { } grid)
                continue;

            chair.Frame = Turn((uid, sprite), ChairLayers, chair.Frame, _transform.GetWorldRotation(grid) + eye);
            _sprite.LayerSetVisible((uid, sprite), "front", strap.BuckledEntities.Count > 0);
            foreach (var rider in strap.BuckledEntities)
            {
                if (TryComp(rider, out SpriteComponent? look))
                    Raise((rider, look));
            }
        }

        _left.Clear();
        foreach (var uid in _raised.Keys)
        {
            if (!_seated.Contains(uid))
                _left.Add(uid);
        }

        foreach (var uid in _left)
        {
            _raised.Remove(uid, out var low);
            if (TryComp(uid, out SpriteComponent? look) && IsRaised(look, low))
                _sprite.SetOffset((uid, look), look.Offset - new Vector2(0f, SeatLift));
        }
    }

    private void Raise(Entity<SpriteComponent> rider)
    {
        _seated.Add(rider);
        if (_raised.TryGetValue(rider, out var low) && IsRaised(rider.Comp, low))
            return;

        _raised[rider] = rider.Comp.Offset.Y;
        _sprite.SetOffset(rider.AsNullable(), rider.Comp.Offset + new Vector2(0f, SeatLift));
    }

    private static bool IsRaised(SpriteComponent sprite, float low)
    {
        return sprite.Offset.Y - low > SeatLift / 2f;
    }

    private static void TurnView(RescueCarDriverComponent driver, float frameTime)
    {
        var shown = driver.Shown ?? driver.View;
        var gap = Angle.ShortestDistance(shown, driver.View);
        driver.Shown = Math.Abs(gap.Theta) < 0.001
            ? driver.View
            : new Angle(shown.Theta + gap.Theta * Math.Min(1f, frameTime * ViewRate));
    }

    private int Turn(Entity<SpriteComponent> ent, string[] layers, int shown, Angle angle)
    {
        var turn = angle.Reduced().FlipPositive().Theta;
        var near = (int) Math.Round(turn / Step);
        _sprite.SetRotation(ent.AsNullable(), new Angle(turn - near * Step));

        var frame = near % Frames;
        if (frame == shown)
            return frame;

        foreach (var layer in layers)
        {
            if (shown < 0)
                _sprite.LayerSetAutoAnimated(ent.AsNullable(), layer, false);

            _sprite.LayerSetAnimationTime(ent.AsNullable(), layer, frame + 0.5f);
        }

        return frame;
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
