using System.Linq;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.Piping.Unary.Components;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Doors.Components;
using Content.Shared.Fluids.Components;
using Content.Shared.Light.Components;
using Content.Shared.Tools.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;

namespace Content.Server._Technovoid.Diseases;

public sealed partial class StrainSystem
{
    [Dependency] private WeldableSystem _welds = default!;

    private const float MostFavor = 6f;
    private const float ShutDoor = 0.25f;
    private const float PatchSize = 2.5f;
    private const float ClimbFrom = 0.6f;
    private const float VentsPerMinute = 0.12f;
    private const float SoleChance = 0.03f;
    private const int HopRange = 4;
    private const int HopTries = 6;
    private static readonly TimeSpan SoleTime = TimeSpan.FromSeconds(40);

    private readonly Dictionary<Vector2i, StrainGround> _ground = new();
    private StrainColony? _groundOf;

    private StrainGround Survey(Entity<MapGridComponent> ship, StrainColony colony, Vector2i spot)
    {
        if (_groundOf != colony)
        {
            _ground.Clear();
            _groundOf = colony;
        }

        if (_ground.TryGetValue(spot, out var ground))
            return ground;

        ground = CanTake(ship, colony.Strain, spot, out var wall)
            ? new StrainGround(true, wall, GetFavor(ship, colony, spot))
            : default;
        _ground[spot] = ground;
        return ground;
    }

