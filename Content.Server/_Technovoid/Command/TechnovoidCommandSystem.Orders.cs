using System.Linq;
using System.Numerics;
using Content.Server._Technovoid.NPC.Combat;
using Content.Shared._Technovoid.Command;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._Technovoid.Command;

public sealed partial class TechnovoidCommandSystem
{
    private const float Spacing = 1f;
    private const int LineWidth = 8;
    private const int FloodLimit = 900;
    private static readonly Vector2i[] Sides = { new(1, 0), new(0, 1), new(-1, 0), new(0, -1) };

    public void Order(List<EntityUid> uids, CommandOrder order, CommandForm form = CommandForm.Crowd, EntityCoordinates? place = null,
        EntityCoordinates? end = null, EntityUid? target = null, List<EntityUid>? against = null, bool queue = false)
    {
        var units = Muster(uids.Where(uid => uid != target));
        if (units.Count == 0)
            return;

        switch (order)
        {
            case CommandOrder.Hold:
                Spread(units, new CommandedStep(++_steps, order), null, false);
                break;
            case CommandOrder.Versus:
                Pit(units, against ?? new List<EntityUid>());
                break;
            case CommandOrder.Attack or CommandOrder.Guard or CommandOrder.Follow when target is { } other:
                Attach(units, order, other, queue);
                break;
            case CommandOrder.Go or CommandOrder.Storm or CommandOrder.Guard when place is { } spot:
                March(units, order, form, spot, end, queue);
                break;
            case CommandOrder.Patrol when place is { } point:
                Patrol(units, form, point, queue);
                break;
        }
    }

    private List<Entity<TechnovoidCommandedComponent>> Muster(IEnumerable<EntityUid> uids)
    {
        var units = new List<Entity<TechnovoidCommandedComponent>>();
        foreach (var uid in uids)
        {
            if (_commanded.Take(uid) is { } commanded)
                units.Add((uid, commanded));
        }

        return units;
    }

    private void Spread(List<Entity<TechnovoidCommandedComponent>> units, CommandedStep step, List<EntityCoordinates>? spots, bool queue)
    {
        for (var i = 0; i < units.Count; i++)
        {
            _commanded.Give(units[i], new CommandedTask(step) { Spot = spots?[i] }, queue);
        }
    }

    private void Pit(List<Entity<TechnovoidCommandedComponent>> units, List<EntityUid> against)
    {
        var step = new CommandedStep(++_steps, CommandOrder.Versus);
        var own = units.Select(unit => unit.Owner).ToHashSet();
        var foes = against.Where(uid => !own.Contains(uid)).ToList();
        if (foes.Count == 0)
        {
            if (own.Count > 1)
                Set(units, step, own);
            return;
        }

        Set(units, step, foes);
        Set(Muster(foes), step, own);
    }

    private void Set(List<Entity<TechnovoidCommandedComponent>> units, CommandedStep step, IReadOnlyCollection<EntityUid> foes)
    {
        foreach (var unit in units)
        {
            _commanded.Give(unit, new CommandedTask(step), false);
            unit.Comp.Foes.UnionWith(foes);
            unit.Comp.Foes.Remove(unit);
        }
    }

    private void Attach(List<Entity<TechnovoidCommandedComponent>> units, CommandOrder order, EntityUid target, bool queue)
    {
        if (TerminatingOrDeleted(target) || Transform(target).MapID != Transform(units[0]).MapID)
            return;

        if (order == CommandOrder.Guard)
            _commanded.Alert(target);

        var step = new CommandedStep(++_steps, order) { Target = target };
        var slots = Slots(units.Count + 1, Vector2.UnitX, order == CommandOrder.Guard ? CommandForm.Ring : CommandForm.Crowd);
        for (var i = 0; i < units.Count; i++)
        {
            _commanded.Give(units[i], new CommandedTask(step) { Offset = slots[i + 1] * 1.35f }, queue);
        }
    }

    private void March(List<Entity<TechnovoidCommandedComponent>> units, CommandOrder order, CommandForm form, EntityCoordinates place,
        EntityCoordinates? end, bool queue)
    {
        var frame = place.EntityId;
        var step = new CommandedStep(++_steps, order);
        step.Points.Add(place);
        if (end is { } tail && _transform.WithEntityId(tail, frame).Position is var far && Vector2.Distance(far, place.Position) > 0.5f)
        {
            step.Points.Add(new EntityCoordinates(frame, far));
            Spread(units, step, Deal(units, frame, Settle(units[0], frame, (place.Position + far) / 2f, Along(units.Count, place.Position, far)), queue), queue);
            return;
        }

        var heading = place.Position - Origin(units, frame, queue);
        var shape = order == CommandOrder.Guard ? CommandForm.Ring : form;
        var wanted = Slots(units.Count, heading, shape).Select(slot => place.Position + slot).ToList();
        Spread(units, step, Deal(units, frame, Settle(units[0], frame, place.Position, wanted), queue), queue);
    }

    private void Patrol(List<Entity<TechnovoidCommandedComponent>> units, CommandForm form, EntityCoordinates place, bool queue)
    {
        var frame = place.EntityId;
        var heading = place.Position - Origin(units, frame, queue);
        var wanted = Slots(units.Count, heading, form).Select(slot => place.Position + slot).ToList();
        var spots = Deal(units, frame, Settle(units[0], frame, place.Position, wanted), queue);
        if (queue && units[0].Comp.Queue.FirstOrDefault()?.Step is { Order: CommandOrder.Patrol } route &&
            units.All(unit => unit.Comp.Queue.FirstOrDefault()?.Step == route))
        {
            route.Points.Add(place);
            for (var i = 0; i < units.Count; i++)
            {
                units[i].Comp.Queue[0].Legs.Add(spots[i]);
            }

            return;
        }

        var step = new CommandedStep(++_steps, CommandOrder.Patrol);
        step.Points.Add(new EntityCoordinates(frame, Origin(units, frame, false)));
        step.Points.Add(place);
        for (var i = 0; i < units.Count; i++)
        {
            var task = new CommandedTask(step) { Leg = 1 };
            task.Legs.Add(Transform(units[i]).Coordinates);
            task.Legs.Add(spots[i]);
            _commanded.Give(units[i], task, false);
        }
    }

