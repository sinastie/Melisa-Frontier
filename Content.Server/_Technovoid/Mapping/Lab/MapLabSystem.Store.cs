using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Content.Shared._LuaM.CCVar;
using Content.Shared._Technovoid.Mapping.Lab;
using Robust.Shared.ContentPack;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Utility;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Content.Server._Technovoid.Mapping.Lab;

public sealed partial class MapLabSystem
{
    [Dependency] private GridKeepSystem _keep = default!;
    [Dependency] private IResourceManager _resources = default!;

    public static readonly ResPath Folder = new("/map_lab");
    private const string Index = "work.json";
    private const string FreshIndex = "work.tmp";
    private const int FolderLength = 40;
    private const int KeptAutosaves = 5;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        IncludeFields = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly Dictionary<string, Work> _works = new(StringComparer.OrdinalIgnoreCase);
    private Task _writes = Task.CompletedTask;
    private int _revision;

    public void Freeze()
    {
        KeepAll();
        _writes.Wait();
    }

    public bool Save(EntityUid uid, ICommonSession session)
    {
        return Save(uid, session.UserId, session.Name, false);
    }

    private void KeepAll()
    {
        foreach (var uid in _grids.Keys.ToArray())
            Keep(uid);
    }

    private void Keep(EntityUid uid)
    {
        if (!_grids.TryGetValue(uid, out var grid))
            return;

        foreach (var user in grid.Builders.Keys.ToArray())
            Keep(uid, user);
    }

    private void Keep(EntityUid uid, NetUserId user)
    {
        if (_grids.TryGetValue(uid, out var grid) && grid.Builders.TryGetValue(user, out var name) &&
            grid.Stamps.GetValueOrDefault(user)?.Kept != grid.Edits)
            Save(uid, user, name, true);
    }

    private bool Save(EntityUid uid, NetUserId user, string name, bool auto)
    {
        if (TerminatingOrDeleted(uid) || !HasComp<MapGridComponent>(uid) || _keep.Snapshot(uid, out var lost) is not { } node)
            return false;

        if (lost.Count > 0)
            Log.Warning($"{name} saves {ToPrettyString(uid)} without {string.Join(", ", lost.Select(pair => $"{pair.Key} x{pair.Value}"))}");

        var grid = _grids.GetOrNew(uid);
        var label = Label(uid);
        if (!grid.Stamps.TryGetValue(user, out var stamp))
        {
            if (label.Length == 0)
                label = Loc.GetString("maplab-draft", ("date", DateTime.Now.ToString("dd.MM HH-mm", CultureInfo.InvariantCulture)));

            stamp = new Stamp { Work = NewWork(user, name, label) };
            grid.Stamps[user] = stamp;
        }

        var work = stamp.Work;
        if (label.Length > 0)
            work.Label = label;

        work.Kind = grid.Kind;
        var version = new WorkVersion { Number = NextNumber(work), At = DateTime.UtcNow, Auto = auto };
        work.Versions.Add(version);
        _works[work.Id] = work;

        var outdated = Outdated(work, true, KeptAutosaves).Concat(Outdated(work, false, Math.Max(1, _cfg.GetCVar(LuaMCVars.MapLabVersions)))).ToList();
        work.Versions.RemoveAll(outdated.Contains);

        var edits = grid.Edits;
        stamp.Kept = edits;
        var index = JsonSerializer.Serialize(work, JsonOptions);
        _writes = _writes.ContinueWith(_ =>
        {
            var written = Write(work.Id, version.Number, node, index, outdated);
            _done.Enqueue(() => Finish(uid, user, stamp, version, edits, written));
        }, TaskScheduler.Default);
        return true;
    }

    private void Finish(EntityUid uid, NetUserId user, Stamp stamp, WorkVersion version, int edits, bool written)
    {
        _revision++;
        _players.TryGetSessionById(user, out var session);
        if (!written)
        {
            stamp.Kept = -1;
            stamp.Work.Versions.Remove(version);
            if (stamp.Work.Versions.Count == 0)
                _works.Remove(stamp.Work.Id);

            if (session != null)
                Tell(session, Loc.GetString("maplab-notice-write-failed", ("name", stamp.Work.Label)), MapLabNoticeKind.Bad, uid);

            return;
        }

        Log.Info($"Saved {stamp.Work.Id} version {version.Number}, auto: {version.Auto}");
        if (version.Auto)
            return;

        stamp.Version = version.Number;
        stamp.Edits = edits;
        stamp.At = version.At;
        if (session != null && !TerminatingOrDeleted(uid))
            Tell(session, Loc.GetString("maplab-notice-saved", ("name", stamp.Work.Label), ("version", version.Number)), grid: uid, wave: true);
    }

