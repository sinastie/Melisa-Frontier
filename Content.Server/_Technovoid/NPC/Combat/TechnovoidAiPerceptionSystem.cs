using System.Numerics;
using Content.Shared.Examine;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Systems;
using Robust.Shared.Containers;

namespace Content.Server._Technovoid.NPC.Combat;

public sealed partial class TechnovoidAiPerceptionSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private ExamineSystemShared _examine = default!;

    private const int CandidateLimit = 48;
    private const int SightChecks = 8;

    private readonly List<(EntityUid Uid, float Distance)> _candidates = new(CandidateLimit);

    public EntityUid? FindVisibleHostile(Entity<TechnovoidAiComponent> ent, float range, EntityUid? preferred, bool ruthless = false)
    {
        var observer = ent.Owner;
        var grid = Transform(observer).GridUid;
        var origin = _transform.GetMapCoordinates(observer);
        var reach = range * range;
        _candidates.Clear();
        foreach (var target in _factions.GetNearbyHostiles(observer, range))
        {
            if (_candidates.Count >= CandidateLimit)
                break;
            if (target == observer || TerminatingOrDeleted(target) || !(ruthless ? !_mobs.IsDead(target) : _mobs.IsAlive(target)) || _containers.IsEntityInContainer(target))
                continue;

            var position = _transform.GetMapCoordinates(target);
            var distance = Vector2.DistanceSquared(position.Position, origin.Position);
            if (position.MapId != origin.MapId || distance > reach)
                continue;

            if (Transform(target).GridUid != grid)
                distance += reach;
            else if (target == preferred && Visible(observer, target, range))
                return target;

            _candidates.Add((target, distance));
        }

        var count = _candidates.Count;
        if (count == 0)
            return null;

        _candidates.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
        var first = count > SightChecks ? ent.Comp.PerceptionCursor % count : 0;
        for (var i = 0; i < Math.Min(count, SightChecks); i++)
        {
            var target = _candidates[(first + i) % count].Uid;
            if (Visible(observer, target, range))
                return target;
        }

        ent.Comp.PerceptionCursor = first + SightChecks;
        return null;
    }

    private bool Visible(EntityUid observer, EntityUid target, float range)
    {
        return _examine.InRangeUnOccluded(observer, target, range);
    }
}
