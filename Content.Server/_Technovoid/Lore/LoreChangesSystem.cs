using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Content.Server._Technovoid.Sections;
using Content.Shared._Technovoid.Lore;
using Content.Shared._Technovoid.Sections;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.Server._Technovoid.Lore;

public sealed partial class LoreChangesSystem : EntitySystem
{
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private PlayerSectionsSystem _sections = default!;

    private static readonly ResPath FilePath = new("/lore_changes.json");
    private static readonly ResPath BackupPath = new("/lore_changes.json.bak");
    private static readonly ResPath SeedPath = new("/ServerInfo/_LuaM/Lore/changes.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        IncludeFields = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly List<LoreChange> _changes = new();
    private readonly HashSet<LoreChangesEui> _viewers = new();

    public IReadOnlyList<LoreChange> Changes => _changes;

    public override void Initialize()
    {
        base.Initialize();
        _sections.OnChanged += UpdateViewers;
        Reload();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _sections.OnChanged -= UpdateViewers;
    }

    public List<LoreChange> GetPlayerChanges()
    {
        return _changes
            .Where(c => _sections.IsShown(PlayerSections.Of(c.Kind)) &&
                        _sections.IsShown(c.Done ? PlayerSections.ChangesDone : PlayerSections.ChangesQueue))
            .ToList();
    }

    public void Reload()
    {
        if (!TryLoad(FilePath) && !TryLoad(BackupPath))
            TryLoadSeed();

        UpdateViewers();
    }

    public void AddViewer(LoreChangesEui viewer)
    {
        _viewers.Add(viewer);
    }

    public void RemoveViewer(LoreChangesEui viewer)
    {
        _viewers.Remove(viewer);
    }

    public LoreChange? Save(int id, LoreChangeKind kind, string from, string to, string note, string author)
    {
        var change = _changes.Find(c => c.Id == id);
        if (change == null)
        {
            if (id != 0 || _changes.Count >= LoreChange.MaxChanges)
                return null;

            change = new LoreChange { Id = _changes.Count == 0 ? 1 : _changes.Max(c => c.Id) + 1 };
            _changes.Add(change);
        }

        change.Kind = kind;
        change.From = from;
        change.To = to;
        change.Note = note;
        change.Done &= to.Length > 0;
        change.Author = author;
        change.Updated = DateTime.UtcNow;

        Persist();
        return change;
    }

    public bool SetDone(int id, bool done, string author)
    {
        var change = _changes.Find(c => c.Id == id);
        if (change == null || change.Done == done || (done && change.To.Length == 0))
            return false;

        change.Done = done;
        change.Author = author;
        change.Updated = DateTime.UtcNow;

        Persist();
        return true;
    }

    public void Retitle(LoreChangeKind kind, string from, string to, string author)
    {
        var change = _changes.Find(c => c.Done && c.Kind == kind && c.To == from);
        if (change == null)
        {
            if (_changes.Count >= LoreChange.MaxChanges)
            {
                UpdateViewers();
                return;
            }

            change = new LoreChange
            {
                Id = _changes.Count == 0 ? 1 : _changes.Max(c => c.Id) + 1,
                Kind = kind,
                From = from,
                Done = true,
            };
            _changes.Add(change);
        }
        else if (change.From == to)
        {
            Delete(change.Id);
            return;
        }

        change.To = to;
        change.Author = author;
        change.Updated = DateTime.UtcNow;

        Persist();
    }

    public bool Delete(int id)
    {
        if (_changes.RemoveAll(c => c.Id == id) == 0)
            return false;

        Persist();
        return true;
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

        data.WriteAllText(FilePath, JsonSerializer.Serialize(_changes, JsonOptions));
        UpdateViewers();
    }

    private void UpdateViewers()
    {
        foreach (var viewer in _viewers)
        {
            viewer.StateDirty();
        }
    }

    private bool TryLoad(ResPath path)
    {
        return _resources.UserData.TryReadAllText(path, out var json) && TryLoadJson(json, path.ToString());
    }

    private void TryLoadSeed()
    {
        if (!_resources.TryContentFileRead(SeedPath, out var stream))
            return;

        using var reader = new StreamReader(stream);
        TryLoadJson(reader.ReadToEnd(), SeedPath.ToString());
    }

    private bool TryLoadJson(string json, string source)
    {
        try
        {
            var changes = JsonSerializer.Deserialize<List<LoreChange>>(json, JsonOptions);
            if (changes == null)
                return false;

            _changes.Clear();
            _changes.AddRange(changes);
            return true;
        }
        catch (JsonException e)
        {
            Log.Error($"Не удалось прочитать {source}: {e.Message}");
            return false;
        }
    }
}
