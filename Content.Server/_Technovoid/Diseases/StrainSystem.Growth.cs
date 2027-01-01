using System.Linq;
using Content.Server.Atmos.Components;
using Content.Server.Power.Components;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Doors.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Content.Shared.Light.Components;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Power.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Technovoid.Diseases;

public sealed partial class StrainSystem
{
    private static readonly ProtoId<DamageTypePrototype> Structural = "Structural";
    private const float WallLimit = 0.5f;
    private const float BlinkChance = 0.12f;
    private const float SickRange = 0.6f;
    private const float FireSeconds = 9f;

    private readonly HashSet<Entity<MobStateComponent>> _mobs = new();
    private readonly HashSet<Entity<PoweredLightComponent>> _lamps = new();
    private readonly HashSet<Entity<PointLightComponent>> _glows = new();

    private void Tick(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, MapGridComponent grid, TimeSpan now)
    {
        var minutes = (float) Step.TotalMinutes;
        Burn(ent, colony, grid, (float) Step.TotalSeconds);
        if (!colony.Frozen)
            Parch(ent, colony);

        if (colony.Cells.Count == 0)
        {
            Finish(ent, colony);
            return;
        }

        if (colony.Strain.Source != null && !colony.Withering && (colony.Source is not { } source || TerminatingOrDeleted(source)))
        {
            colony.Withering = true;
            TellCrew(ent, $"technovoid-strain-{colony.Strain.Key}-broken");
        }

        Tend(ent, colony, grid, now);
        if (colony.Withering)
        {
            Release(ent, colony);
            Fade(ent, colony, minutes);
            return;
        }

        if (colony.Frozen || !colony.Forced && (!_crewed.Contains(ent) || IsMoored(ent)) || !_cfg.GetCVar(DiseaseCVars.Strains))
            return;

        _groundOf = null;
        CheckHunger(ent, colony, now);
        colony.Boost = MathHelper.Lerp(colony.Boost, GetBoost(ent, colony, grid), 0.15f);
        var pace = minutes * Math.Clamp(_cfg.GetCVar(DiseaseCVars.StrainsSpeed), 0.1f, 3f);
        Seep((ent.Owner, grid), colony, pace);
        Grow(ent, colony, grid, pace * colony.Boost);
        Tread(ent, colony, grid, now);
        Smell(ent, colony, now);
        if (colony.Forced || now - colony.Started >= Grace)
        {
            Harm(ent, colony, grid);
            Act(ent, colony, grid, now);
        }

        if (_cfg.GetCVar(DiseaseCVars.StrainsDocking))
            CrossDocks(ent, colony, grid);
    }

    private void Grow(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, MapGridComponent grid, float minutes)
    {
        var strain = colony.Strain;
        var urge = strain.Rate * minutes * SpreadPerMinute * 4f;
        foreach (var (spot, cell) in colony.Cells.ToArray())
        {
            if (cell.Ripe)
            {
                cell.Age += minutes;
                cell.Limit = MathF.Min(1f, cell.Limit + minutes * ThickenPerMinute);
            }

            cell.Growth = MathF.Min(cell.Limit, cell.Growth + minutes * strain.Rate / GrowMinutes);
            if (cell.Growth < SpreadFrom || colony.Cells.Count >= colony.Cap)
                continue;

            foreach (var side in Sides)
            {
                var next = spot + side;
                if (colony.Cells.Count >= colony.Cap)
                    break;

                if (!IsFree(colony, next))
                    continue;

                var roll = _random.NextFloat();
                if (roll >= urge * MostFavor)
                    continue;

                var ground = Survey((ent.Owner, grid), colony, next);
                if (!ground.Can || ground.Wall && !Climbs(colony))
                    continue;

                var want = ground.Favor * MathF.Pow(strain.Crowd, CountNear(colony, next) - 1);
                if (cell.Parent is { } from && spot - from == side)
                    want *= strain.Ahead;

                if (ground.Wall)
                    want *= cell.Wall ? WallPreference * 0.3f : WallPreference;

                if (ent.Comp.Colonies.Any(other => other.Cells.ContainsKey(next)))
                    want *= CrowdPreference;

                if (roll < urge * MathF.Min(want, MostFavor))
                    AddCell(ent, colony, grid, next, spot, ground.Wall);
            }
        }

        Hop(ent, colony, grid, minutes);
        Drift(ent, colony, grid, minutes);
        Sync(ent, colony);
    }