    private Vector2 Origin(List<Entity<TechnovoidCommandedComponent>> units, EntityUid frame, bool queue)
    {
        var sum = Vector2.Zero;
        foreach (var unit in units)
        {
            sum += Stand(unit, frame, queue);
        }

        return sum / units.Count;
    }

    private Vector2 Stand(Entity<TechnovoidCommandedComponent> unit, EntityUid frame, bool queue)
    {
        var last = queue && unit.Comp.Queue.Count > 0 ? unit.Comp.Queue[^1] : null;
        if (last?.Spot is { } spot && spot.IsValid(EntityManager))
            return _transform.WithEntityId(spot, frame).Position;

        return _transform.ToCoordinates(frame, _transform.GetMapCoordinates(unit)).Position;
    }

    private static List<Vector2> Slots(int count, Vector2 heading, CommandForm form)
    {
        var turn = heading.LengthSquared() > 0.01f ? heading.ToAngle() : Angle.Zero;
        var slots = new List<Vector2>(count);
        for (var i = 0; i < count; i++)
        {
            slots.Add(turn.RotateVec(Slot(i, count, form)));
        }

        return slots;
    }

    private static Vector2 Slot(int index, int count, CommandForm form)
    {
        switch (form)
        {
            case CommandForm.Ring when count > 2:
                return new Angle(MathHelper.TwoPi * index / count).ToVec() * MathF.Max(1.25f, count * Spacing / MathHelper.TwoPi);
            case CommandForm.Line:
                var width = Math.Min(count, LineWidth);
                var row = index / width;
                var filled = Math.Min(width, count - row * width);
                return new Vector2(-row, index % width - (filled - 1) / 2f) * Spacing;
            case CommandForm.Wedge:
                var back = (index + 1) / 2;
                return new Vector2(-back, index % 2 == 0 ? -back : back) * Spacing;
            default:
                return new Angle(index * 2.39996).ToVec() * (0.75f * MathF.Sqrt(index));
        }
    }

    private static List<Vector2> Along(int count, Vector2 from, Vector2 to)
    {
        var length = Vector2.Distance(from, to);
        var along = (to - from) / length;
        var side = new Vector2(-along.Y, along.X);
        var width = Math.Clamp((int) (length / Spacing) + 1, 1, count);
        var spots = new List<Vector2>(count);
        for (var i = 0; i < count; i++)
        {
            var row = i / width;
            var filled = Math.Min(width, count - row * width);
            var share = filled > 1 ? i % width / (filled - 1f) : 0.5f;
            spots.Add(from + along * (length * share) + side * (row * Spacing));
        }

        return spots;
    }

    private List<Vector2> Settle(Entity<TechnovoidCommandedComponent> scout, EntityUid frame, Vector2 center, List<Vector2> wanted)
    {
        if (!TryComp<MapGridComponent>(frame, out var grid) || !TryComp<TechnovoidAiComponent>(scout, out var ai))
            return wanted;

        var room = Flood((scout.Owner, ai), (frame, grid), center, wanted.Max(spot => Vector2.Distance(spot, center)) + 2f);
        if (room.Count == 0)
            return wanted;

        var settled = new List<Vector2>(wanted.Count);
        foreach (var spot in wanted)
        {
            if (room.Count == 0)
            {
                settled.Add(settled[0]);
                continue;
            }

            settled.Add(Nearest(room, spot));
        }

        return settled;
    }

    private List<Vector2> Flood(Entity<TechnovoidAiComponent> scout, Entity<MapGridComponent> grid, Vector2 center, float radius)
    {
        var cells = new List<Vector2>();
        var seen = new HashSet<Vector2i>();
        var open = new Queue<Vector2>();
        for (var ring = 0; ring <= 2 && open.Count == 0; ring++)
        {
            for (var x = -ring; x <= ring; x++)
            {
                for (var y = -ring; y <= ring; y++)
                {
                    if (_navigation.GetFreeSpot(scout, grid, grid.Comp, center + new Vector2(x, y)) is { } free && seen.Add(free.Floored()))
                        open.Enqueue(free);
                }
            }
        }

        while (open.TryDequeue(out var cell) && cells.Count < FloodLimit)
        {
            cells.Add(cell);
            foreach (var side in Sides)
            {
                if (Vector2.Distance(cell + side, center) <= radius && seen.Add((cell + side).Floored()) &&
                    _navigation.GetFreeSpot(scout, grid, grid.Comp, cell + side) is { } next)
                    open.Enqueue(next);
            }
        }

        return cells;
    }

    private List<EntityCoordinates> Deal(List<Entity<TechnovoidCommandedComponent>> units, EntityUid frame, List<Vector2> spots, bool queue)
    {
        var left = spots.ToList();
        return units.Select(unit => new EntityCoordinates(frame, Nearest(left, Stand(unit, frame, queue)))).ToList();
    }

    private static Vector2 Nearest(List<Vector2> spots, Vector2 to)
    {
        var best = 0;
        for (var i = 1; i < spots.Count; i++)
        {
            if (Vector2.DistanceSquared(spots[i], to) < Vector2.DistanceSquared(spots[best], to))
                best = i;
        }

        var spot = spots[best];
        spots.RemoveAt(best);
        return spot;
    }
}
