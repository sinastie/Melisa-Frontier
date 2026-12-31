using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server._Mono.Cleanup;
using Content.Server.VendingMachines;
using Content.Shared._LuaM.CCVar;
using Content.Shared._NF.Bank.Components;
using Content.Shared.Fluids.Components;
using Content.Shared.Ghost;
using Content.Shared.Mind.Components;
using Content.Shared.Projectiles;
using Content.Shared.Shuttles.Components;
using Content.Shared.SmartFridge;
using Content.Shared.VendingMachines;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Spawners;
using Robust.Shared.Utility;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;
using Content.Server._LuaM.Mapping;

namespace Content.Server._Technovoid.Mapping;

public sealed partial class GridKeepSystem
{
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private CleanGridLoaderSystem _clean = default!;
    [Dependency] private MapLoaderSystem _loader = default!;
    [Dependency] private SharedSmartFridgeSystem _fridges = default!;
    [Dependency] private VendingMachineSystem _vending = default!;

    private const string Extension = ".yml";
    private const string Stamp = "yyyyMMdd-HHmmssfff";
    private const string NoEntity = "invalid";
    public static readonly ResPath Folder = new("/kept_grids");
    private static readonly ResPath Backups = Folder / "copies";
    private static readonly HashSet<string> Forgotten = new() { "DeadDrop", "Joint", "JointRelayTarget", "StationMember" };
    private static readonly HashSet<string> DockedState = new() { "Airtight", "Door", "DoorBolt", "Occluder", "Physics" };

    private readonly HashSet<EntityUid> _asked = new();
    private Task _writes = Task.CompletedTask;

    public int SaveAll(bool force = false)
    {
        var saved = 0;
        var query = AllEntityQuery<KeptGridComponent>();
        while (query.MoveNext(out var uid, out var kept))
        {
            if (Save((uid, kept), force))
                saved++;
        }

        return saved;
    }

    public bool Save(Entity<KeptGridComponent> ent, bool force = false)
    {
        force |= ent.Comp.Due != null;
        ent.Comp.Due = null;
        if (!_enabled || ent.Comp.Frozen || HasComp<FTLComponent>(ent) || !TryComp<MapGridComponent>(ent, out var grid))
            return false;

        var before = ent.Comp.Tiles;
        var tiles = _map.GetFilledTileCount((ent.Owner, grid));
        if (!force && tiles * 2 < before)
        {
            Announce("grid-keep-wrecked", ent.Comp.Key, Name(ent));
            return false;
        }

        ent.Comp.Tiles = tiles;
        if (Snapshot(ent, out var lost) is not { } node)
        {
            ent.Comp.Tiles = before;
            Announce("grid-keep-failed", ent.Comp.Key, Name(ent));
            return false;
        }

        if (lost.Count > 0)
            Log.Warning($"Kept grid {ent.Comp.Key} is saved without {string.Join(", ", lost.Select(pair => $"{pair.Key} x{pair.Value}"))}");

        var key = ent.Comp.Key;
        _writes = _writes.ContinueWith(_ => Write(key, node), TaskScheduler.Default);
        return true;
    }

    public MappingDataNode? Snapshot(EntityUid grid, out Dictionary<string, int> lost)
    {
        lost = new Dictionary<string, int>();
        var options = new SerializationOptions
        {
            MissingEntityBehaviour = MissingEntityBehaviour.Ignore,
            EntityExceptionBehaviour = EntityExceptionBehaviour.IgnoreEntityAndChildren,
            ErrorOnOrphan = false,
            LogAutoInclude = null,
            Category = FileCategory.Grid,
        };

        _asked.Clear();
        _loader.OnIsSerializable += Keep;
        try
        {
            var (node, category) = _loader.SerializeEntitiesRecursive(new HashSet<EntityUid> { grid }, options);
            if (category != FileCategory.Grid)
            {
                Log.Error($"Kept grid {ToPrettyString(grid)} was serialized as {category}");
                return null;
            }

            var stored = Clean(node);
            foreach (var group in _asked.GroupBy(uid => Prototype(uid)?.ID ?? string.Empty))
            {
                var missing = group.Count() - stored.GetValueOrDefault(group.Key);
                if (missing > 0)
                    lost[group.Key] = missing;
            }

            return node;
        }
        catch (Exception e)
        {
            Log.Error($"Failed to serialize kept grid {ToPrettyString(grid)}: {e}");
            return null;
        }
        finally
        {
            _loader.OnIsSerializable -= Keep;
            _asked.Clear();
        }
    }

