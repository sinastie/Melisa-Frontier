using System.Numerics;
using Content.Server.Shuttles.Components;
using Content.Shared._Technovoid.RescueCar;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;

namespace Content.Server._Technovoid.RescueCar;

public sealed partial class RescueCarDriveSystem
{
    private const float AutoGrip = 1.5f;
    private const float Arrived = 3f;
    private const float HalfWidth = 3.5f;
    private const float RoadWidth = 6f;
    private const float RingLook = 300f;
    private const float SpotRoom = 16f;
    private const float SpotStep = 8f;
    private const int SpotTries = 40;
    private static readonly Angle TurnStep = Angle.FromDegrees(15);
    private static readonly TimeSpan PlotGap = TimeSpan.FromSeconds(0.12);
    private static readonly TimeSpan SpareTime = TimeSpan.FromSeconds(40);
    private static readonly (float Look, int Turns)[] Looks = [(90f, 9), (30f, 15), (10f, 25)];

    private List<Entity<MapGridComponent>> _grids = new();

    public void Halt(RescueCarComponent car)
    {
        car.Target = null;
        car.Berth = null;
        car.Auto = false;
        car.Berthing = false;
    }

    public Vector2 GetMiddle(Entity<RescueCarComponent> ent)
    {
        return Vector2.Transform(Comp<PhysicsComponent>(ent).LocalCenter, TransformSystem.GetWorldMatrix(ent));
    }

    public (Vector2 Centre, float Reach) GetRing(EntityUid grid)
    {
        var box = Comp<MapGridComponent>(grid).LocalAABB;
        return (Vector2.Transform(box.Center, TransformSystem.GetWorldMatrix(grid)), box.Size.Length() / 2f);
    }

    public static Angle GetNose(Vector2 way)
    {
        return new Angle(Math.Atan2(-way.X, way.Y));
    }

    public Vector2 FindRoom(EntityUid map, Vector2 here, Vector2 spot)
    {
        var step = spot == here ? Vector2.UnitY : (here - spot).Normalized();
        for (var i = 0; i < SpotTries; i++)
        {
            _grids.Clear();
            _maps.FindGridsIntersecting(map, Box2.CenteredAround(spot, new Vector2(SpotRoom)), ref _grids, includeMap: false);
            if (_grids.Count == 0)
                break;

            spot += step * SpotStep;
        }

        return spot;
    }

    public void Fly(Entity<RescueCarComponent> ent)
    {
        var car = ent.Comp;
        Halt(car);
        if (car.Goal == null && car.Spot == null)
            return;

        Depart(ent, false);
    }

    public void Berth(Entity<RescueCarComponent> ent)
    {
        var car = ent.Comp;
        Halt(car);
        if (car.Port is not { } port || car.Goal is not { } goal)
            return;

        if (FindBerth(ent, goal) is not { } berth)
        {
            Say(car, "rescue-car-dock-none");
            return;
        }

        var (there, side) = TransformSystem.GetWorldPositionRotation(berth);
        var off = TransformSystem.GetWorldPosition(port) - there;
        var ahead = Vector2.Dot(off, side.ToWorldVec());
        Say(car, "rescue-car-dock-start");
        if (ahead > 1f && off.LengthSquared() < ahead * ahead * 2f)
        {
            car.Held = GetWish(car, out _) != Vector2.Zero;
            StartApproach(car, port, berth);
            return;
        }

        car.Berth = berth;
        Depart(ent, true);
    }

    public bool TryGetAim(Entity<RescueCarComponent> ent, out Vector2 aim)
    {
        aim = default;
        var car = ent.Comp;
        if (car.Spot is { } spot)
        {
            aim = spot;
            return true;
        }

        if (car.Goal is not { } goal || TerminatingOrDeleted(goal) || Transform(goal).MapUid != car.Chart)
            return false;

        if (!IsBerth(ent, car.Berth))
            car.Berth = FindBerth(ent, goal);

        if (car.Berth is { } berth)
        {
            aim = GetEntry(ent, goal, berth);
            return true;
        }

        var (centre, reach) = GetRing(goal);
        var off = GetMiddle(ent) - centre;
        aim = centre + (off == Vector2.Zero ? Vector2.UnitY : off.Normalized()) * (reach + car.Clearance);
        return true;
    }

    private void Depart(Entity<RescueCarComponent> ent, bool berthing)
    {
        var car = ent.Comp;
        if (!TryGetAim(ent, out var aim))
            return;

        car.Auto = true;
        car.Berthing = berthing;
        car.Held = GetWish(car, out _) != Vector2.Zero;
        car.NextPlot = TimeSpan.Zero;
        car.GiveUp = _timing.CurTime + SpareTime + TimeSpan.FromSeconds((aim - GetMiddle(ent)).Length() * 2f / car.Boost);
    }

