using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Shared._LuaM.Fluids;
using Content.Shared.Fluids.Components;

namespace Content.Client._Technovoid.Fluids.Liquid;

public sealed partial class LiquidSystem
{
    private const float MaxShown = 1.25f;
    private const float DryingStep = 0.035f;
    private const float FreshRange = 8f;
    private const float FreshTime = 1f;
    private const float SourceReach = 1.1f;
    private const float Edge = 0.06f;
    private const float SpreadRate = 0.9f;

    private readonly Dictionary<EntityUid, LiquidPool> _pools = new();
    private readonly Dictionary<LiquidSpot, LiquidPool> _spots = new();
    private readonly List<EntityUid> _dried = new();

    public Dictionary<EntityUid, LiquidPool> Pools => _pools;

    public bool TryGetPool(EntityUid frame, Vector2i tile, [NotNullWhen(true)] out LiquidPool? pool)
    {
        return _spots.TryGetValue(new LiquidSpot(frame, tile), out pool);
    }

    public void SetPuddle(Entity<PuddleComponent> ent, float volume, Color color)
    {
        var uid = ent.Owner;
        if (!_pools.TryGetValue(uid, out var pool))
        {
            pool = new LiquidPool { Seed = (uint) uid.GetHashCode() * 2654435761u };
            var seed = pool.Seed;
            for (var i = 0; i < LiquidPool.LobeCount; i++)
            {
                var angle = MathF.Tau * i / LiquidPool.LobeCount + (Noise(ref seed) - 0.5f) * 1.1f;
                var far = MathF.Pow(Noise(ref seed), 1.6f);
                pool.Lobes[i] = new Vector4(Direction(angle) * (0.35f + 0.85f * far), 0.52f - 0.26f * far + 0.12f * Noise(ref seed),
                    0.55f * Noise(ref seed));
            }

            for (var i = 0; i < LiquidPool.BeadCount; i++)
            {
                pool.Beads[i] = new Vector4(Direction(MathF.Tau * Noise(ref seed)) * (1.12f + 0.4f * Noise(ref seed)),
                    0.022f + 0.04f * Noise(ref seed), 0.2f + 0.7f * Noise(ref seed));
            }

            _pools[uid] = pool;
        }

        var before = pool.Volume;
        var drying = pool.Material.Drying;
        pool.Fallback = color;
        pool.Solution = ent.Comp.SolutionName;
        pool.Gone = false;
        Blend(uid, pool);
        pool.Volume = volume;
        if (volume >= before)
        {
            var share = volume > 0f ? (volume - before) / volume : 0f;
            pool.Held = MathF.Max(pool.Held, volume);
            pool.Dry *= 1f - share;
            if (pool.Placed && share > 0f && FindBleeder(pool) is { } source)
                pool.Origin += (source - pool.Origin) * share;
        }
        else if (pool.Material.Drying < 0.5f || before - volume > DryingStep * Math.Max(1, pool.Reagents))
        {
            pool.Held *= volume / before;
            if (pool.Placed && volume < 0.5f && before - volume > 0.1f)
                Wipe(pool);
        }

        if (pool.Placed && before > 0f && pool.Material.Drying < drying - 0.25f)
            Wipe(pool);
    }

    private void OnPuddleShutdown(Entity<PuddleComponent> ent, ref ComponentShutdown args)
    {
        if (!_pools.TryGetValue(ent, out var pool))
            return;

        if (pool.Placed && pool.Volume > DryingStep * Math.Max(1, pool.Reagents))
            Wipe(pool);

        pool.Gone = true;
        pool.Volume = 0f;
    }

    private void UpdatePools(float delta)
    {
        foreach (var (uid, pool) in _pools)
        {
            if (!pool.Gone)
                Place(uid, pool);
        }

        _spots.Clear();
        _dried.Clear();
        var blend = 1f - MathF.Exp(-2.4f * delta);
        var spread = 1f - MathF.Exp(-SpreadRate * delta);
        foreach (var (uid, pool) in _pools)
        {
            var target = pool.Gone ? 0f : ShownOf(pool);
            pool.Shown += (target - pool.Shown) * (target > pool.Shown ? spread : blend);
            if (pool.Gone && (pool.Shown < 0.01f || !pool.Active))
            {
                _dried.Add(uid);
                continue;
            }

            if (!pool.Active)
                continue;

            if (!pool.Gone)
            {
                if (pool.Reagents == 0 && Clock >= pool.NextLook)
                    Blend(uid, pool);

                Dry(uid, pool, delta, blend);
            }

            var shown = MathF.Max(0f, pool.Shown);
            pool.Radius = (0.06f + 0.5f * MathF.Pow(MathF.Min(1.2f, shown), 0.75f))
                * MathF.Min(1f, shown / 0.03f)
                * (0.35f + 0.65f * pool.Fade);
            pool.Position = pool.Origin + (Center(pool.Tile) - pool.Origin) * MathF.Min(1f, shown / 0.95f);
            _spots[new LiquidSpot(pool.Frame, pool.Tile)] = pool;
        }

        foreach (var uid in _dried)
            _pools.Remove(uid);
    }

