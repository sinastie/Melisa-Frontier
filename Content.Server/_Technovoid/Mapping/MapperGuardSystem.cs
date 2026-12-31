using System.Numerics;
using Content.Server.Administration.Managers;
using Content.Server.GameTicking;
using Content.Server.Ghost;
using Content.Server.Mind;
using Content.Server.Popups;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Popups;
using Robust.Server.Console;
using Robust.Server.Player;
using Robust.Shared.ContentPack;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Network.Messages;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Technovoid.Mapping;

public sealed partial class MapperGuardSystem : EntitySystem
{
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private GhostSystem _ghosts = default!;
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private IServerConsoleHost _console = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MindSystem _minds = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly EntProtoId Observer = "MapperObserver";

    private readonly HashSet<MapId> _opened = new();
    private readonly List<EntityUid> _strays = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);
        ListenHands();
        _console.RemoteCommandFilter = Allow;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _console.RemoteCommandFilter = null;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_opened.Count > 0)
            _opened.RemoveWhere(map => !_map.MapExists(map));

        _strays.Clear();
        var query = AllEntityQuery<MapperGhostComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (!Frozen(xform.MapID))
                _strays.Add(uid);
        }

        foreach (var uid in _strays)
            Leave(uid);
    }

    public IReadOnlyCollection<MapId> Opened => _opened;

    public void Open(MapId map)
    {
        _opened.Add(map);
    }

    public bool Narrowed(ICommonSession session)
    {
        return _admins.GetAdminData(session) is { MapperOnly: true };
    }

    public bool Frozen(MapId map)
    {
        return _opened.Contains(map) && _map.MapExists(map) && !_map.IsInitialized(map);
    }

    public bool Frozen(EntityUid? uid)
    {
        return TryComp(uid, out TransformComponent? xform) && Frozen(xform.MapID);
    }

    public bool Allow(ICommonSession session, NetCoordinates target)
    {
        var spot = GetCoordinates(target);
        return !Narrowed(session) || Permit(session, spot.IsValid(EntityManager) && Frozen(_transform.GetMapId(spot)));
    }

    public bool Allow(MsgPlacement message)
    {
        var session = _players.GetSessionByChannel(message.MsgChannel);
        return message.PlaceType switch
        {
            PlacementManagerMessage.RequestPlacement or PlacementManagerMessage.RequestRectRemove => Allow(session, message.NetCoordinates),
            PlacementManagerMessage.RequestEntRemove => !Narrowed(session) || Permit(session, Frozen(GetEntity(message.EntityUid))),
            _ => true,
        };
    }

    public bool Enter(ICommonSession session, MapId map, Vector2 spot)
    {
        var target = new MapCoordinates(spot, map);
        if (session.AttachedEntity is { } current && HasComp<MapperGhostComponent>(current))
        {
            _transform.SetMapCoordinates(current, target);
            return true;
        }

        if (!_minds.TryGetMind(session, out var mindId, out var mind))
            return false;

        if (HasComp<GhostComponent>(mind.VisitingEntity))
            _minds.UnVisit(mindId, mind);

        var body = mind.CurrentEntity;
        var ghost = SpawnAtPosition(Observer, _ticker.GetObserverSpawnPoint());
        _meta.SetEntityName(ghost, session.Name);

        var alive = body != null && !HasComp<GhostComponent>(body);
        _ghosts.SetCanReturnToBody(ghost, alive, Comp<GhostComponent>(ghost));
        if (alive)
            _minds.Visit(mindId, ghost, mind);
        else
            _minds.TransferTo(mindId, ghost, mind: mind);

        _transform.SetMapCoordinates(ghost, target);
        AddComp<MapperGhostComponent>(ghost);
        return true;
    }

    private void OnCleanup(RoundRestartCleanupEvent args)
    {
        _opened.Clear();
    }

    public void Leave(EntityUid ghost)
    {
        DropNothing(ghost);
        if (TryComp<ActorComponent>(ghost, out var actor) && _minds.TryGetMind(actor.PlayerSession, out var mindId, out var mind))
        {
            if (mind.VisitingEntity == ghost)
                _minds.UnVisit(mindId, mind);
            else
                _ghosts.SpawnGhost((mindId, mind));
        }

        if (!TerminatingOrDeleted(ghost))
            QueueDel(ghost);
    }

    private bool Permit(ICommonSession session, bool allowed)
    {
        if (!allowed)
            _popup.PopupCursor(Loc.GetString("mapper-guard-placement"), session, PopupType.MediumCaution);

        return allowed;
    }
}