    private void Rush(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, MapGridComponent grid, DiseaseStage stage)
    {
        var goal = stage switch
        {
            DiseaseStage.Onset => (int) MathF.Ceiling(colony.Cap * 0.22f),
            DiseaseStage.Growth => (int) MathF.Ceiling(colony.Cap * 0.6f),
            _ => colony.Cap,
        };
        for (var i = 0; i < 400 && colony.Cells.Count < goal; i++)
            Ripen(stage > DiseaseStage.Onset);

        if (stage >= DiseaseStage.Peak)
        {
            for (var i = 0; i < 24; i++)
                Ripen(true);
        }

        return;

        void Ripen(bool seeps)
        {
            if (seeps)
                Seep((ent.Owner, grid), colony, 0.5f);

            Grow(ent, colony, grid, 0.5f);
        }
    }

    private void AddCell(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, MapGridComponent grid, Vector2i spot, Vector2i? parent, bool wall)
    {
        var strain = colony.Strain;
        var uid = Spawn(wall ? strain.WallTile ?? strain.Tile : strain.Tile, _map.GridTileToLocal(ent, grid, spot));
        var blight = EnsureComp<TechnovoidBlightComponent>(uid);
        blight.Strain = strain.ID;
        blight.Wall = wall;
        blight.Origin = parent == null && colony.Cells.Count == 0;
        blight.Parent = parent is { } from ? from - spot : Vector2i.Zero;
        Dirty(uid, blight);
        var limit = Math.Clamp(0.5f + 0.12f * Survey((ent.Owner, grid), colony, spot).Favor, 0.6f, 1f);
        colony.Cells[spot] = new StrainCell(uid, parent, wall, limit);
        if (strain.Snares)
            Snare((ent.Owner, grid), spot);
    }

    private void Sync(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony)
    {
        var load = new Dictionary<Vector2i, int>();
        foreach (var (spot, _) in colony.Cells)
        {
            var parent = colony.Cells[spot].Parent;
            for (var i = 0; i < 90 && parent is { } next && colony.Cells.TryGetValue(next, out var above); i++)
            {
                load[next] = load.GetValueOrDefault(next) + 1;
                parent = above.Parent;
            }
        }

        foreach (var (spot, cell) in colony.Cells)
        {
            if (!TryComp<TechnovoidBlightComponent>(cell.Uid, out var blight))
                continue;

            var growth = (byte) Math.Clamp((int) MathF.Ceiling(cell.Growth * TechnovoidBlightComponent.GrowthSteps), 1, TechnovoidBlightComponent.GrowthSteps);
            var age = (byte) Math.Min(TechnovoidBlightComponent.AgeSteps, (int) (cell.Age / 3f));
            var strands = (byte) Math.Clamp(1 + (int) (MathF.Log2(1 + load.GetValueOrDefault(spot)) * 0.75f), 1, 5);
            var parent = cell.Parent is { } from ? from - spot : Vector2i.Zero;
            var dry = (byte) Math.Clamp((int) (MathF.Max(colony.Dying, cell.Parch) * TechnovoidBlightComponent.DrySteps), 0, TechnovoidBlightComponent.DrySteps);
            var surface = (byte) Math.Clamp((int) MathF.Ceiling(cell.Surface * TechnovoidBlightComponent.GrowthSteps), 0, TechnovoidBlightComponent.GrowthSteps);
            var burning = cell.Fire > 0f;
            if (blight.Growth == growth && blight.Age == age && blight.Strands == strands && blight.Parent == parent && blight.Dry == dry && blight.Surface == surface && blight.Burning == burning)
                continue;

            blight.Growth = growth;
            blight.Age = age;
            blight.Strands = strands;
            blight.Parent = parent;
            blight.Dry = dry;
            blight.Surface = surface;
            blight.Burning = burning;
            Dirty(cell.Uid, blight);
        }
    }

    private void Fade(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, float minutes)
    {
        colony.Dying += minutes / WitherMinutes;
        if (colony.Dying < 1f)
        {
            Sync(ent, colony);
            return;
        }

        foreach (var spot in colony.Cells.Keys.ToArray())
            RemoveCell(ent, colony, spot, false, colony.Strain.Stains && !IsCovered(colony.Cells[spot].Uid));
    }

