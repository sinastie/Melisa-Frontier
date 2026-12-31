using System.Linq;
using System.Text.Json;
using Content.Server._Technovoid.Sections;
using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Shared._Technovoid.RulesEditor;
using Content.Shared._Technovoid.Sections;
using Content.Shared.Administration;
using Content.Shared.Guidebook;
using Robust.Server.Player;
using Robust.Shared.ContentPack;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._Technovoid.RulesEditor;

public sealed partial class RulesTextSystem : EntitySystem
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private PlayerSectionsSystem _sections = default!;

    private static readonly ResPath FilePath = new("/server_rules.json");
    private static readonly ResPath BackupPath = new("/server_rules.json.bak");
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private Dictionary<string, string> _texts = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<RulesTextSaveEvent>(OnSave);
        _players.PlayerStatusChanged += OnPlayerStatusChanged;
        _admin.OnPermsChanged += OnPermsChanged;
        _sections.OnChanged += SendAll;

        if (_resources.UserData.Exists(FilePath))
            _texts = TryLoad(FilePath) ?? TryLoad(BackupPath) ?? _texts;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _players.PlayerStatusChanged -= OnPlayerStatusChanged;
        _admin.OnPermsChanged -= OnPermsChanged;
        _sections.OnChanged -= SendAll;
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.InGame)
            Send(args.Session);
    }

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (args.Player.Status == SessionStatus.InGame)
            Send(args.Player);
    }

    private void Send(ICommonSession session)
    {
        var texts = _texts
            .Where(t => _sections.CanSee(session, PlayerSections.OfGuide(t.Key)))
            .ToDictionary(t => t.Key, t => t.Value);
        RaiseNetworkEvent(new RulesTextsEvent(texts), session);
    }

    private void SendAll()
    {
        foreach (var session in _players.Sessions)
        {
            if (session.Status == SessionStatus.InGame)
                Send(session);
        }
    }

    private void OnSave(RulesTextSaveEvent args, EntitySessionEventArgs session)
    {
        if (!_admin.HasAdminFlag(session.SenderSession, AdminFlags.Host) ||
            !_proto.TryIndex<GuideEntryPrototype>(args.Id, out var guide) ||
            !guide.RuleEntry)
        {
            return;
        }

        if (args.Text is { } text)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length > RulesTextSaveEvent.MaxLength)
                return;

            _texts[args.Id] = text;
        }
        else if (!_texts.Remove(args.Id))
        {
            return;
        }

        Persist();
        Log.Info($"{session.SenderSession.Name} изменил текст правил {args.Id}");
        SendAll();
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

        data.WriteAllText(FilePath, JsonSerializer.Serialize(_texts, JsonOptions));
    }

    private Dictionary<string, string>? TryLoad(ResPath path)
    {
        if (!_resources.UserData.TryReadAllText(path, out var json))
            return null;

        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json);
        }
        catch (JsonException e)
        {
            Log.Error($"Не удалось прочитать {path}: {e.Message}");
            return null;
        }
    }
}
