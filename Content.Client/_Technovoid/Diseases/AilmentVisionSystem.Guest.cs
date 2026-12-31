using System.Numerics;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Humanoid;

namespace Content.Client._Technovoid.Diseases;

public sealed partial class AilmentVisionSystem
{
    private const float CompanyRange = 3f;
    private const float FarthestGuest = 11f;
    private const float NearestGuest = 2.3f;
    private const float TouchRange = 1.6f;
    private const float TurnTime = 1.1f;

    private readonly HashSet<Entity<HumanoidAppearanceComponent>> _company = new();
    private EntityUid? _guestGrid;
    private float _guestRest = 6f;
    private float _guestTurned;

    public Vector2? Guest { get; private set; }
    public float GuestShade { get; private set; }

    private void UpdateGuest(EntityUid player, TransformComponent xform, float frameTime)
    {
        var power = Power(DiseaseVision.Guest);
        if (power <= 0f || Grid == null)
        {
            Guest = null;
            return;
        }

        var here = xform.LocalPosition;
        if (Guest is not { } guest || _guestGrid != Grid)
        {
            Guest = null;
            GuestShade = 0f;
            _guestRest -= frameTime;
            if (_guestRest > 0f)
                return;

            _guestRest = 1f;
            Settle(here, 5f, 7.5f);
            return;
        }

        var gap = guest - here;
        var distance = gap.Length();
        if (distance is < TouchRange or > FarthestGuest)
        {
            Guest = null;
            _guestRest = _random.NextFloat(25f, 60f);
            return;
        }

        GuestShade = MathF.Min(1f, GuestShade + frameTime * 0.8f);
        if (Vector2.Dot(xform.LocalRotation.ToWorldVec(), gap / distance) > 0.1f)
        {
            _guestTurned = 0f;
            return;
        }

        _guestTurned += frameTime;
        if (_guestTurned < TurnTime || HasCompany(player, xform))
            return;

        _guestTurned = 0f;
        Settle(here, NearestGuest, MathF.Max(NearestGuest + 0.7f, distance - 1.2f));
    }

    private void Settle(Vector2 here, float near, float far)
    {
        for (var i = 0; i < 24 && _floor.Count > 0; i++)
        {
            var spot = _floor[_random.Next(_floor.Count)] + new Vector2(0.5f, 0.5f);
            var distance = (spot - here).Length();
            if (distance < near || distance > far)
                continue;

            Guest = spot;
            _guestGrid = Grid;
            return;
        }
    }

    private bool HasCompany(EntityUid player, TransformComponent xform)
    {
        _company.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, CompanyRange, _company);
        foreach (var near in _company)
        {
            if (near.Owner != player && _mobs.IsAlive(near))
                return true;
        }

        return false;
    }
}
