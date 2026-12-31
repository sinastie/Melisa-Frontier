using System.Numerics;
using Content.Shared._Technovoid.Breach;

namespace Content.Client._Technovoid.Breach;

public readonly record struct BreachVent(EntityUid Grid, Vector2i Axis, float Back, float Front, float Middle, float Half, float Power);

public sealed partial class BreachVisualsSystem
{
    private const float VentInterval = 0.1f;
    private const float RiseSpeed = 4f;
    private const float FallSpeed = 0.5f;
    private static readonly Vector2i[] Around = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];

    private readonly Dictionary<EntityUid, Breath> _breaths = new();
    private readonly Dictionary<(EntityUid, Vector2i, Vector2i), EntityUid> _openings = new();
    private readonly List<(EntityUid Grid, Vector2i Tile, Vector2i Axis)> _front = new();
    private readonly List<EntityUid> _calm = new();
    private readonly List<BreachVent> _vents = new();
    private float _ventTime;

    public List<BreachVent> Vents => _vents;

    private sealed class Breath
    {
        public Vector2 Way;
        public float Target;
        public float Power;
    }

    private void Breathe(Entity<TechnovoidBreachComponent> ent)
    {
        var target = ent.Comp.Flow.Length();
        if (!_breaths.TryGetValue(ent, out var breath))
        {
            if (target <= 0f)
                return;

            breath = new Breath();
            _breaths[ent] = breath;
        }

        breath.Target = target;
        if (target > 0f)
            breath.Way = ent.Comp.Flow / target;
    }

    private void UpdateVents(float frameTime)
    {
        _ventTime += frameTime;
        if (_ventTime < VentInterval)
            return;

        var step = _ventTime;
        _ventTime = 0f;
        _vents.Clear();
        if (_breaths.Count == 0)
            return;

        _openings.Clear();
        foreach (var (uid, breath) in _breaths)
        {
            breath.Power = breath.Target > breath.Power
                ? MathF.Min(breath.Target, breath.Power + step * RiseSpeed)
                : MathF.Max(breath.Target, breath.Power - step * FallSpeed);
            if (breath is { Power: <= 0f, Target: <= 0f })
            {
                _calm.Add(uid);
                continue;
            }

            var xform = Transform(uid);
            if (xform.GridUid is not { } gridUid || !_grids.TryComp(gridUid, out var grid))
                continue;

            _openings[(gridUid, _maps.TileIndicesFor(gridUid, grid, xform.Coordinates), Whole(xform.LocalRotation.RotateVec(breath.Way)))] = uid;
        }

        foreach (var uid in _calm)
            _breaths.Remove(uid);

        _calm.Clear();
        while (_openings.Count > 0)
        {
            foreach (var key in _openings.Keys)
            {
                _front.Add(key);
                break;
            }

            _vents.Add(Gather());
        }
    }

    private BreachVent Gather()
    {
        var (gridUid, _, axis) = _front[0];
        var normal = (Vector2) axis;
        var tangent = new Vector2(-normal.Y, normal.X);
        var low = new Vector2(float.MaxValue, float.MaxValue);
        var high = new Vector2(float.MinValue, float.MinValue);
        var power = 0f;
        while (_front.Count > 0)
        {
            var spot = _front[^1];
            _front.RemoveAt(_front.Count - 1);
            if (!_openings.Remove(spot, out var uid))
                continue;

            power = MathF.Max(power, _breaths[uid].Power);
            var center = spot.Tile + new Vector2(0.5f, 0.5f);
            var along = Vector2.Dot(center, normal);
            low.X = MathF.Min(low.X, along - 0.5f);
            high.X = MathF.Max(high.X, along + 0.5f);
            var turn = Transform(uid).LocalRotation;
            foreach (var hole in _breaches.Comp(uid).Holes)
            {
                if (!hole.Cuts)
                    continue;

                var middle = center + turn.RotateVec(hole.Position);
                var way = turn.RotateVec(hole.Direction);
                var side = new Vector2(-way.Y, way.X);
                var one = Vector2.Dot(middle - side * hole.Near, tangent);
                var two = Vector2.Dot(middle + side * hole.Far, tangent);
                low.Y = MathF.Min(low.Y, MathF.Min(one, two));
                high.Y = MathF.Max(high.Y, MathF.Max(one, two));
            }

            foreach (var step in Around)
                _front.Add((gridUid, spot.Tile + step, axis));
        }

        if (low.Y > high.Y)
            return default;

        return new BreachVent(gridUid, axis, low.X, high.X, (low.Y + high.Y) * 0.5f, MathF.Max(0.06f, (high.Y - low.Y) * 0.5f), power);
    }
}