    private bool Write(string id, int number, MappingDataNode node, string index, List<WorkVersion> outdated)
    {
        var data = _resources.UserData;
        var folder = Folder / id;
        var fresh = folder / $"{number}.tmp";
        try
        {
            data.CreateDir(folder);
            using (var writer = data.OpenWriteText(fresh))
            {
                var stream = new YamlStream { new YamlDocument(node.ToYaml()) };
                stream.Save(new YamlMappingFix(new Emitter(writer)), false);
            }

            data.Rename(fresh, FileOf(id, number));
            data.WriteAllText(folder / FreshIndex, index);
            data.Delete(folder / Index);
            data.Rename(folder / FreshIndex, folder / Index);
        }
        catch (Exception e)
        {
            Log.Error($"Failed to write {id} version {number}: {e}");
            return false;
        }

        foreach (var version in outdated)
        {
            try
            {
                data.Delete(FileOf(id, version.Number));
            }
            catch (Exception e)
            {
                Log.Error($"Failed to delete {id} version {version.Number}: {e}");
            }
        }

        return true;
    }

    private void LoadWorks()
    {
        var data = _resources.UserData;
        if (!data.IsDir(Folder))
            return;

        foreach (var owner in data.DirectoryEntries(Folder).ToArray())
        {
            if (!data.IsDir(Folder / owner))
                continue;

            foreach (var name in data.DirectoryEntries(Folder / owner).ToArray())
                LoadWork($"{owner}/{name}");
        }
    }

    private void LoadWork(string id)
    {
        var data = _resources.UserData;
        var folder = Folder / id;
        try
        {
            if (!data.TryReadAllText(folder / Index, out var text) && !data.TryReadAllText(folder / FreshIndex, out text) ||
                JsonSerializer.Deserialize<Work>(text, JsonOptions) is not { } work)
                return;

            work.Id = id;
            work.Versions.RemoveAll(version => !data.Exists(FileOf(id, version.Number)));
            if (work.Versions.Count > 0)
                _works[id] = work;
        }
        catch (Exception e)
        {
            Log.Error($"Failed to read {id}: {e}");
        }
    }

    private Work NewWork(NetUserId user, string name, string label)
    {
        var home = $"{Slug(name)}/{Slug(label)}";
        var id = home;
        for (var i = 2; _works.ContainsKey(id) || _resources.UserData.Exists(Folder / id); i++)
            id = $"{home}-{i}";

        var work = new Work { Id = id, Label = label, Owner = name, OwnerId = user.UserId };
        _works[id] = work;
        return work;
    }

    private int NextNumber(Work work)
    {
        var number = work.Versions.Count == 0 ? 1 : work.Versions.Max(version => version.Number) + 1;
        while (_resources.UserData.Exists(FileOf(work.Id, number)))
            number++;

        return number;
    }

    private List<MapLabFile> Works(ICommonSession session)
    {
        var now = DateTime.UtcNow;
        return _works.Values
            .Where(work => work.Versions.Count > 0)
            .OrderByDescending(work => work.Versions[^1].At)
            .Select(work => new MapLabFile
            {
                Id = work.Id,
                Label = work.Label,
                Author = work.Owner,
                Mine = work.OwnerId == session.UserId.UserId,
                Kind = work.Kind,
                Versions = work.Versions
                    .OrderByDescending(version => version.Number)
                    .Select(version => new MapLabVersion(version.Number, (now - version.At).TotalSeconds, version.Auto))
                    .ToList(),
            })
            .ToList();
    }

    private static IEnumerable<WorkVersion> Outdated(Work work, bool auto, int kept)
    {
        return work.Versions.Where(version => version.Auto == auto).OrderByDescending(version => version.Number).Skip(kept);
    }

    private static ResPath FileOf(string id, int number)
    {
        return Folder / id / $"{number}.yml";
    }

    private static string Slug(string text)
    {
        var slug = Regex.Replace(text, @"[^\w]+", "-").Trim('-');
        if (slug.Length > FolderLength)
            slug = slug[..FolderLength].TrimEnd('-');

        return slug.Length == 0 ? FreshName : slug;
    }

    private sealed class Work
    {
        [JsonIgnore]
        public string Id = string.Empty;
        public string Label = string.Empty;
        public MapLabKind Kind;
        public string Owner = string.Empty;
        public Guid OwnerId;
        public List<WorkVersion> Versions = new();
    }

    private sealed class WorkVersion
    {
        public int Number;
        public DateTime At;
        public bool Auto;
    }

    private sealed class Stamp
    {
        public required Work Work;
        public int Version;
        public int Edits = -1;
        public int Kept = -1;
        public DateTime At;
    }
}
