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

    private void Tick(Entity<TechnovoidStrainGridComponent> ent, MapGridComponent grid, TimeSpan now)
    {
        var comp = ent.Comp;
        var minutes = (float) Step.TotalMinutes;
        Burn(ent, grid, (float) Step.TotalSeconds);
        if (comp.Cells.Count == 0)
        {
            Finish(ent);
            return;
        }

        if (comp.Strain.Source != null && !comp.Withering && (comp.Source is not { } source || TerminatingOrDeleted(source)))
        {
            comp.Withering = true;
            TellCrew(ent, $"technovoid-strain-{comp.Strain.Key}-broken");
        }

        if (comp.Withering)
        {
            Fade(ent, minutes);
            return;
        }

        if (comp.Frozen || !comp.Forced && (!_crewed.Contains(ent) || IsMoored(ent)) || !_cfg.GetCVar(DiseaseCVars.Strains))
            return;

        CheckPower(ent, now);
        comp.Boost = MathHelper.Lerp(comp.Boost, GetBoost(ent, grid), 0.15f);
        Grow(ent, grid, minutes * comp.Boost * Math.Clamp(_cfg.GetCVar(DiseaseCVars.StrainsSpeed), 0.1f, 3f));
        Smell(ent, now);
        if (comp.Forced || now - comp.Started >= Grace)
            Harm(ent, grid);

        if (_cfg.GetCVar(DiseaseCVars.StrainsDocking))
            CrossDocks(ent, grid);
    }

    private void Grow(Entity<TechnovoidStrainGridComponent> ent, MapGridComponent grid, float minutes)
    {
        var comp = ent.Comp;
        var strain = comp.Strain;
        foreach (var (spot, cell) in comp.Cells.ToArray())
        {
            if (cell.Growth >= 1f)
                cell.Age += minutes;

            cell.Growth = MathF.Min(1f, cell.Growth + minutes * strain.Rate / GrowMinutes);
            if (cell.Growth < SpreadFrom || comp.Cells.Count >= comp.Cap)
                continue;

            foreach (var side in Sides)
            {
                var next = spot + side;
                if (comp.Cells.Count >= comp.Cap)
                    break;

                if (comp.Cells.ContainsKey(next) || comp.Scars.TryGetValue(next, out var until) && _timing.CurTime < until)
                    continue;

                if (!_random.Prob(Math.Clamp(strain.Rate * minutes * SpreadPerMinute * 4f, 0f, 1f)) || !CanTake((ent.Owner, grid), strain, next, out var wall))
                    continue;

                if (wall && !_random.Prob(cell.Wall ? WallPreference * 0.3f : WallPreference))
                    continue;

                AddCell(ent, grid, next, spot, wall);
            }
        }

        Sync(ent);
    }

    private void Rush(Entity<TechnovoidStrainGridComponent> ent, MapGridComponent grid, DiseaseStage stage)
    {
        var goal = stage switch
        {
            DiseaseStage.Onset => (int) MathF.Ceiling(ent.Comp.Cap * 0.22f),
            DiseaseStage.Growth => (int) MathF.Ceiling(ent.Comp.Cap * 0.6f),
            _ => ent.Comp.Cap,
        };
        for (var i = 0; i < 400 && ent.Comp.Cells.Count < goal; i++)
            Grow(ent, grid, 0.5f);

        if (stage >= DiseaseStage.Peak)
        {
            for (var i = 0; i < 24; i++)
                Grow(ent, grid, 0.5f);
        }
    }

    private void AddCell(Entity<TechnovoidStrainGridComponent> ent, MapGridComponent grid, Vector2i spot, Vector2i? parent, bool wall)
    {
        var strain = ent.Comp.Strain;
        var uid = Spawn(wall ? strain.WallTile ?? strain.Tile : strain.Tile, _map.GridTileToLocal(ent, grid, spot));
        var blight = EnsureComp<TechnovoidBlightComponent>(uid);
        blight.Strain = strain.ID;
        blight.Wall = wall;
        blight.Origin = parent == null && ent.Comp.Cells.Count == 0;
        blight.Parent = parent is { } from ? from - spot : Vector2i.Zero;
        Dirty(uid, blight);
        ent.Comp.Cells[spot] = new StrainCell(uid, parent, wall);
        if (strain.Snares)
            Snare((ent.Owner, grid), spot);
    }

    private void Sync(Entity<TechnovoidStrainGridComponent> ent)
    {
        var load = new Dictionary<Vector2i, int>();
        foreach (var (spot, _) in ent.Comp.Cells)
        {
            var parent = ent.Comp.Cells[spot].Parent;
            for (var i = 0; i < 90 && parent is { } next && ent.Comp.Cells.TryGetValue(next, out var above); i++)
            {
                load[next] = load.GetValueOrDefault(next) + 1;
                parent = above.Parent;
            }
        }

        foreach (var (spot, cell) in ent.Comp.Cells)
        {
            if (!TryComp<TechnovoidBlightComponent>(cell.Uid, out var blight))
                continue;

            var growth = (byte) Math.Clamp((int) MathF.Ceiling(cell.Growth * TechnovoidBlightComponent.GrowthSteps), 1, TechnovoidBlightComponent.GrowthSteps);
            var age = (byte) Math.Min(TechnovoidBlightComponent.AgeSteps, (int) (cell.Age / 3f));
            var strands = (byte) Math.Clamp(1 + (int) (MathF.Log2(1 + load.GetValueOrDefault(spot)) * 0.75f), 1, 5);
            var parent = cell.Parent is { } from ? from - spot : Vector2i.Zero;
            var dry = (byte) Math.Clamp((int) (ent.Comp.Dying * 8f), 0, 8);
            var burning = cell.Fire > 0f;
            if (blight.Growth == growth && blight.Age == age && blight.Strands == strands && blight.Parent == parent && blight.Dry == dry && blight.Burning == burning)
                continue;

            blight.Growth = growth;
            blight.Age = age;
            blight.Strands = strands;
            blight.Parent = parent;
            blight.Dry = dry;
            blight.Burning = burning;
            Dirty(cell.Uid, blight);
        }
    }

    private void Fade(Entity<TechnovoidStrainGridComponent> ent, float minutes)
    {
        ent.Comp.Dying += minutes / WitherMinutes;
        if (ent.Comp.Dying < 1f)
        {
            Sync(ent);
            return;
        }

        foreach (var spot in ent.Comp.Cells.Keys.ToArray())
            RemoveCell(ent, spot, false);
    }

    private void Burn(Entity<TechnovoidStrainGridComponent> ent, MapGridComponent grid, float seconds)
    {
        var changed = false;
        foreach (var (spot, cell) in ent.Comp.Cells.ToArray())
        {
            if (cell.Fire <= 0f)
                continue;

            changed = true;
            cell.Fire += seconds;
            if (cell.Fire > FireSeconds * 0.4f)
            {
                foreach (var side in Sides)
                {
                    if (ent.Comp.Cells.TryGetValue(spot + side, out var near) && near.Fire <= 0f && near.Growth > 0.25f && _random.Prob(0.28f))
                        near.Fire = 0.1f;
                }
            }

            if (cell.Fire >= FireSeconds)
                RemoveCell(ent, spot, true);
        }

        if (changed)
            Sync(ent);
    }

    private void CheckPower(Entity<TechnovoidStrainGridComponent> ent, TimeSpan now)
    {
        if (ent.Comp.Strain.Boost != StrainBoost.Power)
            return;

        var powered = false;
        var query = EntityQueryEnumerator<ApcComponent, BatteryComponent, TransformComponent>();
        while (query.MoveNext(out _, out var apc, out var battery, out var xform))
        {
            if (xform.GridUid == ent.Owner && apc.MainBreakerEnabled && battery.CurrentCharge > 1f)
            {
                powered = true;
                break;
            }
        }

        if (powered)
        {
            ent.Comp.DarkSince = null;
            return;
        }

        ent.Comp.DarkSince ??= now;
        if (now - ent.Comp.DarkSince.Value < TimeSpan.FromMinutes(1))
            return;

        ent.Comp.Withering = true;
        ent.Comp.Dying = 0.6f;
        TellCrew(ent, $"technovoid-strain-{ent.Comp.Strain.Key}-broken");
    }

    private float GetBoost(Entity<TechnovoidStrainGridComponent> ent, MapGridComponent grid)
    {
        var spot = _random.Pick(ent.Comp.Cells.Keys.ToList());
        var coords = _map.GridTileToLocal(ent, grid, spot);
        switch (ent.Comp.Strain.Boost)
        {
            case StrainBoost.Wet:
                return _lookup.GetEntitiesInRange<PuddleComponent>(coords, 1.5f).Count > 0 ? 1.6f : 0.95f;
            case StrainBoost.Bare:
                return _tileDefs[_map.GetTileRef(ent, grid, spot).Tile.TypeId].ID is "Plating" or "PlatingDamaged" ? 1.4f : 1f;
            case StrainBoost.Warm:
            case StrainBoost.Cold:
                if (_atmos.GetTileMixture(ent.Owner, Transform(ent).MapUid, spot) is not { } air || air.TotalMoles < 5f)
                    return ent.Comp.Strain.Boost == StrainBoost.Cold ? 1.5f : 0.3f;
                var shift = Math.Clamp((air.Temperature - 293f) / 25f, -1f, 1f) * (ent.Comp.Strain.Boost == StrainBoost.Cold ? -1f : 1f);
                return 1f + shift * 0.6f;
            case StrainBoost.Dark:
                _glows.Clear();
                _lookup.GetEntitiesInRange(coords, 5f, _glows);
                return _glows.Any(glow => glow.Comp.Enabled && glow.Comp.Radius > 2f) ? 0.4f : 1.5f;
            default:
                return ent.Comp.DarkSince == null ? 1.1f : 0f;
        }
    }

    private void Smell(Entity<TechnovoidStrainGridComponent> ent, TimeSpan now)
    {
        if (now < ent.Comp.NextSmell)
            return;

        ent.Comp.NextSmell = now + TimeSpan.FromSeconds(_random.NextFloat(150f, 300f));
        var crew = Filter.Empty().AddInGrid(ent, EntityManager).Recipients.ToList();
        if (crew.Count == 0 || _random.Pick(crew).AttachedEntity is not { } nose)
            return;

        _popup.PopupEntity(Loc.GetString($"technovoid-strain-{ent.Comp.Strain.Key}-smell-{_random.Next(1, 4)}"), nose, nose);
    }

    private void Harm(Entity<TechnovoidStrainGridComponent> ent, MapGridComponent grid)
    {
        var strain = ent.Comp.Strain;
        foreach (var (spot, cell) in ent.Comp.Cells.ToArray())
        {
            if (cell.Growth < 1f)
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
                    RemoveCell(ent, spot, false);
                    continue;
                }
            }

            Bother(ent, grid, spot, cell);
        }
    }

    private void Bother(Entity<TechnovoidStrainGridComponent> ent, MapGridComponent grid, Vector2i spot, StrainCell cell)
    {
        var strain = ent.Comp.Strain;
        var coords = _map.GridTileToLocal(ent, grid, spot);
        if (strain.Blinks && _random.Prob(BlinkChance))
            Blink(coords);

        if (strain.Snares && _random.Prob(0.03f))
            Snare((ent.Owner, grid), spot);

        _mobs.Clear();
        _lookup.GetEntitiesInRange(coords, SickRange, _mobs);
        foreach (var mob in _mobs)
        {
            if (strain.Touch is { } touch && !_inventory.TryGetSlotEntity(mob, "shoes", out _))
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

    private void CrossDocks(Entity<TechnovoidStrainGridComponent> ent, MapGridComponent grid)
    {
        foreach (var dock in _docking.GetDocks(ent))
        {
            if (dock.Comp.DockedWith is not { } other || Transform(other).GridUid is not { } next || !TryComp<MapGridComponent>(next, out var map))
                continue;

            var here = _map.TileIndicesFor(ent, grid, Transform(dock).Coordinates);
            if (!Sides.Any(side => ent.Comp.Cells.TryGetValue(here + side, out var cell) && cell.Growth >= 1f) || !_random.Prob(0.02f))
                continue;

            TrySeed(next, ent.Comp.Strain.ID, _map.TileIndicesFor(next, map, Transform(other).Coordinates), false, $"dock of {ToPrettyString(ent)}");
        }
    }
}