    public bool TryRestore(string key, MapId map, [NotNullWhen(true)] out Entity<MapGridComponent>? grid, (Vector2 Position, Angle Rotation)? place = null)
    {
        grid = null;
        if (!_enabled || Find(key) != null)
            return false;

        _writes.Wait();
        if (!_resources.UserData.Exists(Live(key)))
            return false;

        try
        {
            var options = DeserializationOptions.Default with { LogInvalidEntities = false };
            if (!_clean.TryLoadGrid(map, Live(key), options, Vector2.Zero, Angle.Zero, out grid, out var report, out var error))
            {
                Log.Error($"Failed to load kept grid {key}: {error}");
                Announce("grid-keep-broken", key, key);
                return false;
            }

            Log.Info($"Loaded kept grid {key}, skipped prototypes: {string.Join(", ", report.Missing.Keys)}");
        }
        catch (Exception e)
        {
            Log.Error($"Failed to load kept grid {key}: {e}");
            Announce("grid-keep-broken", key, key);
            grid = null;
            return false;
        }

        var kept = EnsureComp<KeptGridComponent>(grid.Value);
        kept.Key = key;
        kept.Tiles = _map.GetFilledTileCount(grid.Value);
        EnsureComp<CleanupImmuneComponent>(grid.Value);
        if (place is { } spot)
            _transform.SetLocalPositionRotation(grid.Value, spot.Position, spot.Rotation);

        Restock(grid.Value);
        return true;
    }

    public void Remember(EntityUid grid, string key)
    {
        EnsureComp<GridOriginComponent>(grid).Key = key;
    }

    public void Swap(string key, MapId map, List<EntityUid> grids)
    {
        for (var i = 0; i < grids.Count; i++)
        {
            var name = i == 0 ? key : $"{key}-{i + 1}";
            var xform = Transform(grids[i]);
            if (TryRestore(name, map, out var kept, (xform.LocalPosition, xform.LocalRotation)))
            {
                Del(grids[i]);
                grids[i] = kept.Value;
            }

            Remember(grids[i], name);
        }
    }

    public List<EntityUid> RestoreLoose(MapId map)
    {
        var grids = new List<EntityUid>();
        foreach (var key in Stored().Where(key => key.StartsWith(Loose, StringComparison.Ordinal)))
        {
            if (TryRestore(key, map, out var grid))
                grids.Add(grid.Value);
        }

        return grids;
    }

    public List<string> Stored()
    {
        _writes.Wait();
        return Names(Folder).Order().ToList();
    }

    public List<string> Copies(string key)
    {
        _writes.Wait();
        return CopiesOf(key);
    }

    public bool Undo(string key, string? copy = null)
    {
        var copies = Copies(key);
        copy ??= copies.FirstOrDefault();
        if (copy == null || !copies.Contains(copy))
            return false;

        var data = _resources.UserData;
        var fresh = Folder / $"{key}.undo";
        data.Rename(Backups / (copy + Extension), fresh);
        Archive(key);
        data.Rename(fresh, Live(key));
        if (Find(key) is { } live)
            live.Comp.Frozen = true;

        return true;
    }

    public bool Forget(string key)
    {
        var live = Find(key);
        if (live == null && !Stored().Contains(key))
            return false;

        if (live is { } ent)
        {
            QueueDel(ent.Comp.Marker);
            Unmark(ent);
        }
        else
        {
            Archive(key);
        }

        return true;
    }

    private static ResPath Live(string key)
    {
        return Folder / (key + Extension);
    }

    private IEnumerable<string> Names(ResPath folder)
    {
        var data = _resources.UserData;
        return data.Exists(folder)
            ? data.DirectoryEntries(folder)
                .Where(name => name.EndsWith(Extension, StringComparison.Ordinal))
                .Select(name => name[..^Extension.Length])
            : Array.Empty<string>();
    }

    private List<string> CopiesOf(string key)
    {
        return Names(Backups)
            .Where(name => name.Length == key.Length + 1 + Stamp.Length && name.StartsWith(key + "-", StringComparison.Ordinal))
            .OrderDescending()
            .ToList();
    }

    private void Retire(string key)
    {
        _writes = _writes.ContinueWith(_ => Archive(key), TaskScheduler.Default);
    }

