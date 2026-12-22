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
using Robust.Shared.ContentPack;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server._LuaM.RpPanel;

public sealed partial class RpPanelSystem
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IResourceManager _resources = default!;

    private static readonly ResPath PhrasesPath = new("/rp_phrases.json");
    private static readonly ResPath PhrasesBackupPath = new("/rp_phrases.json.bak");
    private static readonly TimeSpan PhrasesCheckInterval = TimeSpan.FromSeconds(2);

    private static readonly JsonSerializerOptions PhrasesJson = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new PhraseConverter() },
    };

    private Dictionary<string, List<RpPhrase>> _phrases = new();
    private (DateTime Time, long Length)? _phrasesStamp;
    private TimeSpan _nextPhrasesCheck;

    private void InitializePhrases()
    {
        SubscribeNetworkEvent<RpPhraseRequestEvent>(OnPhraseRequest);
        SubscribeNetworkEvent<RpPhraseSaveEvent>(OnPhraseSave);

        if (!TryLoadPhrases(PhrasesPath))
            TryLoadPhrases(PhrasesBackupPath);

        _phrasesStamp = GetPhrasesStamp();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.RealTime < _nextPhrasesCheck)
            return;

        _nextPhrasesCheck = _timing.RealTime + PhrasesCheckInterval;

        var stamp = GetPhrasesStamp();
        if (stamp == null || stamp == _phrasesStamp)
            return;

        _phrasesStamp = stamp;
        if (!TryLoadPhrases(PhrasesPath))
            return;

        Log.Info($"ERP-фразы перечитаны из {PhrasesPath}: наборов {_phrases.Count}");
        foreach (var admin in _admin.ActiveAdmins)
        {
            if (_admin.HasAdminFlag(admin, AdminFlags.Host))
                RaiseNetworkEvent(new RpPhraseStateEvent(CopyPhrases()), admin);
        }
    }

    private string PickPhrase(
        LocalizedDatasetPrototype dataset,
        EntityUid user,
        EntityUid? target,
        bool erp = false,
        int dominance = 0,
        RpErpMood mood = RpErpMood.Passionate,
        float arousal = 0f)
    {
        var name = target == null ? string.Empty : Identity.Name(target.Value, EntityManager, user);

        if (_phrases.TryGetValue(dataset.ID, out var phrases))
        {
            var userSex = GetSex(user);
            var targetSex = target == null ? null : GetSex(target.Value);
            var fitting = phrases.Where(p => p.Fits(userSex, targetSex)).ToList();
            if (fitting.Count > 0)
                return _random.Pick(fitting).Text.Replace(RpCustomEmote.TargetPlaceholder, name);
        }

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
        if (!_admin.HasAdminFlag(player, AdminFlags.Host) || !RpPhraseDatasets.IsEditable(_prototype, ev.Dataset))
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
        RaiseNetworkEvent(new RpPhraseStateEvent(CopyPhrases()), player);
    }

    private static List<RpPhrase> Normalize(IEnumerable<RpPhrase> phrases)
    {
        return phrases
            .Where(p => p.Text != null && Enum.IsDefined(p.User) && Enum.IsDefined(p.Target))
            .Select(p => p with { Text = RpCustomEmote.Sanitize(p.Text, RpPhraseDatasets.MaxLength) })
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

        data.WriteAllText(PhrasesPath, JsonSerializer.Serialize(_phrases, PhrasesJson));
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
            var loaded = JsonSerializer.Deserialize<Dictionary<string, List<RpPhrase>>>(json, PhrasesJson);
            if (loaded == null)
                return false;

            var phrases = new Dictionary<string, List<RpPhrase>>();
            foreach (var (dataset, list) in loaded)
            {
                if (!RpPhraseDatasets.IsEditable(_prototype, dataset))
                {
                    Log.Warning($"{path}: набор {dataset} не найден среди ERP-действий, пропущен");
                    continue;
                }

                var normalized = Normalize(list);
                if (normalized.Count > 0)
                    phrases[dataset] = normalized;
            }

            _phrases = phrases;
            return true;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            Log.Error($"Не удалось прочитать {path}: {e.Message}");
            return false;
        }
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
                    default:
                        reader.Skip();
                        break;
                }
            }

            return new RpPhrase(text, user, target);
        }

        public override void Write(Utf8JsonWriter writer, RpPhrase value, JsonSerializerOptions options)
        {
            if (value.User == RpPhraseSex.Any && value.Target == RpPhraseSex.Any)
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