    private float ShownOf(LiquidPool pool)
    {
        return MathF.Min(MaxShown, pool.Held * (1f + (_blood - 1f) * pool.Blood));
    }

    private void Dry(EntityUid uid, LiquidPool pool, float delta, float blend)
    {
        var target = 0f;
        var fade = 1f;
        if (pool.Material.Drying > 0f && pool.Held > 0f)
        {
            var left = Math.Clamp(pool.Volume / pool.Held, 0f, 1f);
            var wait = 0f;
            if (TryComp<PuddleDryingComponent>(uid, out var drying) && drying.Delay > TimeSpan.Zero)
                wait = 1f - (float) Math.Clamp((drying.DryingStart - _timing.CurTime) / drying.Delay, 0.0, 1.0);

            target = pool.Material.Drying * Math.Clamp(0.3f * wait + 1.1f * (1f - left), 0f, 1f);
            fade = pool.Material.Drying < 0.5f ? 1f : MathF.Min(1f, left * 4f);
        }

        pool.Dry += (target - pool.Dry) * (1f - MathF.Exp(-1.5f * delta));
        pool.Fade += (fade - pool.Fade) * blend;
    }

    private void Place(EntityUid uid, LiquidPool pool)
    {
        if (!_xforms.TryComp(uid, out var xform) || xform.GridUid is not { } grid)
        {
            pool.Active = false;
            pool.Placed = false;
            return;
        }

        var local = xform.ParentUid == grid
            ? xform.LocalPosition
            : Vector2.Transform(_transforms.GetWorldPosition(xform), _transforms.GetInvWorldMatrix(grid));
        var tile = local.Floored();
        pool.Active = true;
        if (pool.Placed && pool.Frame == grid && pool.Tile == tile)
            return;

        pool.Frame = grid;
        pool.Tile = tile;
        pool.Placed = true;
        pool.Origin = FindBleeder(pool) ?? FindOverflow(pool) ?? Center(tile);
        pool.Position = pool.Origin;
        var fresh = _calm > FreshTime
            && xform.MapID == _map
            && Vector2.DistanceSquared(_transforms.GetWorldPosition(xform), _center) < FreshRange * FreshRange;
        pool.Shown = fresh ? 0f : ShownOf(pool);
        if (fresh && pool.Volume > 0.4f && CellAt(grid, tile) == LiquidCell.Floor)
            Splash(new LiquidSource(grid, pool.Origin, Vector2.Zero, 0f, pool.Material), pool.Volume);
    }

    private Vector2? FindBleeder(LiquidPool pool)
    {
        var center = Center(pool.Tile);
        var nearest = SourceReach * SourceReach;
        Vector2? found = null;
        foreach (var (frame, feet) in _bleeders)
        {
            var distance = Vector2.DistanceSquared(feet, center);
            if (frame != pool.Frame || distance > nearest)
                continue;

            nearest = distance;
            found = Inside(pool.Tile, feet);
        }

        return found;
    }

    private Vector2? FindOverflow(LiquidPool pool)
    {
        LiquidPool? largest = null;
        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                if (x == 0 == (y == 0)
                    || !TryGetPool(pool.Frame, pool.Tile + new Vector2i(x, y), out var other)
                    || other.Shown < 0.6f
                    || largest != null && largest.Shown >= other.Shown)
                    continue;

                largest = other;
            }
        }

        return largest == null ? null : Inside(pool.Tile, largest.Position);
    }

    private void Wipe(LiquidPool pool)
    {
        foreach (var stain in _stains)
        {
            if (stain.Frame == pool.Frame && !stain.Wall && stain.Position.Floored() == pool.Tile)
                stain.Life = MathF.Min(stain.Life, stain.Age + 0.02f);
        }
    }

    private static Vector2 Center(Vector2i tile)
    {
        return new Vector2(tile.X + 0.5f, tile.Y + 0.5f);
    }

    private static Vector2 Inside(Vector2i tile, Vector2 spot)
    {
        return new Vector2(
            Math.Clamp(spot.X, tile.X + Edge, tile.X + 1f - Edge),
            Math.Clamp(spot.Y, tile.Y + Edge, tile.Y + 1f - Edge));
    }

    public static float Noise(ref uint seed)
    {
        seed = seed * 1664525u + 1013904223u;
        return (seed >> 8) / 16777216f;
    }
}
