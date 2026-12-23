using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Content.Server.Administration.Managers;
using Content.Shared._LuaM.RpPanel;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Dataset;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Robust.Server.Player;
using Robust.Shared.ContentPack;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server._LuaM.RpPanel;

public sealed partial class RpPanelSystem
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IResourceManager _resources = default!;

    private const string CategoriesKey = "$categories";
    private const string InteractionsKey = "$buttons";
    private const int MaxIdLength = 64;
    private const int MaxNameLength = 64;
    private const int MaxPathLength = 160;
    private const float MinRange = 0.5f;
    private const float MaxRange = 6f;
    private const float StatePhraseChance = 0.7f;

    private static readonly ResPath PhrasesPath = new("/rp_phrases.json");
    private static readonly ResPath PhrasesBackupPath = new("/rp_phrases.json.bak");
    private static readonly TimeSpan PhrasesCheckInterval = TimeSpan.FromSeconds(2);

    private static readonly JsonSerializerOptions PhrasesJson = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
        Converters = { new PhraseConverter(), new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, false) },
    };

    private Dictionary<string, List<RpPhrase>> _phrases = new();
    private (DateTime Time, long Length)? _phrasesStamp;
    private TimeSpan _nextPhrasesCheck;

    private void InitializePhrases()
    {
        SubscribeNetworkEvent<RpPhraseRequestEvent>(OnPhraseRequest);
        SubscribeNetworkEvent<RpPhraseSaveEvent>(OnPhraseSave);
        _players.PlayerStatusChanged += OnPlayerStatusChanged;

        if (!TryLoadPhrases(PhrasesPath))
            TryLoadPhrases(PhrasesBackupPath);

        _phrasesStamp = GetPhrasesStamp();
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _players.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.InGame)
            RaiseNetworkEvent(new RpCatalogEvent(_catalog.Patch), args.Session);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        UpdateConsents();

        if (_timing.RealTime < _nextPhrasesCheck)
            return;

        _nextPhrasesCheck = _timing.RealTime + PhrasesCheckInterval;

        var stamp = GetPhrasesStamp();
        if (stamp == null || stamp == _phrasesStamp)
            return;

        _phrasesStamp = stamp;
        ReloadPhrases();
    }

    public void ReloadPhrases()
    {
        if (!TryLoadPhrases(PhrasesPath))
            return;

        var patch = _catalog.Patch;
        Log.Info($"ERP-фразы перечитаны из {PhrasesPath}: наборов {_phrases.Count}, правок кнопок {patch.Interactions.Count}, правок категорий {patch.Categories.Count}");
        RaiseNetworkEvent(new RpCatalogEvent(patch));
        foreach (var admin in _admin.ActiveAdmins)
        {
            if (_admin.HasAdminFlag(admin, AdminFlags.Host))
                RaiseNetworkEvent(new RpPhraseStateEvent(CopyPhrases()), admin);
        }
    }

    private string? PickPhrase(
        string set,
        EntityUid user,
        EntityUid? target,
        bool erp = false,
        int dominance = 0,
        RpErpMood mood = RpErpMood.Passionate,
        float arousal = 0f,
        RpScene? place = null)
    {
        var name = target == null ? string.Empty : Identity.Name(target.Value, EntityManager, user);

        if (_phrases.TryGetValue(set, out var phrases))
        {
            var userSex = GetSex(user);
            var targetSex = target == null ? null : GetSex(target.Value);
            var scene = place ?? _states.GetScene(user, target ?? user);
            var fitting = phrases.Where(p => p.Fits(userSex, targetSex, scene)).ToList();
            if (fitting.Any(p => p.HasState) && _random.Prob(StatePhraseChance))
                fitting.RemoveAll(p => !p.HasState);

            if (fitting.Count > 0)
                return _random.Pick(fitting).Text.Replace(RpCustomEmote.TargetPlaceholder, name);
        }

        if (!_prototype.TryIndex<LocalizedDatasetPrototype>(set, out var dataset))
            return null;

        if (!erp || dataset.Values.Count == 0)
            return Loc.GetString(_random.Pick(dataset.Values), ("target", name));

        var coreKey = PickErpCoreKey(dataset.Values, dominance, mood);
        var core = Loc.GetString(coreKey, ("target", name));
        if (target == null)
            return core;

        var tailKey = PickErpTailKey(user == target.Value, dominance, mood, arousal);
        if (!Loc.TryGetString(tailKey, out var tail) || string.IsNullOrWhiteSpace(tail))
            return core;

        return string.Concat(core.TrimEnd().TrimEnd('.', '!'), ", ", tail);
    }

    private string PickErpCoreKey(IReadOnlyList<string> values, int dominance, RpErpMood mood)
    {
        if (values.Count < 5)
            return _random.Pick(values);

        var moodIndex = mood switch
        {
            RpErpMood.Tender => 0,
            RpErpMood.Playful => 1,
            RpErpMood.Passionate => 2,
            RpErpMood.Rough => 3,
            _ => 2,
        };

        int index;
        if (dominance <= -70)
        {
            index = _random.Prob(0.75f) ? 4 : mood == RpErpMood.Rough ? 2 : moodIndex;
        }
        else if (dominance <= -35)
        {
            index = _random.Prob(0.55f) ? 4 : mood == RpErpMood.Rough ? 2 : moodIndex;
        }
        else if (dominance >= 70)
        {
            index = _random.Prob(0.8f) ? 3 : mood == RpErpMood.Rough ? 2 : moodIndex;
        }
        else if (dominance >= 35)
        {
            index = mood == RpErpMood.Rough
                ? _random.Prob(0.85f) ? 3 : 2
                : _random.Prob(0.5f) ? 3 : moodIndex;
        }
        else
        {
            if (_random.Prob(0.78f))
            {
                index = moodIndex;
            }
            else
            {
                index = mood switch
                {
                    RpErpMood.Tender => 2,
                    RpErpMood.Playful => _random.Prob(0.5f) ? 0 : 2,
                    RpErpMood.Passionate => _random.Prob(0.5f) ? 0 : 3,
                    RpErpMood.Rough => 2,
                    _ => 2,
                };
            }
        }

        return values[Math.Clamp(index, 0, values.Count - 1)];
    }

    private string PickErpTailKey(bool self, int dominance, RpErpMood mood, float arousal)
    {
        var prefix = self ? "rp-erp-self-tail" : "rp-erp-tail";
        var stance = dominance switch
        {
            <= -35 => "sub",
            >= 35 => "dom",
            _ => "eq",
        };
        var moodSlug = mood switch
        {
            RpErpMood.Tender => "tender",
            RpErpMood.Playful => "playful",
            RpErpMood.Passionate => "passionate",
            RpErpMood.Rough => "rough",
            _ => "passionate",
        };
        var tier = arousal switch
        {
            >= 65f => "high",
            >= 30f => "mid",
            _ => "low",
        };
        var variant = _random.Next(1, 4);
        return $"{prefix}-{stance}-{moodSlug}-{tier}-{variant}";
    }

    private Sex? GetSex(EntityUid uid)
    {
        return TryComp<HumanoidAppearanceComponent>(uid, out var humanoid) ? humanoid.Sex : null;
    }

    private void OnPhraseRequest(RpPhraseRequestEvent ev, EntitySessionEventArgs args)
    {
        if (_admin.HasAdminFlag(args.SenderSession, AdminFlags.Host))
            RaiseNetworkEvent(new RpPhraseStateEvent(CopyPhrases()), args.SenderSession);
    }

    private void OnPhraseSave(RpPhraseSaveEvent ev, EntitySessionEventArgs args)
    {
        var player = args.SenderSession;
        if (!_admin.HasAdminFlag(player, AdminFlags.Host) || !_catalog.IsEditable(ev.Dataset))
            return;

        var phrases = Normalize(ev.Phrases ?? []);

        if (phrases.Count > 0)
        {
            _phrases[ev.Dataset] = phrases;
            _adminLogger.Add(LogType.Action, LogImpact.Low, $"{player.Name} set {phrases.Count} RP phrases for {ev.Dataset}");
        }
        else if (_phrases.Remove(ev.Dataset))
        {
            _adminLogger.Add(LogType.Action, LogImpact.Low, $"{player.Name} reset the RP phrases of {ev.Dataset}");
        }

        PersistPhrases();

        if (ev.Dataset.Contains(RpPanelCatalogSystem.SetSeparator))
        {
            ApplyCustomSets();
            RaiseNetworkEvent(new RpCatalogEvent(_catalog.Patch));
        }

        RaiseNetworkEvent(new RpPhraseStateEvent(CopyPhrases()), player);
    }

    private List<RpPhrase> Normalize(IEnumerable<RpPhrase> phrases)
    {
        return phrases
            .Where(p => p.Text != null && Enum.IsDefined(p.User) && Enum.IsDefined(p.Target))
            .Where(p => IsState(p.UserState) && IsState(p.TargetState))
            .Select(p => p with
            {
                Text = RpCustomEmote.Sanitize(p.Text, RpPhraseDatasets.MaxLength),
                UserState = string.IsNullOrWhiteSpace(p.UserState) ? null : p.UserState,
                TargetState = string.IsNullOrWhiteSpace(p.TargetState) ? null : p.TargetState,
            })
            .Where(p => p.Text.Length > 0)
            .Distinct()
            .Take(RpPhraseDatasets.MaxPhrases)
            .ToList();
    }

    private Dictionary<string, List<RpPhrase>> CopyPhrases()
    {
        return _phrases.ToDictionary(p => p.Key, p => new List<RpPhrase>(p.Value));
    }

    private void PersistPhrases()
    {
        var data = _resources.UserData;
        if (data.Exists(PhrasesPath))
        {
            if (data.Exists(PhrasesBackupPath))
                data.Delete(PhrasesBackupPath);

            data.Rename(PhrasesPath, PhrasesBackupPath);
        }

        var file = new Dictionary<string, object>();
        if (_catalog.Patch.Categories.Count > 0)
            file[CategoriesKey] = _catalog.Patch.Categories;

        if (_catalog.Patch.Interactions.Count > 0)
            file[InteractionsKey] = _catalog.Patch.Interactions;

        foreach (var (set, phrases) in _phrases)
        {
            file[set] = phrases;
        }

        data.WriteAllText(PhrasesPath, JsonSerializer.Serialize(file, PhrasesJson));
        _phrasesStamp = GetPhrasesStamp();
    }

    private (DateTime Time, long Length)? GetPhrasesStamp()
    {
        if (_resources.UserData.RootDir is not { } root)
            return null;

        var file = new FileInfo(Path.Combine(root, PhrasesPath.ToRelativePath().ToString()));
        return file.Exists ? (file.LastWriteTimeUtc, file.Length) : null;
    }

    private bool TryLoadPhrases(ResPath path)
    {
        if (!_resources.UserData.TryReadAllText(path, out var json))
            return false;

        try
        {
            var file = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json, PhrasesJson);
            if (file == null)
                return false;

            var patch = new RpCatalogPatch
            {
                Categories = ReadPatches<RpCategoryPatch>(file, CategoriesKey, NormalizeCategory),
                Interactions = ReadPatches<RpInteractionPatch>(file, InteractionsKey, NormalizeInteraction),
            };
            var loaded = file
                .Where(p => p.Key is not (CategoriesKey or InteractionsKey))
                .ToDictionary(p => p.Key, p => p.Value.Deserialize<List<RpPhrase>>(PhrasesJson) ?? []);

            _catalog.Apply(patch);
            foreach (var id in patch.Interactions.Keys.Where(id => !_catalog.TryGetInteraction(id, out _))
                         .Concat(patch.Categories.Keys.Where(id => !_catalog.TryGetCategory(id, out _))))
            {
                Log.Warning($"{path}: {id} пропущено, у новой кнопки нужны name и существующая category, у новой категории name");
            }

            var phrases = new Dictionary<string, List<RpPhrase>>();
            foreach (var (dataset, list) in loaded)
            {
                if (!_catalog.IsEditable(dataset))
                {
                    Log.Warning($"{path}: набор {dataset} не найден среди ERP-действий, пропущен");
                    continue;
                }

                var normalized = Normalize(list);
                if (normalized.Count > 0)
                    phrases[dataset] = normalized;
            }

            _phrases = phrases;
            ApplyCustomSets();
            return true;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            Log.Error($"Не удалось прочитать {path}: {e.Message}");
            return false;
        }
    }

    private void ApplyCustomSets()
    {
        _catalog.Apply(_catalog.Patch with
        {
            Sets = _phrases.Keys.Where(set => set.Contains(RpPanelCatalogSystem.SetSeparator)).ToHashSet(),
        });
    }

    private static Dictionary<string, T> ReadPatches<T>(
        Dictionary<string, JsonElement> file,
        string key,
        Func<T, T> normalize) where T : class
    {
        if (!file.TryGetValue(key, out var element))
            return new Dictionary<string, T>();

        return (element.Deserialize<Dictionary<string, T?>>(PhrasesJson) ?? [])
            .Where(p => p.Value != null && p.Key.Length is > 0 and <= MaxIdLength && p.Key.All(IsIdChar))
            .ToDictionary(p => p.Key, p => normalize(p.Value!));
    }

    private static bool IsIdChar(char c)
    {
        return char.IsAsciiLetterOrDigit(c) || c == '_';
    }

    private static RpCategoryPatch NormalizeCategory(RpCategoryPatch patch)
    {
        return patch with { Name = NormalizeName(patch.Name), Icon = NormalizeIcon(patch.Icon) };
    }

    private RpInteractionPatch NormalizeInteraction(RpInteractionPatch patch)
    {
        return patch with
        {
            Name = NormalizeName(patch.Name),
            Icon = NormalizeIcon(patch.Icon),
            Range = patch.Range is { } range ? Math.Clamp(range, MinRange, MaxRange) : null,
            Moan = patch.Moan is { } moan ? Math.Clamp(moan, 0f, 1f) : null,
            UserState = IsState(patch.UserState) ? patch.UserState : null,
            TargetState = IsState(patch.TargetState) ? patch.TargetState : null,
        };
    }

    private bool IsState(string? text)
    {
        if (RpStateRule.TryParse(text, out _))
            return true;

        Log.Warning($"ERP-панель: не понято условие \"{text}\", пропущено");
        return false;
    }

    private static string? NormalizeName(string? name)
    {
        var clean = RpCustomEmote.Sanitize(name ?? string.Empty, MaxNameLength);
        return clean.Length > 0 ? clean : null;
    }

    private static string? NormalizeIcon(string? icon)
    {
        return icon is { Length: > 0 and <= MaxPathLength }
               && !icon.Contains("..")
               && icon.All(c => IsIdChar(c) || c is '-' or '/' or '.' or ':' or ' ')
            ? icon
            : null;
    }

    private sealed class PhraseConverter : JsonConverter<RpPhrase>
    {
        public override RpPhrase Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String)
                return new RpPhrase(reader.GetString() ?? string.Empty);

            if (reader.TokenType != JsonTokenType.StartObject)
                throw new JsonException("фраза должна быть строкой или объектом с полем text");

            var text = string.Empty;
            var user = RpPhraseSex.Any;
            var target = RpPhraseSex.Any;
            string? userState = null;
            string? targetState = null;

            while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
            {
                var property = reader.GetString()?.ToLowerInvariant();
                reader.Read();

                switch (property)
                {
                    case "text":
                        text = reader.GetString() ?? string.Empty;
                        break;
                    case "user":
                        user = ParseSex(reader.GetString());
                        break;
                    case "target":
                        target = ParseSex(reader.GetString());
                        break;
                    case "userstate":
                        userState = reader.GetString();
                        break;
                    case "targetstate":
                        targetState = reader.GetString();
                        break;
                    default:
                        reader.Skip();
                        break;
                }
            }

            return new RpPhrase(text, user, target, userState, targetState);
        }

        public override void Write(Utf8JsonWriter writer, RpPhrase value, JsonSerializerOptions options)
        {
            if (value is { User: RpPhraseSex.Any, Target: RpPhraseSex.Any, HasState: false })
            {
                writer.WriteStringValue(value.Text);
                return;
            }

            writer.WriteStartObject();
            writer.WriteString("text", value.Text);

            if (value.User != RpPhraseSex.Any)
                writer.WriteString("user", value.User.ToString().ToLowerInvariant());

            if (value.Target != RpPhraseSex.Any)
                writer.WriteString("target", value.Target.ToString().ToLowerInvariant());

            if (value.UserState != null)
                writer.WriteString("userState", value.UserState);

            if (value.TargetState != null)
                writer.WriteString("targetState", value.TargetState);

            writer.WriteEndObject();
        }

        private static RpPhraseSex ParseSex(string? value)
        {
            return !int.TryParse(value, out _) && Enum.TryParse<RpPhraseSex>(value, true, out var sex) && Enum.IsDefined(sex)
                ? sex
                : throw new JsonException($"неизвестный пол \"{value}\", нужно any, female или male");
        }
    }
}