    private bool Steer(Entity<RescueCarComponent> ent, PhysicsComponent body, TransformComponent xform, Angle rotation, out Vector2 goal)
    {
        goal = Vector2.Zero;
        var car = ent.Comp;
        if (xform.MapUid is not { } map || map != car.Chart || !TryGetAim(ent, out var aim))
        {
            Halt(car);
            return false;
        }

        var here = TransformSystem.GetWorldPosition(xform) + rotation.RotateVec(body.LocalCenter);
        var far = (aim - here).Length();
        if (far < Arrived)
        {
            var berthing = car.Berthing;
            var berth = car.Berth;
            Halt(car);
            if (berthing && berth is { } target && car.Port is { } port)
                StartApproach(car, port, target);
            else if (berthing)
                Say(car, "rescue-car-dock-none");

            return false;
        }

        if (_timing.CurTime >= car.NextPlot)
        {
            car.NextPlot = _timing.CurTime + PlotGap;
            if (_timing.CurTime > car.GiveUp || !Plot(ent, map, here, aim, far))
            {
                Halt(car);
                Say(car, "rescue-car-nav-blocked");
                return false;
            }
        }

        var gap = Angle.ShortestDistance(rotation, GetNose(car.Way)).Theta;
        goal = car.Way * MathF.Min(car.Pace, far * 0.5f + 1f) * MathF.Max(0.15f, (float) Math.Cos(gap));
        return true;
    }

    private bool Plot(Entity<RescueCarComponent> ent, EntityUid map, Vector2 here, Vector2 aim, float far)
    {
        var car = ent.Comp;
        var want = Skirt(ent, map, here, aim, far);
        for (var i = 0; i < Looks.Length; i++)
        {
            var (look, turns) = Looks[i];
            for (var turn = 0; turn < turns; turn++)
            {
                var side = turn % 2 == 0 ? -car.Lean : car.Lean;
                var way = new Angle(TurnStep.Theta * side * ((turn + 1) / 2)).RotateVec(want);
                if (!IsOpen(ent, map, here, way, MathF.Min(look, far), HalfWidth))
                    continue;

                if (turn > 0)
                    car.Lean = side;

                car.Way = way;
                car.Pace = i switch
                {
                    0 => turn == 0 ? car.Boost : car.Speed,
                    1 => car.Speed,
                    _ => LeaveSpeed,
                };
                return true;
            }
        }

        return false;
    }

    private Vector2 Skirt(Entity<RescueCarComponent> ent, EntityUid map, Vector2 here, Vector2 aim, float far)
    {
        var way = (aim - here) / far;
        if (IsOpen(ent, map, here, way, MathF.Min(far, RingLook), RoadWidth))
            return way;

        var best = float.MaxValue;
        var turned = way;
        foreach (var grid in _grids)
        {
            if (grid.Owner == ent.Owner)
                continue;

            var (centre, reach) = GetRing(grid);
            reach += ent.Comp.Clearance / 2f;
            var to = centre - here;
            var gap = to.Length();
            var along = Vector2.Dot(to, way);
            if (along <= 0f || along - reach >= best || gap < 0.1f || (aim - centre).Length() < reach)
                continue;

            best = along - reach;
            var side = way.X * to.Y - way.Y * to.X > 0f ? -1 : 1;
            var bend = gap <= reach ? MathHelper.PiOver2 + 0.35 : Math.Asin(reach / gap);
            turned = new Angle(bend * side).RotateVec(to / gap);
        }

        return turned;
    }

    private bool IsOpen(EntityUid car, EntityUid map, Vector2 here, Vector2 way, float look, float half)
    {
        var box = new Box2(here.X - half, here.Y, here.X + half, here.Y + look);
        _grids.Clear();
        _maps.FindGridsIntersecting(map, new Box2Rotated(box, GetNose(way), here), ref _grids, includeMap: false);
        foreach (var grid in _grids)
        {
            if (grid.Owner != car)
                return false;
        }

        return true;
    }

    private bool IsBerth(Entity<RescueCarComponent> ent, EntityUid? berth)
    {
        return berth is { } port
               && !TerminatingOrDeleted(port)
               && Transform(port).GridUid == ent.Comp.Goal
               && TryComp(ent.Comp.Port, out DockingComponent? ours)
               && TryComp(port, out DockingComponent? theirs)
               && IsFree(ent, ours, (port, theirs), Transform(port));
    }

    private EntityUid? FindBerth(Entity<RescueCarComponent> ent, EntityUid goal)
    {
        if (!TryComp(ent.Comp.Port, out DockingComponent? ours))
            return null;

        EntityUid? best = null;
        var least = float.MaxValue;
        var here = GetMiddle(ent);
        foreach (var dock in _docking.GetDocks(goal))
        {
            if (!IsFree(ent, ours, dock, Transform(dock)))
                continue;

            var far = (GetEntry(ent, goal, dock) - here).Length();
            if (far >= least)
                continue;

            least = far;
            best = dock;
        }

        return best;
    }

    private Vector2 GetEntry(Entity<RescueCarComponent> ent, EntityUid goal, EntityUid berth)
    {
        var (centre, reach) = GetRing(goal);
        var (there, side) = TransformSystem.GetWorldPositionRotation(berth);
        var outward = side.ToWorldVec();
        var off = there - centre;
        var along = Vector2.Dot(off, outward);
        reach += ent.Comp.Clearance;
        return there + outward * (MathF.Sqrt(MathF.Max(0f, along * along + reach * reach - off.LengthSquared())) - along);
    }
}
