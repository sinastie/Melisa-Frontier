using System.Linq;
using System.Numerics;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Body.Systems;
using Content.Shared.Rotation;
using Content.Shared.Standing;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared._Technovoid.HitLocation;

public sealed partial class HitLocationSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const float ChosenWeight = 4f;
    private const float ChosenChord = 0.15f;
    private const float Spread = 0.12f;

    private static readonly Zone[] Back =
    [
        new(TargetBodyPart.Head, new Box2(-0.14f, 0.18f, 0.14f, 0.42f), 1f),
        new(TargetBodyPart.Torso, new Box2(-0.15f, -0.12f, 0.15f, 0.18f), 1.6f),
        new(TargetBodyPart.RightArm, new Box2(0.15f, -0.06f, 0.28f, 0.17f), 1f),
        new(TargetBodyPart.LeftArm, new Box2(-0.28f, -0.06f, -0.15f, 0.17f), 1f),
        new(TargetBodyPart.RightHand, new Box2(0.15f, -0.18f, 0.28f, -0.06f), 0.8f),
        new(TargetBodyPart.LeftHand, new Box2(-0.28f, -0.18f, -0.15f, -0.06f), 0.8f),
        new(TargetBodyPart.RightLeg, new Box2(0.01f, -0.36f, 0.13f, -0.1f), 1f),
        new(TargetBodyPart.LeftLeg, new Box2(-0.13f, -0.36f, -0.01f, -0.1f), 1f),
        new(TargetBodyPart.RightFoot, new Box2(0.01f, -0.47f, 0.13f, -0.36f), 0.7f),
        new(TargetBodyPart.LeftFoot, new Box2(-0.13f, -0.47f, -0.01f, -0.36f), 0.7f),
    ];

    private static readonly Zone[] Side =
    [
        new(TargetBodyPart.RightArm, new Box2(-0.06f, -0.02f, 0.05f, 0.14f), 1.4f),
        new(TargetBodyPart.RightHand, new Box2(-0.04f, -0.12f, 0.07f, -0.02f), 0.9f),
        new(TargetBodyPart.Head, new Box2(-0.12f, 0.16f, 0.12f, 0.42f), 1f),
        new(TargetBodyPart.Torso, new Box2(-0.11f, -0.1f, 0.11f, 0.16f), 1.6f),
        new(TargetBodyPart.RightLeg, new Box2(-0.09f, -0.36f, 0.09f, -0.1f), 1f),
        new(TargetBodyPart.RightFoot, new Box2(-0.09f, -0.47f, 0.12f, -0.36f), 0.7f),
        new(TargetBodyPart.LeftArm, new Box2(-0.06f, -0.02f, 0.05f, 0.14f), 0.35f),
        new(TargetBodyPart.LeftHand, new Box2(-0.04f, -0.12f, 0.07f, -0.02f), 0.25f),
        new(TargetBodyPart.LeftLeg, new Box2(-0.09f, -0.36f, 0.09f, -0.1f), 0.6f),
        new(TargetBodyPart.LeftFoot, new Box2(-0.09f, -0.47f, 0.12f, -0.36f), 0.4f),
    ];

    private readonly float[] _odds = new float[Back.Length];
    private EntityUid _target;
    private TargetBodyPart _part;
    private float _scale;
    private Vector2 _direction;
    private GameTick _tick;

    public void Shoot(EntityUid target, EntityUid? shooter, MapCoordinates point, Vector2 direction)
    {
        if (!TryGetFrame(target, out var frame))
            return;

        if (direction.LengthSquared() < 0.0001f)
            direction = frame.Position - point.Position;

        var part = Trace(target, frame, point.Position, direction, GetChosen(shooter));
        Remember(target, part, GetScale(part), direction);
    }

    public void Strike(EntityUid target, EntityUid attacker, EntityCoordinates aim)
    {
        if (!TryGetFrame(target, out var frame))
            return;

        var away = frame.Position - _transform.GetWorldPosition(attacker);
        var chosen = GetChosen(attacker);
        if (chosen is { } wanted && wanted != TargetBodyPart.Torso && HasPart(target, wanted))
            Remember(target, wanted, 1f, away);
        else if (HasComp<ActorComponent>(attacker) && aim.IsValid(EntityManager))
            Remember(target, Touch(target, frame, _transform.ToMapCoordinates(aim).Position), 1f, away);
        else
            Swing(target, attacker);
    }

    public void Swing(EntityUid target, EntityUid attacker)
    {
        if (!TryGetFrame(target, out var frame))
            return;

        var from = _transform.GetWorldPosition(attacker);
        Remember(target, Trace(target, frame, from, frame.Position - from, GetChosen(attacker)), 1f, frame.Position - from);
    }

    public void Clear()
    {
        _target = default;
    }

    public bool TryGet(EntityUid target, out TargetBodyPart part, out float scale)
    {
        part = _part;
        scale = _scale;
        return target.Valid && target == _target && _tick == _timing.CurTick;
    }

    public bool TryGetDirection(EntityUid target, out Vector2 direction)
    {
        var known = target.Valid && target == _target && _tick == _timing.CurTick && _direction.LengthSquared() > 0.0001f;
        direction = known ? Vector2.Normalize(_direction) : Vector2.Zero;
        return known;
    }

    private void Remember(EntityUid target, TargetBodyPart part, float scale, Vector2 direction)
    {
        _target = target;
        _part = part;
        _scale = scale;
        _direction = direction;
        _tick = _timing.CurTick;
    }

    private TargetBodyPart? GetChosen(EntityUid? attacker)
    {
        return TryComp<TargetingComponent>(attacker, out var targeting) ? targeting.Target : null;
    }

    private bool TryGetFrame(EntityUid target, out Frame frame)
    {
        frame = default;
        _target = default;
        if (!HasComp<TargetingComponent>(target))
            return false;

        var xform = Transform(target);
        var (position, rotation) = _transform.GetWorldPositionRotation(xform);
        var up = xform.GridUid is { } grid ? _transform.GetWorldRotation(grid) : Angle.Zero;
        var facing = (rotation - up).GetCardinalDir();
        if (TryComp<StandingStateComponent>(target, out var standing) && !standing.Standing)
            up += CompOrNull<RotationVisualsComponent>(target)?.HorizontalRotation ?? Angle.FromDegrees(90);

        frame = new Frame(position, -up, facing is Direction.East or Direction.West ? Side : Back, facing is Direction.South or Direction.West, facing == Direction.West);
        return true;
    }

    private TargetBodyPart Trace(EntityUid target, in Frame frame, Vector2 point, Vector2 direction, TargetBodyPart? chosen)
    {
        var local = frame.ToLocal(point - frame.Position);
        var ray = frame.ToLocal(direction);
        if (ray.LengthSquared() < 0.0001f)
            return Touch(target, frame, point);

        ray = Vector2.Normalize(ray);
        local += new Vector2(-ray.Y, ray.X) * (float) _random.NextGaussian(0, Spread);
        var total = 0f;
        for (var i = 0; i < frame.Zones.Length; i++)
        {
            var zone = frame.Zones[i];
            var part = frame.PartOf(zone);
            var chord = GetChord(zone.Box, local, ray);
            var picked = part == chosen && part != TargetBodyPart.Torso;
            if (picked)
                chord = MathF.Max(chord, ChosenChord) * ChosenWeight;

            var odds = chord > 0f && HasPart(target, part) ? chord * zone.Weight : 0f;

            _odds[i] = odds;
            total += odds;
        }

        if (total <= 0f)
            return GetNearest(target, frame, local, ray);

        var roll = _random.NextFloat() * total;
        for (var i = 0; i < frame.Zones.Length; i++)
        {
            roll -= _odds[i];
            if (_odds[i] > 0f && roll <= 0f)
                return frame.PartOf(frame.Zones[i]);
        }

        return TargetBodyPart.Torso;
    }

    private TargetBodyPart Touch(EntityUid target, in Frame frame, Vector2 point)
    {
        return GetNearest(target, frame, frame.ToLocal(point - frame.Position), Vector2.Zero);
    }

    private TargetBodyPart GetNearest(EntityUid target, in Frame frame, Vector2 point, Vector2 ray)
    {
        var nearest = TargetBodyPart.Torso;
        var best = float.MaxValue;
        foreach (var zone in frame.Zones)
        {
            var part = frame.PartOf(zone);
            var distance = ray == Vector2.Zero
                ? (Vector2.Clamp(point, zone.Box.BottomLeft, zone.Box.TopRight) - point).Length()
                : MathF.Abs((zone.Box.Center.X - point.X) * ray.Y - (zone.Box.Center.Y - point.Y) * ray.X);
            if (distance >= best || !HasPart(target, part))
                continue;

            best = distance;
            nearest = part;
        }

        return nearest;
    }

    private bool HasPart(EntityUid target, TargetBodyPart part)
    {
        var (type, symmetry) = _body.ConvertTargetBodyPart(part);
        return _body.GetBodyChildrenOfType(target, type, symmetry: symmetry).Any();
    }

    private static float GetScale(TargetBodyPart part)
    {
        return part switch
        {
            TargetBodyPart.Head => 1.4f,
            TargetBodyPart.LeftArm or TargetBodyPart.RightArm or TargetBodyPart.LeftLeg or TargetBodyPart.RightLeg => 0.75f,
            TargetBodyPart.LeftHand or TargetBodyPart.RightHand or TargetBodyPart.LeftFoot or TargetBodyPart.RightFoot => 0.6f,
            _ => 1f,
        };
    }

    private static float GetChord(Box2 box, Vector2 point, Vector2 ray)
    {
        var enter = float.MinValue;
        var exit = float.MaxValue;
        return Clip(point.X, ray.X, box.Left, box.Right, ref enter, ref exit) && Clip(point.Y, ray.Y, box.Bottom, box.Top, ref enter, ref exit)
            ? MathF.Max(0f, exit - enter)
            : 0f;
    }

    private static bool Clip(float point, float ray, float min, float max, ref float enter, ref float exit)
    {
        if (MathF.Abs(ray) < 0.0001f)
            return point >= min && point <= max;

        var first = (min - point) / ray;
        var second = (max - point) / ray;
        enter = MathF.Max(enter, MathF.Min(first, second));
        exit = MathF.Min(exit, MathF.Max(first, second));
        return true;
    }

    private readonly record struct Zone(TargetBodyPart Part, Box2 Box, float Weight);

    private readonly record struct Frame(Vector2 Position, Angle Turn, Zone[] Zones, bool Mirrored, bool Swapped)
    {
        public Vector2 ToLocal(Vector2 vector)
        {
            var local = Turn.RotateVec(vector);
            return Mirrored ? new Vector2(-local.X, local.Y) : local;
        }

        public TargetBodyPart PartOf(Zone zone)
        {
            return !Swapped
                ? zone.Part
                : zone.Part switch
                {
                    TargetBodyPart.LeftArm => TargetBodyPart.RightArm,
                    TargetBodyPart.RightArm => TargetBodyPart.LeftArm,
                    TargetBodyPart.LeftHand => TargetBodyPart.RightHand,
                    TargetBodyPart.RightHand => TargetBodyPart.LeftHand,
                    TargetBodyPart.LeftLeg => TargetBodyPart.RightLeg,
                    TargetBodyPart.RightLeg => TargetBodyPart.LeftLeg,
                    TargetBodyPart.LeftFoot => TargetBodyPart.RightFoot,
                    TargetBodyPart.RightFoot => TargetBodyPart.LeftFoot,
                    _ => zone.Part,
                };
        }
    }
}
