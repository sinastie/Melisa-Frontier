using System.Linq;
using System.Numerics;
using Content.Client.Pinpointer.UI;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Pinpointer;
using Robust.Shared.Map;

namespace Content.Client._Technovoid.Diseases.Screens;

public sealed class SickMap(NavMapControl map)
{
    private const float PullShare = 0.55f;
    private static readonly Color[] Fakes =
    [
        Color.FromHex("#B04AB8"),
        Color.FromHex("#FF5A2A"),
        Color.FromHex("#E8D24A"),
        Color.FromHex("#3FD06A"),
    ];

    private readonly NavMapRegionOverlay _patch = new(StrainLook.Rust, new List<(Vector2i, Vector2i)>());
    private readonly List<EntityCoordinates> _dots = new();
    private readonly Dictionary<NetEntity, (EntityCoordinates Real, EntityCoordinates Fake)> _pulled = new();
    private int _beat = -1;

    public void Spoil(in ScreenSickness sick, EntityUid grid, Box2 bounds, List<Vector2i> spots)
    {
        if (sick.Look == StrainLook.Iron)
            Pull(grid, bounds, sick.Force);

        if (sick.Look != StrainLook.Mirage && sick.Force > 0.1f && !map.RegionOverlays.Contains(_patch))
            map.RegionOverlays.Add(_patch);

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
        if (sick.Look == StrainLook.Mirage)
        {
            var turn = sick.Beat >> 5;
            for (var i = 0; i < 5f * sick.Force; i++)
                Dot(grid, new Vector2(bounds.Left + BlightNoise.Hash(i, turn, 68) * bounds.Width, bounds.Bottom + BlightNoise.Hash(i, turn, 69) * bounds.Height), Fakes[i % Fakes.Length]);
        }
        else if (sick.Look == StrainLook.Brood)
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
        foreach (var (uid, (real, fake)) in _pulled)
        {
            if (map.TrackedEntities.TryGetValue(uid, out var blip) && blip.Coordinates == fake)
                Move(uid, blip, real);
        }

        _pulled.Clear();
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