    private float GetFavor(Entity<MapGridComponent> ship, StrainColony colony, Vector2i spot)
    {
        var strain = colony.Strain;
        var favor = strain.Plain;
        var shut = false;
        var anchored = _map.GetAnchoredEntities(ship.Owner, ship.Comp, spot);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<DoorComponent>(uid))
            {
                shut |= TryComp<AirtightComponent>(uid, out var tight) && tight.AirBlocked;
                favor = Prefer(strain, StrainPlace.Door, favor);
            }
            else if (HasComp<CableComponent>(uid))
                favor = Prefer(strain, StrainPlace.Cable, favor);
            else if (HasComp<PuddleComponent>(uid))
                favor = Prefer(strain, StrainPlace.Puddle, favor);
            else if (HasComp<GasVentPumpComponent>(uid) || HasComp<GasVentScrubberComponent>(uid))
                favor = Prefer(strain, StrainPlace.Vent, favor);
            else if (HasComp<ApcPowerReceiverComponent>(uid))
                favor = Prefer(strain, StrainPlace.Machine, favor);
        }

        if (strain.Likes.ContainsKey(StrainPlace.Wall) && Sides.Any(side => IsWall(ship, spot + side)))
            favor = Prefer(strain, StrainPlace.Wall, favor);

        if (strain.Likes.ContainsKey(StrainPlace.Bare) && IsBare(ship, spot))
            favor = Prefer(strain, StrainPlace.Bare, favor);

        if (strain.Likes.ContainsKey(StrainPlace.Dark) && !IsLit(_map.GridTileToLocal(ship, ship.Comp, spot)))
            favor = Prefer(strain, StrainPlace.Dark, favor);

        if (strain.Likes.ContainsKey(StrainPlace.Corner) && Sides.Count(side => IsWall(ship, spot + side)) > 1)
            favor = Prefer(strain, StrainPlace.Corner, favor);

        if (strain.Likes.ContainsKey(StrainPlace.Lamp) && _lookup.GetEntitiesInRange<PoweredLightComponent>(_map.GridTileToLocal(ship, ship.Comp, spot), 2f).Count > 0)
            favor = Prefer(strain, StrainPlace.Lamp, favor);

        if (strain.Likes.ContainsKey(StrainPlace.Helm) && IsNearHelm(ship, spot))
            favor = Prefer(strain, StrainPlace.Helm, favor);

        if (shut && !strain.Likes.ContainsKey(StrainPlace.Door))
            favor *= ShutDoor;

        return favor * (0.2f + 1.6f * GetPatch(spot, colony.Seed));
    }

    private static float Prefer(TechnovoidStrainPrototype strain, StrainPlace place, float favor)
    {
        return MathF.Max(favor, strain.Likes.GetValueOrDefault(place));
    }

    private static float GetPatch(Vector2i spot, int seed)
    {
        var x = spot.X / PatchSize;
        var y = spot.Y / PatchSize;
        var a = (int) MathF.Floor(x);
        var b = (int) MathF.Floor(y);
        var near = MathHelper.Lerp(Roll(a, b, seed), Roll(a + 1, b, seed), x - a);
        var far = MathHelper.Lerp(Roll(a, b + 1, seed), Roll(a + 1, b + 1, seed), x - a);
        return MathHelper.Lerp(near, far, y - b);
    }

    private static float Roll(int x, int y, int seed)
    {
        return (HashCode.Combine(x, y, seed) & 0xFFFF) / 65535f;
    }

    private bool IsBare(Entity<MapGridComponent> ship, Vector2i spot)
    {
        var id = _tileDefs[_map.GetTileRef(ship.Owner, ship.Comp, spot).Tile.TypeId].ID;
        return id == PlatingTile.Id || id == CrackedTile.Id;
    }

    private bool IsNearHelm(Entity<MapGridComponent> ship, Vector2i spot)
    {
        return _lookup.GetEntitiesInRange<ShuttleConsoleComponent>(_map.GridTileToLocal(ship, ship.Comp, spot), 1.6f).Count > 0;
    }

    private bool IsLit(EntityCoordinates coords)
    {
        _glows.Clear();
        _lookup.GetEntitiesInRange(coords, 5f, _glows);
        return _glows.Any(glow => glow.Comp.Enabled && glow.Comp.Radius > 2f);
    }

    private bool IsFree(StrainColony colony, Vector2i spot)
    {
        return !colony.Cells.ContainsKey(spot) && (!colony.Scars.TryGetValue(spot, out var until) || _timing.CurTime >= until);
    }

    private static bool Climbs(StrainColony colony)
    {
        return colony.Cells.Count >= colony.Cap * ClimbFrom;
    }

    private static int CountNear(StrainColony colony, Vector2i spot)
    {
        var count = 0;
        for (var y = -1; y < 2; y++)
        {
            for (var x = -1; x < 2; x++)
            {
                if ((x != 0 || y != 0) && colony.Cells.ContainsKey(spot + new Vector2i(x, y)))
                    count++;
            }
        }

        return count;
    }

    private bool IsOpen(Entity<MapGridComponent> ship, Vector2i from, Vector2i to)
    {
        var way = to - from;
        var steps = Math.Max(Math.Abs(way.X), Math.Abs(way.Y));
        for (var i = 1; i < steps; i++)
        {
            var part = i / (float) steps;
            var anchored = _map.GetAnchoredEntities(ship.Owner, ship.Comp, from + new Vector2i((int) MathF.Round(way.X * part), (int) MathF.Round(way.Y * part)));
            while (anchored.MoveNext(out var uid))
            {
                if (TryComp<AirtightComponent>(uid, out var tight) && tight.AirBlocked)
                    return false;
            }
        }

        return true;
    }

    private void Sprout(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, MapGridComponent grid, Vector2i spot)
    {
        AddCell(ent, colony, grid, spot, null, Survey((ent.Owner, grid), colony, spot).Wall);
    }

    private void Hop(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, MapGridComponent grid, float minutes)
    {
        if (colony.Cells.Count >= colony.Cap || !_random.Prob(Math.Clamp(colony.Strain.Hops * minutes, 0f, 1f)))
            return;

        var ripe = colony.Cells.Where(pair => pair.Value.Ripe).Select(pair => pair.Key).ToList();
        if (ripe.Count == 0)
            return;

        var from = _random.Pick(ripe);
        Vector2i? best = null;
        var most = 0f;
        for (var i = 0; i < HopTries; i++)
        {
            var spot = from + new Vector2i(_random.Next(-HopRange, HopRange + 1), _random.Next(-HopRange, HopRange + 1));
            if (!IsFree(colony, spot) || CountNear(colony, spot) > 0)
                continue;

            var ground = Survey((ent.Owner, grid), colony, spot);
            if (!ground.Can || ground.Wall && !Climbs(colony) || ground.Favor <= most || !IsOpen((ent.Owner, grid), from, spot))
                continue;

            best = spot;
            most = ground.Favor;
        }

        if (best is { } place)
            Sprout(ent, colony, grid, place);
    }

    private void Drift(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, MapGridComponent grid, float minutes)
    {
        if (!colony.Strain.Vents || colony.Cells.Count >= colony.Cap || !_random.Prob(Math.Clamp(VentsPerMinute * minutes, 0f, 1f)))
            return;

        var reached = false;
        var free = new List<Vector2i>();
        var query = EntityQueryEnumerator<GasVentPumpComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var vent, out var xform))
        {
            if (xform.GridUid != ent.Owner || !xform.Anchored || !vent.Enabled || _welds.IsWelded(uid))
                continue;

            var spot = _map.TileIndicesFor(ent, grid, xform.Coordinates);
            reached |= IsRipe(colony, spot) || Sides.Any(side => IsRipe(colony, spot + side));
            if (IsFree(colony, spot) && Survey((ent.Owner, grid), colony, spot).Can)
                free.Add(spot);
        }

        if (reached && free.Count > 0)
            Sprout(ent, colony, grid, _random.Pick(free));
    }

    private void Tread(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, MapGridComponent grid, TimeSpan now)
    {
        foreach (var (mob, until) in colony.Soles.ToArray())
        {
            if (now >= until || TerminatingOrDeleted(mob) || Transform(mob).GridUid != ent.Owner)
            {
                colony.Soles.Remove(mob);
                continue;
            }

            var spot = _map.TileIndicesFor(ent, grid, Transform(mob).Coordinates);
            if (colony.Cells.Count >= colony.Cap
                || !_random.Prob(SoleChance)
                || !IsFree(colony, spot)
                || !Survey((ent.Owner, grid), colony, spot).Can)
            {
                continue;
            }

            colony.Soles.Remove(mob);
            Sprout(ent, colony, grid, spot);
        }
    }

    private static bool IsRipe(StrainColony colony, Vector2i spot)
    {
        return colony.Cells.TryGetValue(spot, out var cell) && cell.Ripe;
    }
}

public readonly record struct StrainGround(bool Can, bool Wall, float Favor);
