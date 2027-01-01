using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Destructible;
using Content.Server.Popups;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Components;
using Content.Shared._LuaM.Shuttles;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.Doors.Components;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Content.Shared.Tiles;
using Content.Shared.Tools.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.Diseases;

public sealed partial class StrainSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private DestructibleSystem _destructible = default!;
    [Dependency] private DiseaseSystem _diseases = default!;
    [Dependency] private DockingSystem _docking = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IAdminLogManager _log = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ITileDefinitionManager _tileDefs = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedToolSystem _tools = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public static readonly ProtoId<TechnovoidStrainPrototype> InkStrain = "TechnovoidStrainInk";
    private static readonly ProtoId<ContentTileDefinition> PlatingTile = "Plating";
    private static readonly ProtoId<ContentTileDefinition> CrackedTile = "PlatingDamaged";
    private static readonly ProtoId<ContentTileDefinition> LatticeTile = "Lattice";
    private static readonly Vector2i[] Sides = [Vector2i.Up, Vector2i.Right, Vector2i.Down, Vector2i.Left];

    private const float GrowMinutes = 5.5f;
    private const float SpreadPerMinute = 0.075f;
    private const float SpreadFrom = 0.55f;
    private const float ThickenPerMinute = 0.03f;
    private const float WallPreference = 0.45f;
    private const float CrowdPreference = 0.15f;
    private const float WitherMinutes = 9f;
    private const int MinTiles = 25;
    private static readonly TimeSpan Step = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan Grace = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ScarTime = TimeSpan.FromMinutes(8);
    private static readonly TimeSpan CleanRest = TimeSpan.FromMinutes(60);

    private readonly HashSet<EntityUid> _crewed = new();
    private readonly List<Entity<TechnovoidStrainGridComponent>> _grids = new();
    private readonly List<EntityUid> _anchored = new();
    private TimeSpan _nextStep;
    private TimeSpan? _nextSeed;
    private bool _wearing;

    public override void Initialize()
    {
        base.Initialize();
        InitializeCells();
        InitializeDeeds();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextStep)
            return;

        _nextStep = now + Step;
        FindCrews();
        _grids.Clear();
        var query = EntityQueryEnumerator<TechnovoidStrainGridComponent>();
        while (query.MoveNext(out var uid, out var strain))
            _grids.Add((uid, strain));

        foreach (var ent in _grids)
        {
            if (TerminatingOrDeleted(ent) || !TryComp<MapGridComponent>(ent, out var grid))
                continue;

            foreach (var colony in ent.Comp.Colonies.ToArray())
                Tick(ent, colony, grid, now);

            if (ent.Comp.Colonies.Count > 0)
                Report(ent);
        }

        SeedRandom(now);
    }

    public LocId? WhyNot(EntityUid ship, ProtoId<TechnovoidStrainPrototype> id, bool force)
    {
        if (!TryComp<MapGridComponent>(ship, out var grid))
            return "technovoid-strain-no-grid";

        if (TryComp<TechnovoidStrainGridComponent>(ship, out var comp) && comp.Colonies.Any(colony => colony.Strain.ID == id.Id))
            return "technovoid-strain-no-taken";

        if (IsBase(ship) || HasComp<MapComponent>(ship))
            return "technovoid-strain-no-station";

        if (force)
            return null;

        if (!_cfg.GetCVar(DiseaseCVars.Strains))
            return "technovoid-strain-no-off";

        if (!HasComp<ShuttleDeedComponent>(ship) || TryComp<TechnovoidWornGridComponent>(ship, out var worn) && _timing.CurTime < worn.CleanUntil)
            return "technovoid-strain-no-ship";

        if (comp == null && Count() >= _cfg.GetCVar(DiseaseCVars.StrainsAtOnce))
            return "technovoid-strain-no-many";

        if (CountTiles(ship, grid) < MinTiles)
            return "technovoid-strain-no-small";

        return null;
    }

    public bool TryBring(EntityUid carrier, ProtoId<TechnovoidStrainPrototype> id)
    {
        var xform = Transform(carrier);
        if (xform.GridUid is not { } ship || !TryComp<MapGridComponent>(ship, out var grid))
            return false;

        return TrySeed(ship, id, _map.TileIndicesFor(ship, grid, xform.Coordinates), false, ToPrettyString(carrier).ToString()) == null;
    }

    public LocId? TrySeed(EntityUid ship, ProtoId<TechnovoidStrainPrototype> id, Vector2i? spot, bool force, string by, DiseaseStage stage = DiseaseStage.Hidden)
    {
        if (WhyNot(ship, id, force) is { } reason)
            return reason;

        if (!_prototypes.TryIndex(id, out var strain) || !TryComp<MapGridComponent>(ship, out var grid))
            return "technovoid-strain-no-grid";

        var colony = new StrainColony(strain)
        {
            Started = _timing.CurTime,
            NextSmell = _timing.CurTime + TimeSpan.FromSeconds(40),
            Forced = force,
            By = by,
            Cap = Math.Max(3, Math.Min(strain.Cap, (int) (CountTiles(ship, grid) * Math.Clamp(_cfg.GetCVar(DiseaseCVars.StrainsShare), 0.02f, 1f)))),
        };
        if ((spot is { } wanted && CanTake((ship, grid), strain, wanted, out _) && !IsWall((ship, grid), wanted) ? wanted : PickSpot((ship, grid), colony)) is not { } start)
            return "technovoid-strain-no-spot";

        var comp = EnsureComp<TechnovoidStrainGridComponent>(ship);
        comp.Colonies.Add(colony);
        AddCell((ship, comp), colony, grid, start, null, false);
        if (strain.Source is { } source)
            colony.Source = Spawn(source, _map.GridTileToLocal(ship, grid, start));

        if (stage > DiseaseStage.Hidden)
            Rush((ship, comp), colony, grid, stage);

        _log.Add(LogType.Action, LogImpact.High, $"{strain.ID} strain was brought to {ToPrettyString(ship):grid} by {by}");
        return null;
    }

    public bool Clear(EntityUid ship)
    {
        if (!TryComp<TechnovoidStrainGridComponent>(ship, out var comp))
            return false;

        foreach (var colony in comp.Colonies.ToArray())
        {
            foreach (var spot in colony.Cells.Keys.ToArray())
                RemoveCell((ship, comp), colony, spot, false);

            Finish((ship, comp), colony);
        }

        return true;
    }

    public bool Freeze(EntityUid ship)
    {
        if (!TryComp<TechnovoidStrainGridComponent>(ship, out var comp))
            return false;

        var frozen = !comp.Colonies.All(colony => colony.Frozen);
        foreach (var colony in comp.Colonies)
            colony.Frozen = frozen;

        return frozen;
    }

    public bool Wither(EntityUid ship)
    {
        if (!TryComp<TechnovoidStrainGridComponent>(ship, out var comp))
            return false;

        foreach (var colony in comp.Colonies)
            colony.Withering = true;

        return true;
    }

    public IEnumerable<(EntityUid Ship, StrainColony Colony)> All()
    {
        var query = EntityQueryEnumerator<TechnovoidStrainGridComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            foreach (var colony in comp.Colonies)
                yield return (uid, colony);
        }
    }

    public bool Wear(TileRef tile)
    {
        var grid = tile.GridUid;
        if (IsBase(grid) || !TryComp<MapGridComponent>(grid, out var map))
            return false;

        var id = _tileDefs[tile.Tile.TypeId].ID;
        if (id == LatticeTile.Id || IsVital((grid, map), tile.GridIndices))
            return false;

        if (id == CrackedTile.Id)
            return Hole((grid, map), tile.GridIndices);

        SetTile((grid, map), tile.GridIndices, id == PlatingTile.Id ? CrackedTile : PlatingTile);
        return true;
    }

    private bool IsBase(EntityUid grid)
    {
        return HasComp<SectorLandmarkComponent>(grid)
               || HasComp<ProtectedGridComponent>(grid)
               || HasComp<BecomesStationComponent>(grid) && !HasComp<ShuttleDeedComponent>(grid);
    }

    private int Count()
    {
        var count = 0;
        var query = EntityQueryEnumerator<TechnovoidStrainGridComponent>();
        while (query.MoveNext(out _, out var comp))
        {
            if (comp.Colonies.Any(colony => !colony.Withering))
                count++;
        }

        return count;
    }

    private int CountTiles(EntityUid ship, MapGridComponent grid)
    {
        return _map.GetFilledTileCount((ship, grid));
    }

    private void FindCrews()
    {
        _crewed.Clear();
        var players = EntityQueryEnumerator<ActorComponent, MobStateComponent, TransformComponent>();
        while (players.MoveNext(out _, out var mob, out var xform))
        {
            if (mob.CurrentState != MobState.Dead && xform.GridUid is { } grid)
                _crewed.Add(grid);
        }
    }

    private bool IsMoored(EntityUid ship)
    {
        foreach (var dock in _docking.GetDocks(ship))
        {
            if (dock.Comp.DockedWith is { } other && Transform(other).GridUid is { } grid && !HasComp<ShuttleDeedComponent>(grid))
                return true;
        }

        return false;
    }

    private void SeedRandom(TimeSpan now)
    {
        var every = _cfg.GetCVar(DiseaseCVars.StrainsEvery);
        if (every <= 0f || !_cfg.GetCVar(DiseaseCVars.Strains))
        {
            _nextSeed = null;
            return;
        }

        if (_nextSeed is not { } next || next > now + TimeSpan.FromMinutes(every * 1.5f))
        {
            _nextSeed = now + TimeSpan.FromMinutes(_random.NextFloat(every * 0.7f, every * 1.3f));
            return;
        }

        if (now < next)
            return;

        _nextSeed = now + TimeSpan.FromMinutes(_random.NextFloat(every * 0.7f, every * 1.3f));
        var strains = _prototypes.EnumeratePrototypes<TechnovoidStrainPrototype>().Where(strain => strain.Weight > 0f).ToList();
        var roll = _random.NextFloat(0f, strains.Sum(strain => strain.Weight));
        foreach (var strain in strains)
        {
            roll -= strain.Weight;
            if (roll > 0f)
                continue;

            var ships = _crewed.Where(ship => !HasComp<TechnovoidStrainGridComponent>(ship) && WhyNot(ship, strain.ID, false) == null && !IsMoored(ship) && !HasComp<FTLComponent>(ship)).ToList();
            if (ships.Count > 0)
                TrySeed(_random.Pick(ships), strain.ID, null, false, "nature");

            return;
        }
    }

    private Vector2i? PickSpot(Entity<MapGridComponent> ship, StrainColony colony)
    {
        var tiles = _map.GetAllTiles(ship, ship.Comp).Select(tile => tile.GridIndices).ToList();
        _random.Shuffle(tiles);
        Vector2i? best = null;
        var most = 0f;
        foreach (var tile in tiles.Take(200))
        {
            var ground = Survey(ship, colony, tile);
            if (!ground.Can || ground.Wall)
                continue;

            var favor = ground.Favor;
            if (colony.Strain.Source != null && _map.GetAnchoredEntities(ship.Owner, ship.Comp, tile).MoveNext(out _))
                favor *= 0.02f;

            if (colony.Strain.Deed == StrainDeed.Steer && IsNearHelm(ship, tile))
                favor *= 0.02f;

            if (favor <= most)
                continue;

            best = tile;
            most = favor;
        }

        return best;
    }

    private bool CanTake(Entity<MapGridComponent> ship, TechnovoidStrainPrototype strain, Vector2i spot, out bool wall)
    {
        wall = false;
        var tile = _map.GetTileRef(ship.Owner, ship.Comp, spot);
        if (tile.Tile.IsEmpty || _tileDefs[tile.Tile.TypeId].ID == LatticeTile.Id || IsVital(ship, spot))
            return false;

        wall = IsWall(ship, spot);
        return !wall || strain.Walls;
    }

    private bool IsWall(Entity<MapGridComponent> ship, Vector2i spot)
    {
        var anchored = _map.GetAnchoredEntities(ship.Owner, ship.Comp, spot);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<AirtightComponent>(uid) && !HasComp<DoorComponent>(uid) && !HasComp<DockingComponent>(uid))
                return true;
        }

        return false;
    }

    private bool IsVital(Entity<MapGridComponent> ship, Vector2i spot)
    {
        var anchored = _map.GetAnchoredEntities(ship.Owner, ship.Comp, spot);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<ThrusterComponent>(uid)
                || HasComp<ShuttleConsoleComponent>(uid)
                || HasComp<DockingComponent>(uid)
                || HasComp<PowerSupplierComponent>(uid)
                || HasComp<StrapComponent>(uid))
            {
                return true;
            }
        }

        return false;
    }

    private void Finish(Entity<TechnovoidStrainGridComponent> ent, StrainColony colony)
    {
        Release(ent, colony);
        if (colony.Source is { } source && !TerminatingOrDeleted(source))
            QueueDel(source);

        EnsureComp<TechnovoidWornGridComponent>(ent).CleanUntil = _timing.CurTime + CleanRest;
        ent.Comp.Colonies.Remove(colony);
        if (ent.Comp.Colonies.Count > 0)
            return;

        TellCrew(ent, "technovoid-strain-over");
        RemComp<TechnovoidStrainGridComponent>(ent);
    }

    private void TellCrew(EntityUid ship, string key, PopupType size = PopupType.Medium)
    {
        foreach (var session in Filter.Empty().AddInGrid(ship, EntityManager).Recipients)
        {
            if (session.AttachedEntity is { } player)
                _popup.PopupEntity(Loc.GetString(key), player, player, size);
        }
    }
}