    private void Write(string key, MappingDataNode node)
    {
        var data = _resources.UserData;
        var fresh = Folder / $"{key}.new";
        try
        {
            data.CreateDir(Folder);
            using (var writer = data.OpenWriteText(fresh))
            {
                var stream = new YamlStream { new YamlDocument(node.ToYaml()) };
                stream.Save(new YamlMappingFix(new Emitter(writer)), false);
            }

            Archive(key);
            data.Rename(fresh, Live(key));
        }
        catch (Exception e)
        {
            Log.Error($"Failed to write kept grid {key}: {e}");
        }
    }

    private void Archive(string key)
    {
        var data = _resources.UserData;
        if (!data.Exists(Live(key)))
            return;

        try
        {
            data.CreateDir(Backups);
            data.Rename(Live(key), Backups / $"{key}-{DateTime.Now.ToString(Stamp, CultureInfo.InvariantCulture)}{Extension}");
            foreach (var name in CopiesOf(key).Skip(Math.Max(1, _cfg.GetCVar(LuaMCVars.GridKeepCopies))))
                data.Delete(Backups / (name + Extension));
        }
        catch (Exception e)
        {
            Log.Error($"Failed to archive kept grid {key}: {e}");
        }
    }

    private void Restock(EntityUid grid)
    {
        var machines = AllEntityQuery<VendingMachineComponent, TransformComponent>();
        while (machines.MoveNext(out var uid, out var machine, out var xform))
        {
            if (xform.GridUid == grid)
                _vending.RestockInventoryFromPrototype(uid, machine, machine.InitialStockQuality);
        }

        var fridges = AllEntityQuery<SmartFridgeComponent, TransformComponent>();
        while (fridges.MoveNext(out var uid, out var fridge, out var xform))
        {
            if (xform.GridUid == grid)
                _fridges.Recount((uid, fridge));
        }
    }

    private void Keep(Entity<MetaDataComponent> ent, ref bool serializable)
    {
        if (!serializable)
            return;

        serializable = !(HasComp<ActorComponent>(ent)
            || HasComp<BankAccountComponent>(ent)
            || HasComp<GhostComponent>(ent)
            || HasComp<ProjectileComponent>(ent)
            || HasComp<PuddleComponent>(ent)
            || HasComp<TimedDespawnComponent>(ent)
            || TryComp<MindContainerComponent>(ent, out var mind) && mind.HasMind);

        if (serializable)
            _asked.Add(ent);
    }

    private static Dictionary<string, int> Clean(MappingDataNode root)
    {
        var stored = new Dictionary<string, int>();
        foreach (var group in root.Get<SequenceDataNode>("entities").Cast<MappingDataNode>())
        {
            var entities = group.Get<SequenceDataNode>("entities");
            stored[group.Get<ValueDataNode>("proto").Value] = entities.Count;
            foreach (var entity in entities.Cast<MappingDataNode>())
            {
                if (entity.TryGet<SequenceDataNode>("components", out var components))
                    CleanComponents(components);
            }
        }

        return stored;
    }

    private static void CleanComponents(SequenceDataNode components)
    {
        var docked = components.Cast<MappingDataNode>().Any(comp => comp.Has("dockedWith"));
        for (var i = components.Count - 1; i >= 0; i--)
        {
            var comp = (MappingDataNode) components[i];
            var type = comp.Get<ValueDataNode>("type").Value;
            if (Forgotten.Contains(type) || docked && DockedState.Contains(type))
            {
                components.RemoveAt(i);
                continue;
            }

            if (type == "Transform")
                continue;

            if (type == "Docking")
            {
                comp.Remove("dockedWith");
                comp.Remove("dockJointId");
            }

            Purge(comp);
        }
    }

    private static bool Purge(DataNode node)
    {
        switch (node)
        {
            case ValueDataNode value:
                return value.Value == NoEntity;
            case SequenceDataNode list:
                for (var i = list.Count - 1; i >= 0; i--)
                {
                    if (Purge(list[i]))
                        list.RemoveAt(i);
                }

                return false;
            case MappingDataNode mapping:
                foreach (var (key, child) in mapping.ToArray())
                {
                    if (key == NoEntity || Purge(child))
                        mapping.Remove(key);
                }

                return false;
            default:
                return false;
        }
    }
}
