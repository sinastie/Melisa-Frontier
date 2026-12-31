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

public sealed partial class LoreSystem : EntitySystem
{
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private PlayerSectionsSystem _sections = default!;

    private static readonly ResPath FilePath = new("/lore.json");
    private static readonly ResPath BackupPath = new("/lore.json.bak");
    private static readonly ResPath SeedPath = new("/ServerInfo/_LuaM/Lore/seed.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        IncludeFields = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly List<LoreBlock> _blocks = new();
    private readonly HashSet<LoreEditorEui> _editors = new();

    public IReadOnlyList<LoreBlock> Blocks => _blocks;

    public override void Initialize()
    {
        base.Initialize();

        if (!TryLoad(FilePath) && !TryLoad(BackupPath))
            TryLoadSeed();

        _sections.OnChanged += UpdateEditors;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _sections.OnChanged -= UpdateEditors;
    }

    public List<LoreBlock> GetPlayerBlocks()
    {
        return _blocks
            .Where(b => !b.Hidden && !string.IsNullOrWhiteSpace(b.PlayerText) && _sections.IsShown(PlayerSections.Of(b.Kind)))
            .Select(b => new LoreBlock
            {
                Id = b.Id,
                Kind = b.Kind,
                Title = b.Title,
                Text = b.PlayerText!,
                Author = b.Author,
                Updated = b.Updated,
            })
            .ToList();
    }

    public void AddEditor(LoreEditorEui editor)
    {
        _editors.Add(editor);
    }

    public void RemoveEditor(LoreEditorEui editor)
    {
        _editors.Remove(editor);
    }

    public LoreBlock? Save(int id, LoreBlockKind kind, string title, string text, string playerText, bool hidden, string author)
    {
        var block = id == 0 ? null : _blocks.Find(b => b.Id == id);
        if (id != 0 && block == null)
            return null;

        if (block == null && _blocks.Count >= LoreBlock.MaxBlocks)
            return null;

        var total = title.Length + text.Length + playerText.Length +
                    _blocks.Where(b => b != block).Sum(b => b.Title.Length + b.Text.Length + (b.PlayerText?.Length ?? 0));
        if (total > LoreBlock.MaxTotalLength)
            return null;

        if (block == null)
        {
            block = new LoreBlock { Id = _blocks.Count == 0 ? 1 : _blocks.Max(b => b.Id) + 1 };
            _blocks.Add(block);
        }

        block.Kind = kind;
        block.Title = title;
        block.Text = text;
        block.PlayerText = playerText;
        block.Hidden = hidden;
        block.Author = author;
        block.Updated = DateTime.UtcNow;

        Persist();
        return block;
    }

    public bool Delete(int id)
    {
        if (_blocks.RemoveAll(b => b.Id == id) == 0)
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

        data.WriteAllText(FilePath, JsonSerializer.Serialize(_blocks, JsonOptions));
        UpdateEditors();
    }

    private void UpdateEditors()
    {
        foreach (var editor in _editors)
        {
            editor.StateDirty();
        }
    }

    private bool TryLoad(ResPath path)
    {
        if (!_resources.UserData.TryReadAllText(path, out var json))
            return false;

        return TryLoadJson(json, path.ToString());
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
            var blocks = JsonSerializer.Deserialize<List<LoreBlock>>(json, JsonOptions);
            if (blocks == null || blocks.Count == 0)
                return false;

            foreach (var block in blocks)
            {
                block.PlayerText ??= block.Text;
            }

            _blocks.Clear();
            _blocks.AddRange(blocks);
            return true;
        }
        catch (JsonException e)
        {
            Log.Error($"Не удалось прочитать {source}: {e.Message}");
            return false;
        }
    }
}