    private void Burn(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, MapGridComponent grid, float seconds)
    {
        var changed = false;
        foreach (var (spot, cell) in colony.Cells.ToArray())
        {
            if (cell.Fire <= 0f)
                continue;

            changed = true;
            cell.Fire += seconds;
            if (colony.Strain.Burns && cell.Fire > FireSeconds * 0.4f)
            {
                foreach (var side in Sides)
                {
                    if (colony.Cells.TryGetValue(spot + side, out var near) && near.Fire <= 0f && near.Growth > 0.25f && _timing.CurTime >= near.Charred && _random.Prob(IsCovered(near.Uid) ? 0.14f : 0.28f))
                        near.Fire = 0.1f;
                }
            }

            if (cell.Fire >= FireSeconds)
                Scorch(ent, colony, grid, spot, cell);
        }

        if (changed)
            Sync(ent, colony);
    }

    private void CheckHunger(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, TimeSpan now)
    {
        if (colony.Strain.StarveMinutes <= 0f)
            return;

        if (!IsStarved(ent, colony))
        {
            colony.DarkSince = null;
            return;
        }

        colony.DarkSince ??= now;
        if (now - colony.DarkSince.Value < TimeSpan.FromMinutes(colony.Strain.StarveMinutes))
            return;

        colony.Withering = true;
        colony.Dying = 0.6f;
        TellCrew(ent, $"technovoid-strain-{colony.Strain.Key}-broken");
    }

    private float GetBoost(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, MapGridComponent grid)
    {
        var spot = _random.Pick(colony.Cells.Keys.ToList());
        var coords = _map.GridTileToLocal(ent, grid, spot);
        switch (colony.Strain.Boost)
        {
            case StrainBoost.Wet:
                return _lookup.GetEntitiesInRange<PuddleComponent>(coords, 1.5f).Count > 0 ? 1.6f : 0.95f;
            case StrainBoost.Bare:
                return IsBare((ent.Owner, grid), spot) ? 1.4f : 1f;
            case StrainBoost.Warm:
            case StrainBoost.Cold:
                if (_atmos.GetTileMixture(ent.Owner, Transform(ent).MapUid, spot) is not { } air || air.TotalMoles < 5f)
                    return colony.Strain.Boost == StrainBoost.Cold ? 1.5f : 0.3f;
                var shift = Math.Clamp((air.Temperature - 293f) / 25f, -1f, 1f) * (colony.Strain.Boost == StrainBoost.Cold ? -1f : 1f);
                return 1f + shift * 0.6f;
            case StrainBoost.Dark:
                return IsLit(coords) ? 0.4f : 1.5f;
            case StrainBoost.Power:
                return colony.DarkSince == null ? 1.1f : 0f;
            default:
                return 1f;
        }
    }

    private void Smell(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, TimeSpan now)
    {
        if (now < colony.NextSmell)
            return;

        colony.NextSmell = now + TimeSpan.FromSeconds(_random.NextFloat(150f, 300f) * ent.Comp.Colonies.Count);
        var crew = Filter.Empty().AddInGrid(ent, EntityManager).Recipients.ToList();
        if (crew.Count == 0 || _random.Pick(crew).AttachedEntity is not { } nose)
            return;

        _popup.PopupEntity(Loc.GetString($"technovoid-strain-{colony.Strain.Key}-smell-{_random.Next(1, 4)}"), nose, nose);
    }

    private void Harm(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, MapGridComponent grid)
    {
        var strain = colony.Strain;
        foreach (var (spot, cell) in colony.Cells.ToArray())
        {
            if (!cell.Ripe)
                continue;

            if (cell.Wall)
            {
                if (strain.WeakensWalls)
                    Weaken(ent, grid, spot);
                continue;
            }

            if (!cell.Cracked && strain.CrackAge > 0f && cell.Age >= strain.CrackAge && cell.Fate < strain.CrackShare)
            {
                cell.Cracked = true;
                SetTile((ent.Owner, grid), spot, CrackedTile);
            }

            if (!cell.Holed && strain.HoleAge > 0f && cell.Age >= strain.HoleAge && cell.Fate < strain.HoleShare)
            {
                cell.Holed = true;
                if (Hole((ent.Owner, grid), spot))
                {
                    foreach (var other in ent.Comp.Colonies)
                        RemoveCell(ent, other, spot, false);

                    continue;
                }
            }

            Bother(ent, colony, grid, spot, cell);
        }
    }

