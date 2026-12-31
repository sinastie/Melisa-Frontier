using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Content.Server._Technovoid.Sections;
using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Shared._LuaM.Roadmap;
using Content.Shared._Technovoid.Sections;
using Content.Shared.Administration;
using Robust.Server.Player;
using Robust.Shared.ContentPack;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._Technovoid.Roadmap;

public sealed partial class RoadmapSystem : EntitySystem
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private PlayerSectionsSystem _sections = default!;

    private static readonly ResPath FilePath = new("/roadmap.json");
    private static readonly ResPath BackupPath = new("/roadmap.json.bak");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        IncludeFields = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private List<RoadmapItem> _items = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<RoadmapSaveEvent>(OnSave);
        SubscribeNetworkEvent<RoadmapMoveEvent>(OnMove);
        SubscribeNetworkEvent<RoadmapDeleteEvent>(OnDelete);
        SubscribeNetworkEvent<RoadmapResetEvent>(OnReset);
        _players.PlayerStatusChanged += OnPlayerStatusChanged;
        _admin.OnPermsChanged += OnPermsChanged;
        _sections.OnChanged += SendAll;

        if (_resources.UserData.Exists(FilePath) && (TryLoad(FilePath) ?? TryLoad(BackupPath)) is { } items)
            _items = items;
        else
            _items = CreateDefault();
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
        var items = _items.Where(i => _sections.CanSee(session, PlayerSections.Of(i.Stage))).ToList();
        RaiseNetworkEvent(new RoadmapEvent(items), session);
    }

    private void SendAll()
    {
        foreach (var session in _players.Sessions)
        {
            if (session.Status == SessionStatus.InGame)
                Send(session);
        }
    }

    private void OnSave(RoadmapSaveEvent args, EntitySessionEventArgs session)
    {
        if (!CanEdit(session))
            return;

        var name = args.Item.Name.Trim();
        var description = args.Item.Description.Trim();
        if (!Enum.IsDefined(args.Item.Stage) || name.Length is 0 or > RoadmapItem.MaxNameLength ||
            description.Length > RoadmapItem.MaxDescriptionLength)
        {
            return;
        }

        var item = _items.Find(i => i.Id == args.Item.Id);
        if (item == null)
        {
            if (_items.Count >= RoadmapItem.MaxItems)
                return;

            item = new RoadmapItem { Id = _items.Count == 0 ? 1 : _items.Max(i => i.Id) + 1 };
            _items.Add(item);
        }
        else if (item.Stage != args.Item.Stage)
        {
            _items.Remove(item);
            _items.Add(item);
        }

        item.Stage = args.Item.Stage;
        item.Name = name;
        item.Description = description;
        Persist();
    }

    private void OnMove(RoadmapMoveEvent args, EntitySessionEventArgs session)
    {
        var from = _items.FindIndex(i => i.Id == args.Id);
        if (!CanEdit(session) || from < 0)
            return;

        var stage = _items[from].Stage;
        var to = args.Up
            ? _items.FindLastIndex(from, from + 1, i => i.Stage == stage && i.Id != args.Id)
            : _items.FindIndex(from, i => i.Stage == stage && i.Id != args.Id);
        if (to < 0)
            return;

        (_items[from], _items[to]) = (_items[to], _items[from]);
        Persist();
    }

    private void OnDelete(RoadmapDeleteEvent args, EntitySessionEventArgs session)
    {
        if (CanEdit(session) && _items.RemoveAll(i => i.Id == args.Id) > 0)
            Persist();
    }

    private void OnReset(RoadmapResetEvent args, EntitySessionEventArgs session)
    {
        if (!CanEdit(session))
            return;

        _items = CreateDefault();
        BackupFile();
        SendAll();
    }

    private bool CanEdit(EntitySessionEventArgs session)
    {
        return _admin.HasAdminFlag(session.SenderSession, AdminFlags.Host);
    }

    private List<RoadmapItem> CreateDefault()
    {
        return _proto.EnumeratePrototypes<RoadmapItemPrototype>()
            .OrderBy(p => p.Order)
            .ThenBy(p => p.ID)
            .Select((p, i) => new RoadmapItem
            {
                Id = i + 1,
                Stage = p.Stage,
                Name = Loc.GetString(p.Name),
                Description = p.Description is { } description ? Loc.GetString(description) : string.Empty,
            })
            .ToList();
    }

    private void Persist()
    {
        BackupFile();
        _resources.UserData.WriteAllText(FilePath, JsonSerializer.Serialize(_items, JsonOptions));
        SendAll();
    }

    private void BackupFile()
    {
        var data = _resources.UserData;
        if (!data.Exists(FilePath))
            return;

        if (data.Exists(BackupPath))
            data.Delete(BackupPath);

        data.Rename(FilePath, BackupPath);
    }

    private List<RoadmapItem>? TryLoad(ResPath path)
    {
        if (!_resources.UserData.TryReadAllText(path, out var json))
            return null;

        try
        {
            return JsonSerializer.Deserialize<List<RoadmapItem>>(json, JsonOptions);
        }
        catch (JsonException e)
        {
            Log.Error($"Не удалось прочитать {path}: {e.Message}");
            return null;
        }
    }
}
