using System.Numerics;
using Content.Shared._Technovoid.Breach;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics;
using Robust.Shared.Physics.Events;

namespace Content.Server._Technovoid.Breach;

public sealed partial class BreachSystem
{
    private const string WholeFixture = "fix1";

    private void OnStartup(Entity<TechnovoidBreachComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.Open)
            ent.Comp.Solid = BreachShape.Solid(ent.Comp.Holes);
    }

    private void OnExamined(Entity<TechnovoidBreachComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(ent.Comp.Open ? "breach-examine-open" : "breach-examine-marks"));
    }

    private void OnInteractUsing(Entity<TechnovoidBreachComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tool.HasQuality(args.Used, Welding))
            return;

        var size = 0f;
        foreach (var hole in ent.Comp.Holes)
        {
            if (!hole.Has(BreachFlags.Skin))
                size += MathF.Min(1f, hole.Radius);
        }

        args.Handled = _tool.UseTool(args.Used, args.User, ent, 2f + MathF.Min(8f, size * 5f), Welding, new BreachPatchDoAfterEvent(), 2f + MathF.Min(8f, size * 6f));
    }

    private void OnPatched(Entity<TechnovoidBreachComponent> ent, ref BreachPatchDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("breach-patched"), ent, args.User);
        Patch(ent);
    }

    public void Patch(Entity<TechnovoidBreachComponent> ent)
    {
        if (ent.Comp.Open)
        {
            Shape(ent, ulong.MaxValue);
            _occluder.SetEnabled(ent, true);
            if (_airtights.TryComp(ent, out var airtight))
                _airtight.SetAirblocked((ent.Owner, airtight), true);
        }

        if (TryComp<DamageableComponent>(ent, out var damageable))
            Wear(ent, damageable, _destructible.DestroyedAt(ent).Float() * PatchedShare);

        RemCompDeferred<TechnovoidBreachComponent>(ent);
    }

    private void Open(EntityUid uid, TechnovoidBreachComponent breach)
    {
        Shape(uid, breach.Solid);
        if (64 - BitOperations.PopCount(breach.Solid) >= SightCells)
            _occluder.SetEnabled(uid, false);

        if (_airtights.TryComp(uid, out var airtight))
            _airtight.SetAirblocked((uid, airtight), false);

        if (breach.Open)
            return;

        breach.Open = true;
        Dirty(uid, breach);
    }

    private void Shape(EntityUid uid, ulong solid)
    {
        if (!TryComp<FixturesComponent>(uid, out var fixtures) || !TryComp<PhysicsComponent>(uid, out var body) || fixtures.FixtureCount == 0)
            return;

        Fixture? sample = null;
        var old = new List<string>();
        foreach (var (id, fixture) in fixtures.Fixtures)
        {
            sample ??= fixture;
            old.Add(id);
        }

        var version = 0;
        foreach (var id in old)
        {
            if (id.StartsWith("breach") && int.TryParse(id.AsSpan(6, 1), out var number))
                version = (number + 1) % 10;
        }

        var xform = Transform(uid);
        foreach (var id in old)
            _fixtures.DestroyFixture(uid, id, false, body, fixtures, xform);

        var index = 0;
        foreach (var box in Boxes(solid))
        {
            var shape = new PolygonShape();
            shape.SetAsBox(box);
            _fixtures.TryCreateFixture(uid, shape, solid == ulong.MaxValue ? WholeFixture : $"breach{version}_{index++}", sample!.Density, sample.Hard,
                sample.CollisionLayer, sample.CollisionMask, sample.Friction, sample.Restitution, false, fixtures, body, xform);
        }

        _fixtures.FixtureUpdate(uid, manager: fixtures, body: body);
        var changed = new CollisionLayerChangeEvent((uid, body));
        RaiseLocalEvent(ref changed);
    }

    private static List<Box2> Boxes(ulong solid)
    {
        const int size = BreachShape.Cells;
        var boxes = new List<Box2>();
        for (var row = 0; row < size; row++)
        {
            for (var column = 0; column < size; column++)
            {
                if (!Filled(solid, column, row, 1))
                    continue;

                var wide = 1;
                while (column + wide < size && Filled(solid, column + wide, row, 1))
                    wide++;

                var high = 1;
                while (row + high < size && Filled(solid, column, row + high, wide))
                    high++;

                for (var y = row; y < row + high; y++)
                {
                    for (var x = column; x < column + wide; x++)
                        solid &= ~(1UL << (y * size + x));
                }

                boxes.Add(new Box2(
                    column / (float) size - 0.5f,
                    row / (float) size - 0.5f,
                    (column + wide) / (float) size - 0.5f,
                    (row + high) / (float) size - 0.5f));
            }
        }

        return boxes;
    }

    private static bool Filled(ulong solid, int column, int row, int wide)
    {
        for (var x = column; x < column + wide; x++)
        {
            if ((solid & (1UL << (row * BreachShape.Cells + x))) == 0)
                return false;
        }

        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _breaks = BreaksPerTick;
        _marks = MarksPerTick;
        for (var i = _centers.Count - 1; i >= 0; i--)
        {
            if (_timing.CurTime - _centers[i].Time > Memory)
                _centers.RemoveAt(i);
        }

        if (_opened.Count > 0)
        {
            foreach (var uid in _opened)
            {
                if (!Gone(uid) && _breaches.TryComp(uid, out var opened))
                    Open(uid, opened);
            }

            _opened.Clear();
        }

        _breath += frameTime;
        if (_breath < BreathInterval)
            return;

        _breath = 0f;
        var query = EntityQueryEnumerator<TechnovoidBreachComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var breach, out var xform))
        {
            if (!breach.Open)
                continue;

            var flow = Breathe(breach, xform);
            if (Vector2.DistanceSquared(flow, breach.Flow) < 0.0025f)
                continue;

            breach.Flow = flow;
            Dirty(uid, breach);
        }
    }

    private Vector2 Breathe(TechnovoidBreachComponent breach, TransformComponent xform)
    {
        if (xform.GridUid is not { } gridUid || !_grids.TryComp(gridUid, out var grid))
            return Vector2.Zero;

        var way = Vector2.Zero;
        foreach (var hole in breach.Holes)
        {
            if (hole.Cuts)
                way = hole.Direction;
        }

        if (way == Vector2.Zero)
            return Vector2.Zero;

        var axis = MathF.Abs(way.X) > MathF.Abs(way.Y) ? new Vector2(MathF.Sign(way.X), 0f) : new Vector2(0f, MathF.Sign(way.Y));
        var step = Whole(xform.LocalRotation.RotateVec(axis));
        var tile = _maps.TileIndicesFor(gridUid, grid, xform.Coordinates);
        var ahead = Pressure(gridUid, grid, xform.MapUid, tile, step);
        var behind = Pressure(gridUid, grid, xform.MapUid, tile, -step);
        var low = MathF.Min(ahead, behind);
        var high = MathF.Max(ahead, behind);
        if (low > LowPressure || high < HighPressure)
            return Vector2.Zero;

        var power = MathF.Ceiling(MathF.Min(1f, high / FullPressure) * 10f) / 10f;
        return axis * (ahead < behind ? power : -power);
    }

    private float Pressure(EntityUid gridUid, MapGridComponent grid, EntityUid? map, Vector2i tile, Vector2i step)
    {
        for (var i = 1; i <= 3; i++)
        {
            if (TryWall(gridUid, grid, tile + step * i, out _))
                continue;

            return _atmosphere.GetTileMixture(gridUid, map, tile + step * i)?.Pressure ?? 0f;
        }

        return 0f;
    }
}
