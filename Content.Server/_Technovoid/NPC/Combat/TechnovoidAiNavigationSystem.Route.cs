using System.Numerics;
using Content.Shared.DoAfter;

namespace Content.Server._Technovoid.NPC.Combat;

public enum TechnovoidAiNavigationState : byte
{
    None,
    Moving,
    Arrived,
    Blocked,
}

public sealed partial class TechnovoidAiNavigationSystem
{
    private sealed class Route
    {
        public EntityUid Grid;
        public EntityUid Map;
        public Vector2 Goal;
        public float Reach;
        public DoorSkills Skills;
        public TechnovoidAiNavigationState State = TechnovoidAiNavigationState.Moving;
        public Vector2i[] Path = Array.Empty<Vector2i>();
        public int Next;
        public Vector2 Direction;
        public Vector2 ProgressPosition;
        public TimeSpan ProgressTime;
        public int Repaths;
        public bool Queued;
        public bool Free;
        public bool SpriteMoving;
        public Search? Search;
        public DoAfterId? PryAttempt;
        public TimeSpan NextPry;
        public TimeSpan CrowdProbeAt;
        public Vector2i[] YieldPath = Array.Empty<Vector2i>();
        public int YieldNext;
        public EntityUid? YieldTo;
        public TimeSpan YieldUntil;
        public TimeSpan YieldHoldUntil;
    }

    private sealed class Search
    {
        public readonly PriorityQueue<Vector2i, (float Cost, float Distance)> Open = new();
        public readonly Dictionary<Vector2i, int> Costs = new();
        public readonly Dictionary<Vector2i, Vector2i> Parents = new();
        public readonly HashSet<Vector2i> Closed = new();
        public Vector2i Start;
    }

    private readonly record struct DoorSkills(bool Open, bool Pry, bool Force);

    private sealed record CachedTile(bool Walkable, EntityUid[] Doors, TimeSpan Expires);

    private sealed record CachedPath(Vector2i[] Cells, TimeSpan Expires);
}
