using System.Linq;
using System.Numerics;
using Content.Client.Pinpointer.UI;
using Content.Client.Power;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Pinpointer;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Client._Technovoid.Diseases.Screens;

public sealed class SickMap(NavMapControl map)
{
    private const float PullShare = 0.55f;
    private const int Ghosts = 5;
    private const int Tries = 6;

    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private readonly NavMapRegionOverlay _patch = new(StrainLook.Rust, new List<(Vector2i, Vector2i)>());
    private readonly List<EntityCoordinates> _dots = new();
    private readonly Dictionary<NetEntity, (EntityCoordinates Real, EntityCoordinates Fake)> _pulled = new();
    private readonly Dictionary<NetEntity, NavMapBlip> _ghosts = new();
    private int _beat = -1;
    private int _turn = -1;

    public void Spoil(in ScreenSickness sick, EntityUid grid, Box2 bounds, List<Vector2i> spots)
    {
        if (sick.Look == StrainLook.Iron)
            Pull(grid, bounds, sick.Force);

        if (sick.Look != StrainLook.Mirage && sick.Force > 0.1f && !map.RegionOverlays.Contains(_patch))
            map.RegionOverlays.Add(_patch);

        if (sick.Look == StrainLook.Mirage)
            Haunt(grid, bounds, sick);
        else if (_ghosts.Count > 0)
            ClearGhosts();

        if (_beat == sick.Beat)
            return;

        _beat = sick.Beat;
        if (sick.Beat % 4 == 0 || _patch.GridCoords.Count == 0)
        {
            _patch.Color = sick.Tint.WithAlpha(0.16f + sick.Force * 0.3f);
            _patch.GridCoords.Clear();
            foreach (var spot in spots)
            {
                if (BlightNoise.Hash(spot.X, spot.Y, sick.Beat >> 2) >= 0.22f)
                    _patch.GridCoords.Add((spot, spot));
            }
        }

        ClearDots();
        if (sick.Look == StrainLook.Brood)
        {
            for (var i = 0; i < 14f * sick.Force; i++)
            {
                var angle = sick.Beat * 0.05f * (i % 2 == 0 ? -1f : 1f) + i * 2f;
                var far = 0.15f + i * 0.025f;
                Dot(grid, bounds.Center + new Vector2(MathF.Cos(angle) * bounds.Width, MathF.Sin(angle * 1.3f) * bounds.Height) * far, sick.Tint);
            }
        }
    }

    public void Heal()
    {
        map.RegionOverlays.Remove(_patch);
        _patch.GridCoords.Clear();
        ClearDots();
        ClearGhosts();
        foreach (var (uid, (real, fake)) in _pulled)
        {
            if (map.TrackedEntities.TryGetValue(uid, out var blip) && blip.Coordinates == fake)
                Move(uid, blip, real);
        }

        _pulled.Clear();
    }

    private void Haunt(EntityUid grid, Box2 bounds, in ScreenSickness sick)
    {
        var turn = sick.Beat >> 5;
        if (_turn != turn)
        {
            ClearGhosts();
            var real = map.TrackedEntities.Values.Where(blip => !blip.Blinks).ToList();
            if (real.Count == 0)
                return;

            _turn = turn;
            for (var i = 0; i < Ghosts * sick.Force; i++)
            {
                if (FindSpot(grid, bounds, i, turn) is not { } at)
                    continue;

                var ghost = real[BlightNoise.Pick(real.Count, i, turn, 70)];
                ghost.Coordinates = new EntityCoordinates(grid, at);
                ghost.Selectable = false;
                _ghosts[new NetEntity(int.MinValue + i)] = ghost;
            }
        }

        foreach (var (uid, ghost) in _ghosts)
            map.TrackedEntities[uid] = ghost;
    }

    private Vector2? FindSpot(EntityUid grid, Box2 bounds, int number, int turn)
    {
        if (map is PowerMonitoringConsoleNavMapControl { PowerCableNetwork.Count: > 0 } power)
        {
            var end = power.PowerCableNetwork[BlightNoise.Pick(power.PowerCableNetwork.Count, number, turn, 68)].Origin;
            return new Vector2(end.X, -end.Y);
        }

        if (!_entities.TryGetComponent<MapGridComponent>(grid, out var deck))
            return null;

        var maps = _entities.System<SharedMapSystem>();
        for (var i = 0; i < Tries; i++)
        {
            var at = new Vector2(bounds.Left + BlightNoise.Hash(number, turn + i * 31, 68) * bounds.Width, bounds.Bottom + BlightNoise.Hash(number, turn + i * 31, 69) * bounds.Height);
            if (maps.TryGetTileRef(grid, deck, at.Floored(), out var tile) && !tile.Tile.IsEmpty)
                return at;
        }

        return null;
    }

    private void ClearGhosts()
    {
        foreach (var uid in _ghosts.Keys)
            map.TrackedEntities.Remove(uid);

        _ghosts.Clear();
        _turn = -1;
    }

    private void Dot(EntityUid grid, Vector2 at, Color color)
    {
        var coords = new EntityCoordinates(grid, at);
        if (map.TrackedCoordinates.TryAdd(coords, (true, color)))
            _dots.Add(coords);
    }

    private void ClearDots()
    {
        foreach (var dot in _dots)
            map.TrackedCoordinates.Remove(dot);

        _dots.Clear();
    }

    private void Pull(EntityUid grid, Box2 bounds, float force)
    {
        foreach (var (uid, blip) in map.TrackedEntities.ToArray())
        {
            if (blip.Coordinates.EntityId != grid || _pulled.TryGetValue(uid, out var was) && was.Fake == blip.Coordinates)
                continue;

            var fake = new EntityCoordinates(grid, Vector2.Lerp(blip.Coordinates.Position, bounds.BottomLeft, force * PullShare));
            _pulled[uid] = (blip.Coordinates, fake);
            Move(uid, blip, fake);
        }
    }

    private void Move(NetEntity uid, NavMapBlip blip, EntityCoordinates to)
    {
        blip.Coordinates = to;
        map.TrackedEntities[uid] = blip;
    }
}