    private void Bother(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, MapGridComponent grid, Vector2i spot, StrainCell cell)
    {
        var strain = colony.Strain;
        var coords = _map.GridTileToLocal(ent, grid, spot);
        if (strain.Blinks && _random.Prob(BlinkChance))
            Blink(coords);

        if (strain.Snares && _random.Prob(0.03f))
            Snare((ent.Owner, grid), spot);

        var covered = IsCovered(cell.Uid);
        _mobs.Clear();
        _lookup.GetEntitiesInRange(coords, SickRange, _mobs);
        foreach (var mob in _mobs)
        {
            if (strain.Soles && !covered)
                colony.Soles[mob] = _timing.CurTime + SoleTime;

            if (!covered && strain.Touch is { } touch && !_inventory.TryGetSlotEntity(mob, "shoes", out _))
                _damage.TryChangeDamage(mob, touch);

            foreach (var (disease, chance) in strain.Sickness)
            {
                if (_random.Prob(Math.Clamp(chance * _diseases.GetGuard(mob, DiseaseWay.Ship), 0f, 1f)))
                    _diseases.TryInfect(mob, disease);
            }
        }
    }

    private void Blink(EntityCoordinates coords)
    {
        _lamps.Clear();
        _lookup.GetEntitiesInRange(coords, 3f, _lamps);
        foreach (var lamp in _lamps)
        {
            if (HasComp<BlinkingPoweredLightComponent>(lamp))
                continue;

            var blinking = AddComp<BlinkingPoweredLightComponent>(lamp);
            blinking.StopBlinkingTime = _timing.CurTime + TimeSpan.FromSeconds(_random.NextFloat(1f, 4f));
            Dirty(lamp, blinking);
            return;
        }
    }

    private void Snare(Entity<MapGridComponent> ship, Vector2i spot)
    {
        var anchored = _map.GetAnchoredEntities(ship.Owner, ship.Comp, spot);
        while (anchored.MoveNext(out var uid))
        {
            if (!HasComp<DoorComponent>(uid))
                continue;

            var snare = EnsureComp<TechnovoidSnaredDoorComponent>(uid.Value);
            snare.Strands = _random.Next(1, 4);
            Dirty(uid.Value, snare);
        }
    }

    private void Unsnare(Entity<MapGridComponent> ship, Vector2i spot)
    {
        var anchored = _map.GetAnchoredEntities(ship.Owner, ship.Comp, spot);
        while (anchored.MoveNext(out var uid))
            RemComp<TechnovoidSnaredDoorComponent>(uid.Value);
    }

    private void Weaken(EntityUid ship, MapGridComponent grid, Vector2i spot)
    {
        _anchored.Clear();
        _map.GetAnchoredEntities((ship, grid), spot, _anchored);
        foreach (var uid in _anchored)
        {
            if (!HasComp<AirtightComponent>(uid)
                || HasComp<DoorComponent>(uid)
                || !TryComp<DamageableComponent>(uid, out var damage)
                || !_destructible.TryGetDestroyedAt(uid, out var limit)
                || limit is not { } most
                || most <= FixedPoint2.Zero
                || most > 10000
                || damage.TotalDamage >= most * WallLimit)
            {
                continue;
            }

            _damage.TryChangeDamage(uid, new DamageSpecifier(_prototypes.Index(Structural), FixedPoint2.Min(most * 0.01f, most * WallLimit - damage.TotalDamage)), true);
        }
    }

    private bool Hole(Entity<MapGridComponent> ship, Vector2i spot)
    {
        var worn = EnsureComp<TechnovoidWornGridComponent>(ship);
        if (worn.Holes >= _cfg.GetCVar(DiseaseCVars.StrainsHoles))
            return false;

        worn.Holes++;
        SetTile(ship, spot, LatticeTile);
        return true;
    }

    private void SetTile(Entity<MapGridComponent> ship, Vector2i spot, ProtoId<ContentTileDefinition> tile)
    {
        var current = _tileDefs[_map.GetTileRef(ship.Owner, ship.Comp, spot).Tile.TypeId].ID;
        if (current == LatticeTile.Id || current == tile.Id)
            return;

        _wearing = true;
        try
        {
            _map.SetTile(ship.Owner, ship.Comp, spot, new Tile(_tileDefs[tile.Id].TileId));
        }
        finally
        {
            _wearing = false;
        }
    }

    private void CrossDocks(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony, MapGridComponent grid)
    {
        foreach (var dock in _docking.GetDocks(ent))
        {
            if (dock.Comp.DockedWith is not { } other || Transform(other).GridUid is not { } next || !TryComp<MapGridComponent>(next, out var map))
                continue;

            var here = _map.TileIndicesFor(ent, grid, Transform(dock).Coordinates);
            if (!Sides.Any(side => colony.Cells.TryGetValue(here + side, out var cell) && cell.Ripe) || !_random.Prob(0.02f))
                continue;

            TrySeed(next, colony.Strain.ID, _map.TileIndicesFor(next, map, Transform(other).Coordinates), false, $"dock of {ToPrettyString(ent)}");
        }
    }
}
