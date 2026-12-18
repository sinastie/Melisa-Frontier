using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using Content.Server.Administration.Managers;
using Content.Shared._LuaM.RpPanel;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Dataset;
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

    private static readonly JsonSerializerOptions PhrasesJson = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private Dictionary<string, List<string>> _phrases = new();

    private void InitializePhrases()
    {
        SubscribeNetworkEvent<RpPhraseRequestEvent>(OnPhraseRequest);
        SubscribeNetworkEvent<RpPhraseSaveEvent>(OnPhraseSave);

        if (!TryLoadPhrases(PhrasesPath))
            TryLoadPhrases(PhrasesBackupPath);
    }

    private string PickPhrase(LocalizedDatasetPrototype dataset, string target)
    {
        if (_phrases.TryGetValue(dataset.ID, out var phrases) && phrases.Count > 0)
            return _random.Pick(phrases).Replace(RpCustomEmote.TargetPlaceholder, target);

        return Loc.GetString(_random.Pick(dataset.Values), ("target", target));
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

        var phrases = (ev.Phrases ?? [])
            .Select(p => RpCustomEmote.Sanitize(p, RpPhraseDatasets.MaxLength))
            .Where(p => p.Length > 0)
            .Distinct()
            .Take(RpPhraseDatasets.MaxPhrases)
            .ToList();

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

    private Dictionary<string, List<string>> CopyPhrases()
    {
        return _phrases.ToDictionary(p => p.Key, p => new List<string>(p.Value));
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
    }

    private bool TryLoadPhrases(ResPath path)
    {
        if (!_resources.UserData.TryReadAllText(path, out var json))
            return false;

        try
        {
            var phrases = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(json);
            if (phrases == null)
                return false;

            _phrases = phrases;
            return true;
        }
        catch (JsonException e)
        {
            Log.Error($"Не удалось прочитать {path}: {e.Message}");
            return false;
        }
    }
}
