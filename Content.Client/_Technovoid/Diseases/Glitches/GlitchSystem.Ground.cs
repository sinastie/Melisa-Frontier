using System.Numerics;
using Content.Shared.Humanoid;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;

namespace Content.Client._Technovoid.Diseases.Glitches;

public sealed partial class GlitchSystem
{
    private const int SurveyRadius = 13;
    private const int SurveyStep = 70;
    private const int SurveyDrift = 4;
    private const int Glances = 56;
    private const float NearestSpot = 3f;
    private const float Sight = 40f;
    private const float Shoulder = 0.35f;
    private const float CompanyRange = 3f;

    private readonly Queue<Vector2i> _edge = new();
    private readonly HashSet<Entity<HumanoidAppearanceComponent>> _people = new();
    private GlitchGround _ground = new();
    private EntityUid? _groundGrid;
    private Vector2i _groundCenter;
    private TimeSpan _groundUntil;

    public bool Survey(EntityUid player)
    {
        var xform = Transform(player);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var map))
            return false;

        var here = _map.TileIndicesFor(grid, map, xform.Coordinates);
        if (grid != _groundGrid || (here - _groundCenter).LengthSquared > SurveyDrift * SurveyDrift || _edge.Count == 0 && _timing.RealTime > _groundUntil)
        {
            _ground = new GlitchGround();
            _ground.Cells.Add(here);
            _groundGrid = grid;
            _groundCenter = here;
            _groundUntil = _timing.RealTime + TimeSpan.FromSeconds(6);
            _edge.Clear();
            _edge.Enqueue(here);
        }

        for (var i = 0; i < SurveyStep && _edge.TryDequeue(out var cell); i++)
        {
            foreach (var way in GlitchGround.Steps)
            {
                var next = cell + way;
                if ((next - _groundCenter).LengthSquared > SurveyRadius * SurveyRadius
                    || _ground.Cells.Contains(next)
                    || !_map.TryGetTileRef(grid, map, next, out var tile)
                    || tile.Tile.IsEmpty
                    || _turf.IsTileBlocked(tile, CollisionGroup.MobMask))
                {
                    continue;
                }

                _ground.Cells.Add(next);
                _edge.Enqueue(next);
            }
        }

        return _edge.Count == 0;
    }

    public Vector2 Here(EntityUid player, EntityUid grid)
    {
        return Vector2.Transform(_transform.GetWorldPosition(player), _transform.GetInvWorldMatrix(grid));
    }

    public float Distance(EntityUid player, GlitchBody body)
    {
        return Vector2.Distance(Here(player, body.Grid), body.Spot);
    }

    public bool IsSeen(GlitchBody body)
    {
        return IsSeen(body.Grid, body.Spot);
    }

    public bool IsSeen(EntityUid grid, Vector2 spot)
    {
        var eye = _eyes.CurrentEye;
        var at = _transform.ToMapCoordinates(new EntityCoordinates(grid, spot));
        if (at.MapId != eye.Position.MapId || !_eyes.GetWorldViewport().Enlarged(1f).Contains(at.Position))
            return false;

        var line = at.Position - eye.Position.Position;
        var length = line.Length();
        if (!eye.DrawFov || length < 1f)
            return true;

        var side = new Vector2(-line.Y, line.X) / length * Shoulder;
        return IsClear(Vector2.Zero) || IsClear(side) || IsClear(-side);

        bool IsClear(Vector2 shift)
        {
            return _examine.InRangeUnOccluded(eye.Position, new MapCoordinates(at.Position + shift, at.MapId), Sight, null);
        }
    }

    public bool IsFacing(EntityUid player, GlitchBody body)
    {
        var gap = _transform.ToMapCoordinates(new EntityCoordinates(body.Grid, body.Spot)).Position - _transform.GetWorldPosition(player);
        return Vector2.Dot(_transform.GetWorldRotation(player).ToWorldVec(), gap) > 0f;
    }

    public bool HasCompany(EntityUid player)
    {
        _people.Clear();
        _lookup.GetEntitiesInRange(Transform(player).Coordinates, CompanyRange, _people);
        foreach (var near in _people)
        {
            if (near.Owner != player && _mobs.IsAlive(near))
                return true;
        }

        return false;
    }

    public Vector2i? PickShown(EntityUid player, float nearest, float farthest)
    {
        var (shown, _) = Look(player, nearest, farthest);
        return shown.Count > 0 ? _random.Pick(shown) : null;
    }

    public List<Vector2>? Leave(EntityUid player, GlitchBody body)
    {
        if (body.Grid != _groundGrid || !Survey(player))
            return null;

        var (_, hidden) = Look(player, NearestSpot, SurveyRadius);
        return hidden.Count > 0 && _ground.Route(GlitchGround.Cell(body.Spot), _random.Pick(hidden)) is { Count: > 0 } route ? route : null;
    }

    private (List<Vector2i> Shown, List<Vector2i> Hidden) Look(EntityUid player, float nearest, float farthest)
    {
        var shown = new List<Vector2i>();
        var hidden = new List<Vector2i>();
        if (_groundGrid is not { } grid || TerminatingOrDeleted(grid))
            return (shown, hidden);

        var here = Here(player, grid);
        var cells = new List<Vector2i>(_ground.Cells);
        for (var i = 0; i < Glances && cells.Count > 0; i++)
        {
            var cell = _random.PickAndTake(cells);
            var distance = Vector2.Distance(GlitchGround.Middle(cell), here);
            if (distance < nearest || distance > farthest)
                continue;

            (IsSeen(grid, GlitchGround.Middle(cell)) ? shown : hidden).Add(cell);
        }

        return (shown, hidden);
    }

    private (Vector2i From, Vector2i Stop, Vector2i To)? Pass(EntityUid player)
    {
        var (shown, hidden) = Look(player, NearestSpot, SurveyRadius);
        if (shown.Count == 0 || hidden.Count < 2)
            return null;

        var from = _random.PickAndTake(hidden);
        var to = hidden[0];
        foreach (var cell in hidden)
        {
            if ((cell - from).LengthSquared > (to - from).LengthSquared)
                to = cell;
        }

        return (from, _random.Pick(shown), to);
    }
}
