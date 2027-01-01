using System.Linq;
using System.Text.Json;
using Content.Server.Administration.Managers;
using Content.Shared._Technovoid.EventRoles;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using Robust.Server.Player;
using Robust.Shared.ContentPack;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._Technovoid.EventRoles;

public sealed partial class EventFundSystem
{
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IResourceManager _resources = default!;

    private const int MaxLimit = 100_000_000;
    private static readonly ProtoId<CurrencyPrototype> Reserve = "TechnovoidReserve";
    private static readonly ResPath FilePath = new("/event_funds.json");

    private readonly Dictionary<EventUplink, int> _limits = new()
    {
        [EventUplink.Guide] = 150_000,
        [EventUplink.Medic] = 300,
        [EventUplink.Keeper] = 1000,
        [EventUplink.Trauma] = 300,
        [EventUplink.TraumaLeader] = 600,
    };

    private void InitializePanel()
    {
        SubscribeNetworkEvent<EventFundRequestEvent>(OnRequest);
        SubscribeNetworkEvent<EventFundLimitEvent>(OnLimit);
        SubscribeNetworkEvent<EventFundRefillEvent>(OnRefill);
        SubscribeLocalEvent<EventUplinkComponent, MapInitEvent>(OnUplinkInit);
        Load();
    }

    private void OnUplinkInit(Entity<EventUplinkComponent> ent, ref MapInitEvent args)
    {
        if (TryComp(ent, out StoreComponent? store) && store.CurrencyWhitelist.Contains(Reserve))
            store.Balance[Reserve] = _limits[ent.Comp.Kind];
    }

    private void OnRequest(EventFundRequestEvent args, EntitySessionEventArgs session)
    {
        if (IsHost(session.SenderSession))
            SendState(session.SenderSession);
    }

    private void OnLimit(EventFundLimitEvent args, EntitySessionEventArgs session)
    {
        if (!IsHost(session.SenderSession)
            || args.Amount is < 0 or > MaxLimit
            || !_limits.TryGetValue(args.Kind, out var old))
        {
            return;
        }

        _limits[args.Kind] = args.Amount;
        _resources.UserData.WriteAllText(FilePath, JsonSerializer.Serialize(_limits));
        ShiftReserves(args.Kind, args.Amount - old);
        _log.Add(LogType.AdminCommands, LogImpact.High,
            $"{session.SenderSession.Name} changed the {args.Kind} event fund from {old} to {args.Amount}");
        SendState(session.SenderSession);
    }

    private void OnRefill(EventFundRefillEvent args, EntitySessionEventArgs session)
    {
        if (!IsHost(session.SenderSession))
            return;

        if (_spent.Remove(args.User, out var spent))
        {
            _log.Add(LogType.AdminCommands, LogImpact.High,
                $"{session.SenderSession.Name} refilled the event fund of {GetName(args.User)}, {spent} was spent");
        }

        SendState(session.SenderSession);
    }

    private void ShiftReserves(EventUplink kind, int change)
    {
        var query = EntityQueryEnumerator<EventUplinkComponent, StoreComponent>();
        while (query.MoveNext(out _, out var uplink, out var store))
        {
            if (uplink.Kind == kind && store.Balance.TryGetValue(Reserve, out var balance))
                store.Balance[Reserve] = Math.Max(0, balance.Int() + change);
        }
    }

    private bool IsHost(ICommonSession session)
    {
        return _admins.HasAdminFlag(session, AdminFlags.Host);
    }

    private string GetName(NetUserId user)
    {
        return _players.TryGetPlayerData(user, out var data) ? data.UserName : user.ToString();
    }

    private void SendState(ICommonSession session)
    {
        var spent = _spent
            .Where(pair => pair.Value != 0)
            .Select(pair => new EventFundSpending(pair.Key, GetName(pair.Key), pair.Value, Left(pair.Key)))
            .OrderByDescending(entry => entry.Spent)
            .ToList();
        RaiseNetworkEvent(new EventFundStateEvent(new Dictionary<EventUplink, int>(_limits), spent), session);
    }

    private void Load()
    {
        if (!_resources.UserData.TryReadAllText(FilePath, out var json))
            return;

        try
        {
            foreach (var (kind, amount) in JsonSerializer.Deserialize<Dictionary<EventUplink, int>>(json) ?? new())
            {
                if (_limits.ContainsKey(kind))
                    _limits[kind] = Math.Clamp(amount, 0, MaxLimit);
            }
        }
        catch (JsonException e)
        {
            Log.Error($"Не удалось прочитать {FilePath}: {e.Message}");
        }
    }
}
