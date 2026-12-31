using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Content.Server._Technovoid.Lore;
using Content.Server._NF.GameRule;
using Content.Server._NF.Station.Systems;
using Content.Server.Maps;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Server.Warps;
using Content.Shared._FarHorizons.StarSystem.Helpers;
using Content.Shared._Technovoid.Lore;
using Content.Shared._Technovoid.Names;
using Content.Shared._LuaM.Shuttles;
using Content.Shared.CCVar;
using Content.Shared.Maps;
using Content.Shared.Station.Components;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Enums;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._Technovoid.Names;

public sealed partial class GameNameSystem : SharedGameNameSystem
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private LoreChangesSystem _lore = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private StationRenameWarpsSystems _warps = default!;
    [Dependency] private StationSystem _station = default!;

    private static readonly ResPath FilePath = new("/game_names.json");
    private static readonly ResPath BackupPath = new("/game_names.json.bak");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        IncludeFields = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public override void Initialize()
    {
        base.Initialize();
        _players.PlayerStatusChanged += OnPlayerStatusChanged;
        Reload();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _players.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    public void Reload()
    {
        Apply(TryLoad(FilePath) ?? TryLoad(BackupPath) ?? new List<GameNameChange>());
    }

    public bool Rename(GameNameKind kind, string id, string name, string author)
    {
        if (!TryGetName(kind, id, out var info))
            return false;

        var target = name.Length == 0 ? info.Original : name;
        if (target == info.Current)
            return true;

        var changes = Changes.Where(c => c.Kind != kind || c.Id != id).ToList();
        if (target != info.Original)
            changes.Add(new GameNameChange { Kind = kind, Id = id, Name = target });

        Apply(changes);
        Persist();
        RenameSpawned(kind, info.Current, target);
        RaiseNetworkEvent(new GameNamesEvent(changes));
        _lore.Retitle(GetLoreKind(kind), info.Current, target, author);
        return true;
    }

    protected override void CollectSlots()
    {
        base.CollectSlots();

        foreach (var poi in Prototypes.EnumeratePrototypes<PointOfInterestPrototype>())
        {
            AddSlot(GameNameKind.Station, poi.ID, poi.Name, name => poi.Name = name);
        }

        if (!Prototypes.TryIndex<GameMapPoolPrototype>(_cfg.GetCVar(CCVars.GameMapPool), out var pool))
            return;

        var setupName = _factory.GetComponentName<StationNameSetupComponent>();
        foreach (var mapId in pool.Maps)
        {
            if (!Prototypes.TryIndex(mapId, out var map))
                continue;

            foreach (var (stationId, station) in map.Stations)
            {
                if (station.StationComponentOverrides.TryGetValue(setupName, out var entry) &&
                    entry.Component is StationNameSetupComponent setup)
                {
                    AddSlot(GameNameKind.Station, $"{map.ID}/{stationId}", setup.StationNameTemplate, name => setup.StationNameTemplate = name);
                }
            }
        }
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.InGame && Changes.Count > 0)
            RaiseNetworkEvent(new GameNamesEvent(Changes), args.Session);
    }

    private void RenameSpawned(GameNameKind kind, string from, string to)
    {
        if (kind == GameNameKind.Station)
            RenameStations(from, to);
        else if (kind is GameNameKind.Planet or GameNameKind.Star)
            RenameBodies(from, to);
    }

    private void RenameStations(string from, string to)
    {
        var stations = new List<EntityUid>();
        var grids = new List<EntityUid>();
        var query = AllEntityQuery<MetaDataComponent>();
        while (query.MoveNext(out var uid, out var meta))
        {
            if (!IsNamed(meta.EntityName, from))
                continue;

            if (HasComp<StationDataComponent>(uid))
                stations.Add(uid);
            else if (HasComp<MapGridComponent>(uid) && (meta.EntityName == from || HasComp<SectorLandmarkComponent>(uid)))
                grids.Add(uid);
        }

        foreach (var uid in stations)
        {
            _station.RenameStation(uid, to + Name(uid)[from.Length..], false);
        }

        foreach (var uid in grids)
        {
            _meta.SetEntityName(uid, to + Name(uid)[from.Length..]);
        }

        _warps.SyncWarpPointsToGrids(grids);
        _warps.SyncWarpPointsToStations(stations);
    }

    private void RenameBodies(string from, string to)
    {
        RenameSystems(from, to);

        var bodies = new List<EntityUid>();
        var query = AllEntityQuery<MetaDataComponent>();
        while (query.MoveNext(out var uid, out var meta))
        {
            if (meta.EntityName.Contains(from, StringComparison.Ordinal) &&
                (meta.EntityPrototype?.ID is Planet.PLANET_ENTITY or Star.STAR_ENTITY || HasComp<MapComponent>(uid) || HasComp<WarpPointComponent>(uid)))
            {
                bodies.Add(uid);
            }
        }

        foreach (var uid in bodies)
        {
            _meta.SetEntityName(uid, Name(uid).Replace(from, to, StringComparison.Ordinal));
        }
    }

    private void Persist()
    {
        var data = _resources.UserData;
        if (data.Exists(FilePath))
        {
            if (data.Exists(BackupPath))
                data.Delete(BackupPath);

            data.Rename(FilePath, BackupPath);
        }

        data.WriteAllText(FilePath, JsonSerializer.Serialize(Changes, JsonOptions));
    }

    private List<GameNameChange>? TryLoad(ResPath path)
    {
        if (!_resources.UserData.TryReadAllText(path, out var json))
            return null;

        try
        {
            return JsonSerializer.Deserialize<List<GameNameChange>>(json, JsonOptions);
        }
        catch (JsonException e)
        {
            Log.Error($"Не удалось прочитать {path}: {e.Message}");
            return null;
        }
    }

    private static bool IsNamed(string name, string from)
    {
        return name == from || name.StartsWith(string.Concat(from, " "), StringComparison.Ordinal);
    }

    private static LoreChangeKind GetLoreKind(GameNameKind kind)
    {
        return kind switch
        {
            GameNameKind.Faction or GameNameKind.Department => LoreChangeKind.Faction,
            GameNameKind.Station or GameNameKind.Planet or GameNameKind.Star or GameNameKind.Sector => LoreChangeKind.Place,
            _ => LoreChangeKind.Term,
        };
    }
}
