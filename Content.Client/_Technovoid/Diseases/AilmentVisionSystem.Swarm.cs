using System.Numerics;
using Content.Shared._Technovoid.Diseases;

namespace Content.Client._Technovoid.Diseases;

public sealed class SwarmBug
{
    public Vector2 Spot;
    public Vector2 Goal;
    public Angle Turn;
    public float Rest;
    public bool Runs;
}

public sealed partial class AilmentVisionSystem
{
    private const int MaxBugs = 26;
    private const float BugRange = 4.5f;

    private readonly List<SwarmBug> _bugs = new();

    public IReadOnlyList<SwarmBug> Bugs => _bugs;

    private void UpdateBugs(TransformComponent xform, float frameTime)
    {
        var count = _floor.Count == 0 ? 0 : (int) MathF.Ceiling(MathF.Min(1f, Power(DiseaseVision.Swarm)) * MaxBugs);
        if (_bugs.Count > count)
            _bugs.RemoveRange(count, _bugs.Count - count);

        var here = xform.LocalPosition;
        while (_bugs.Count < count)
        {
            var spot = Step(here);
            _bugs.Add(new SwarmBug { Spot = spot, Goal = spot, Rest = _random.NextFloat(2f) });
        }

        foreach (var bug in _bugs)
        {
            var away = bug.Spot - here;
            if (away.LengthSquared() > 60f)
            {
                bug.Spot = bug.Goal = Step(here);
                continue;
            }

            if (away.LengthSquared() < 0.5f && !bug.Runs)
            {
                bug.Runs = true;
                bug.Rest = 0f;
                bug.Goal = Step(here);
            }

            var way = bug.Goal - bug.Spot;
            var left = way.Length();
            var step = frameTime * (bug.Runs ? 5f : 2.2f);
            if (left > step)
            {
                bug.Spot += way / left * step;
                bug.Turn = way.ToWorldAngle();
                continue;
            }

            bug.Spot = bug.Goal;
            bug.Runs = false;
            bug.Rest -= frameTime;
            if (bug.Rest > 0f)
                continue;

            bug.Rest = _random.NextFloat(0.3f, 1.8f);
            bug.Goal = Step(here);
        }
    }

    private Vector2 Step(Vector2 here)
    {
        for (var i = 0; i < 8; i++)
        {
            var spot = _floor[_random.Next(_floor.Count)] + new Vector2(_random.NextFloat(0.1f, 0.9f), _random.NextFloat(0.1f, 0.9f));
            if ((spot - here).LengthSquared() < BugRange * BugRange)
                return spot;
        }

        return _floor[_random.Next(_floor.Count)] + new Vector2(0.5f, 0.5f);
    }
}
