using System.Numerics;
using Content.Server.Chat.Systems;
using Content.Server.GameTicking;
using Content.Shared._LuaM.Announcements;
using Content.Shared._LuaM.CCVar;
using Content.Shared.GameTicking;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Technovoid.Economy;

public sealed partial class StrayChargeSystem : EntitySystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedMapSystem _map = default!;

    private static readonly EntProtoId Stray = "LuaMDriftingStorage";
    private static readonly TimeSpan Step = TimeSpan.FromSeconds(10);
    private static readonly Color AnnouncementColor = Color.FromHex("#35c9e6");

    private const int MaxStrays = 3;
    private const int PointAttempts = 24;
    private const float MinDistance = 800f;
    private const float MaxDistance = 3000f;
    private const float Clearance = 120f;

    private readonly List<EntityUid> _strays = new();
    private List<Entity<MapGridComponent>> _grids = new();
    private TimeSpan _nextStep;
    private TimeSpan? _nextStray;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _nextStep)
            return;

        _nextStep = now + Step;
        if (!_cfg.GetCVar(LuaMCVars.StrayCharge) || _ticker.RunLevel != GameRunLevel.InRound)
        {
            _nextStray = null;
            return;
        }

        if (_nextStray is not { } next)
        {
            _nextStray = now + GetInterval();
            return;
        }

        if (now < next)
            return;

        _nextStray = now + GetInterval();
        TrySpawnStray(out _);
    }

    public bool TrySpawnStray(out EntityUid stray)
    {
        stray = default;
        RemoveDrained();
        if (_strays.Count >= MaxStrays
            || !_map.TryGetMap(_ticker.DefaultMap, out var map)
            || !TryPickPoint(_ticker.DefaultMap, out var point))
            return false;

        stray = Spawn(Stray, new EntityCoordinates(map.Value, point));
        _strays.Add(stray);
        _chat.DispatchGlobalAnnouncement(
            Loc.GetString("luam-stray-charge-announcement", ("x", (int) point.X), ("y", (int) point.Y)),
            Loc.GetString("luam-stray-charge-sender"),
            colorOverride: AnnouncementColor,
            style: ScreenAnnouncementStyle.Neutral);
        return true;
    }

    private void RemoveDrained()
    {
        for (var i = _strays.Count - 1; i >= 0; i--)
        {
            var stray = _strays[i];
            if (!TerminatingOrDeleted(stray) && HasComp<ChargeTraceComponent>(stray))
                continue;

            _strays.RemoveAt(i);
            if (!TerminatingOrDeleted(stray) && Transform(stray).GridUid == null)
                QueueDel(stray);
        }
    }

    private bool TryPickPoint(MapId map, out Vector2 point)
    {
        for (var i = 0; i < PointAttempts; i++)
        {
            point = _random.NextAngle().ToVec() * _random.NextFloat(MinDistance, MaxDistance);
            _grids.Clear();
            _map.FindGridsIntersecting(map, Box2.CenteredAround(point, new Vector2(Clearance * 2f)), ref _grids, approx: true, includeMap: false);
            if (_grids.Count == 0)
                return true;
        }

        point = default;
        return false;
    }

    private TimeSpan GetInterval()
    {
        var min = _cfg.GetCVar(LuaMCVars.StrayChargeIntervalMin);
        return TimeSpan.FromMinutes(_random.NextFloat(min, MathF.Max(min, _cfg.GetCVar(LuaMCVars.StrayChargeIntervalMax))));
    }

    private void OnCleanup(RoundRestartCleanupEvent args)
    {
        _strays.Clear();
        _nextStray = null;
    }
}
